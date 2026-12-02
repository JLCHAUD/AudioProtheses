using System;
using System.Threading;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Chaîne : [coupure des sons de Windows] → pré-gain → égaliseur → compresseur → volume → [fondu traité/brut] → gain de reprise → limiteur.
    /// Apply, Bypass et FadeInFromSilence peuvent venir d'un autre fil que Process : ils posent
    /// une demande, prise en compte au début du Process suivant (les rampes ne sont touchées que sur le fil audio).
    /// La correction de l'égaliseur (curseurs → gains internes) est calculée dans Apply, sur le fil
    /// appelant ; la rampe porte sur les gains internes.
    /// </summary>
    public sealed class ProcessingChain
    {
        private const double RampMs = 30;
        /// <summary>Fondu de coupure d'un son de Windows : assez court pour tomber avant le son, assez long pour ne pas cliquer.</summary>
        public const double SystemCutFadeMs = 5;
        private const int MaxChunkSamples = 65536;
        private const int EqSubBlockFrames = 64;

        private readonly GraphicEq eq;
        private readonly Compressor compressor;
        private readonly Limiter limiter;
        private readonly GainRamp preGain;
        private readonly GainRamp volume;
        private readonly GainRamp mix;        // 0 = traité, 1 = brut
        private readonly GainRamp fade;       // gain de reprise
        private readonly GainRamp systemCut;  // coupure des sons de Windows, à l'entrée de la chaîne
        private readonly int systemCutDownSamples;
        private volatile bool systemCutRequested;
        private bool systemCutApplied;        // fil audio seulement
        private readonly float[] scratch;
        private readonly int chunkSamples;

        private readonly object sync = new object();
        private ChainSettings pending = ChainSettings.Default();   // protégé par sync, jamais modifié après dépôt
        private double[] pendingEq = new double[GraphicEq.BandCount];   // gains internes, idem
        private bool dirty = true;                                 // protégé par sync
        private volatile bool bypass;
        // Demande de fondu, posée par n'importe quel fil, prise au début du Process suivant (Interlocked seulement).
        private const int FadeNone = 0, FadeFromSilence = 1, FadeToSilence = 2, FadeToFull = 3, FadeMute = 4;
        private int fadeRequest;

        // fil audio seulement
        private bool settingsApplied;
        private readonly double[] currentEq = new double[GraphicEq.BandCount];
        private readonly double[] targetEq = new double[GraphicEq.BandCount];
        private readonly double[] eqStep = new double[GraphicEq.BandCount];
        private int eqRemaining;
        private readonly int eqRampBlocks;
        private readonly float[] eqBlock;
        private bool started;
        private double mixTarget;
        private float compressorInputPeak;

        public ProcessingChain(double sampleRate, int channels)
        {
            SampleRate = sampleRate;
            Channels = channels;
            eq = new GraphicEq(sampleRate, channels);
            compressor = new Compressor(sampleRate, channels);
            limiter = new Limiter(sampleRate, channels);
            preGain = new GainRamp(sampleRate, RampMs);
            volume = new GainRamp(sampleRate, RampMs);
            mix = new GainRamp(sampleRate, RampMs);
            fade = new GainRamp(sampleRate, RampMs);
            systemCut = new GainRamp(sampleRate, RampMs);
            systemCutDownSamples = Math.Max(1, (int)Math.Round(SystemCutFadeMs * sampleRate / 1000.0));
            mix.Jump(0.0);
            chunkSamples = Math.Max(1, MaxChunkSamples / channels) * channels;
            scratch = new float[chunkSamples];
            eqBlock = new float[EqSubBlockFrames * channels];
            eqRampBlocks = (int)Math.Ceiling(RampMs * sampleRate / 1000.0 / EqSubBlockFrames);
            if (eqRampBlocks < 1) eqRampBlocks = 1;
        }

        public double SampleRate { get; private set; }
        public int Channels { get; private set; }

        public bool Bypass
        {
            get { return bypass; }
            set { bypass = value; }
        }

        public double CompressorReductionDb
        {
            get { return compressor.CurrentReductionDb; }
        }

        /// <summary>
        /// Crête linéaire à l'entrée du compresseur (après pré-gain et égaliseur) pendant le dernier Process.
        /// Fil audio seulement : à lire juste après Process, sur le même fil.
        /// </summary>
        public float CompressorInputPeak
        {
            get { return compressorInputPeak; }
        }

        public double LimiterReductionDb
        {
            get { return limiter.CurrentReductionDb; }
        }

        public bool LimiterWorkingHard
        {
            get { return limiter.IsWorkingHard; }
        }

        /// <summary>Réglages prêts à déposer : copie bornée + gains internes de l'égaliseur déjà calculés.</summary>
        public sealed class Prepared
        {
            internal ChainSettings Settings;
            internal double[] EqInternalDb;
        }

        /// <summary>
        /// Partie coûteuse d'Apply (correction de l'égaliseur, de l'ordre de la milliseconde), sans
        /// aucun verrou : à appeler hors de tout verrou partagé avec le fil audio, puis Apply(Prepared).
        /// </summary>
        public Prepared Prepare(ChainSettings s)
        {
            ChainSettings c = s.Clone();
            c.Clamp();
            Prepared p = new Prepared();
            p.Settings = c;
            p.EqInternalDb = eq.ComputeInternalGains(c.EqGainsDb);
            return p;
        }

        /// <summary>Dépôt rapide de réglages préparés par Prepare de cette même chaîne.</summary>
        public void Apply(Prepared p)
        {
            // Configure est thread-safe et allouée ici (fil appelant), pas dans Process.
            compressor.Configure(p.Settings.Compressor);
            lock (sync)
            {
                pending = p.Settings;
                pendingEq = p.EqInternalDb;
                dirty = true;
            }
        }

        public void Apply(ChainSettings s)
        {
            Apply(Prepare(s));
        }

        public void FadeInFromSilence()
        {
            Interlocked.Exchange(ref fadeRequest, FadeFromSilence);
        }

        /// <summary>Fondu vers le silence en 30 ms (avant de fermer la sortie des prothèses : pas de clic).</summary>
        public void FadeOut()
        {
            Interlocked.Exchange(ref fadeRequest, FadeToSilence);
        }

        /// <summary>Gain de reprise à 0 sans rampe : rien n'est envoyé (flux rouvert pendant une pause ou une veille).</summary>
        public void Mute()
        {
            Interlocked.Exchange(ref fadeRequest, FadeMute);
        }

        /// <summary>Retour au plein niveau en 30 ms, depuis le gain courant (fondu de sortie interrompu).</summary>
        public void FadeIn()
        {
            Interlocked.Exchange(ref fadeRequest, FadeToFull);
        }

        /// <summary>
        /// Coupure d'un son de Windows, à l'ENTRÉE de la chaîne (avant pré-gain, égaliseur, compresseur et chemin brut) :
        /// silence en 5 ms, reprise en 30 ms. Le compresseur et son graphe ne voient pas le son coupé ; le fondu de
        /// pause/veille est un gain distinct, les deux se multiplient. Pris en compte au début du Process suivant.
        /// </summary>
        public bool SystemSoundCut
        {
            get { return systemCutRequested; }
            set { systemCutRequested = value; }
        }

        /// <summary>Traite en place sampleCount échantillons entrelacés (trames x canaux).</summary>
        public void Process(float[] buf, int sampleCount)
        {
            ChainSettings take = null;
            double[] takeEq = null;
            lock (sync)
            {
                if (dirty)
                {
                    take = pending;
                    takeEq = pendingEq;
                    dirty = false;
                }
            }
            if (take != null) ApplySettings(take, takeEq);

            int req = Interlocked.Exchange(ref fadeRequest, FadeNone);
            if (req == FadeFromSilence)
            {
                fade.Jump(0.0);
                fade.SetTarget(1.0);
            }
            else if (req == FadeToSilence)
            {
                fade.SetTarget(0.0);
            }
            else if (req == FadeToFull)
            {
                fade.SetTarget(1.0);
            }
            else if (req == FadeMute)
            {
                fade.Jump(0.0);
            }

            bool cutNow = systemCutRequested;
            if (cutNow != systemCutApplied)
            {
                systemCutApplied = cutNow;
                if (cutNow) systemCut.SetTarget(0.0, systemCutDownSamples);
                else systemCut.SetTarget(1.0);
            }

            double wantedMix = bypass ? 1.0 : 0.0;
            if (!started)
            {
                started = true;
                mixTarget = wantedMix;
                mix.Jump(wantedMix);
            }
            else if (wantedMix != mixTarget)
            {
                mixTarget = wantedMix;
                mix.SetTarget(wantedMix);
            }

            compressorInputPeak = 0f;
            int ch = Channels;
            int usable = (sampleCount / ch) * ch;
            for (int pos = 0; pos < usable; pos += chunkSamples)
            {
                int n = Math.Min(chunkSamples, usable - pos);
                ProcessChunk(buf, pos, n);
            }
            // Un reste incomplet de trame ne passerait pas par le limiteur : on le met à zéro.
            for (int i = usable; i < sampleCount; i++) buf[i] = 0f;
        }

        private void ApplySettings(ChainSettings s, double[] internalEq)
        {
            if (!settingsApplied)
            {
                Array.Copy(internalEq, currentEq, GraphicEq.BandCount);
                Array.Copy(internalEq, targetEq, GraphicEq.BandCount);
                eqRemaining = 0;
                eq.SetInternalGains(currentEq);
            }
            else
            {
                Array.Copy(internalEq, targetEq, GraphicEq.BandCount);
                bool differs = false;
                for (int i = 0; i < GraphicEq.BandCount; i++)
                {
                    eqStep[i] = (targetEq[i] - currentEq[i]) / eqRampBlocks;
                    if (targetEq[i] != currentEq[i]) differs = true;
                }
                eqRemaining = differs ? eqRampBlocks : 0;
            }
            double pre = Math.Pow(10.0, s.PreGainDb / 20.0);
            double vol = Math.Pow(10.0, s.VolumeDb / 20.0);
            if (!settingsApplied)
            {
                settingsApplied = true;
                preGain.Jump(pre);
                volume.Jump(vol);
            }
            else
            {
                preGain.SetTarget(pre);
                volume.SetTarget(vol);
            }
        }

        // Pendant une rampe, les gains internes de l'égaliseur avancent d'un pas par sous-bloc de 64 trames.
        private void ProcessEq(float[] wet, int n)
        {
            if (eqRemaining <= 0)
            {
                eq.Process(wet, n);
                return;
            }
            int ch = Channels;
            int frames = n / ch;
            for (int f = 0; f < frames; f += EqSubBlockFrames)
            {
                if (eqRemaining > 0)
                {
                    eqRemaining--;
                    if (eqRemaining == 0)
                        Array.Copy(targetEq, currentEq, GraphicEq.BandCount);
                    else
                        for (int i = 0; i < GraphicEq.BandCount; i++) currentEq[i] += eqStep[i];
                    eq.SetInternalGains(currentEq);
                }
                int len = Math.Min(EqSubBlockFrames, frames - f) * ch;
                if (len == wet.Length)
                {
                    eq.Process(wet, len);
                    continue;
                }
                Array.Copy(wet, f * ch, eqBlock, 0, len);
                eq.Process(eqBlock, len);
                Array.Copy(eqBlock, 0, wet, f * ch, len);
            }
        }

        private void ProcessChunk(float[] buf, int offset, int n)
        {
            int ch = Channels;
            int frames = n / ch;
            float[] wet = scratch;

            // Coupure des sons de Windows : sur l'entrée elle-même, donc sur les deux chemins.
            if (systemCut.IsRamping || systemCut.Current != 1.0)
            {
                for (int f = 0; f < frames; f++)
                {
                    double g = systemCut.Next();
                    int o = offset + f * ch;
                    for (int c = 0; c < ch; c++) buf[o + c] = (float)(buf[o + c] * g);
                }
            }

            // Chemin traité sur une copie ; l'entrée brute reste dans buf.
            for (int f = 0; f < frames; f++)
            {
                double g = preGain.Next();
                int o = f * ch;
                for (int c = 0; c < ch; c++)
                {
                    double x = buf[offset + o + c];
                    if (double.IsNaN(x) || double.IsInfinity(x)) x = 0.0;
                    wet[o + c] = (float)(x * g);
                }
            }
            ProcessEq(wet, n);
            // Niveau vu par le compresseur (graphe de la fenêtre) ; NaN ignoré, le compresseur le met à 0.
            float pk = compressorInputPeak;
            for (int i = 0; i < n; i++)
            {
                float a = Math.Abs(wet[i]);
                if (a > pk) pk = a;
            }
            if (float.IsInfinity(pk)) pk = float.MaxValue;
            compressorInputPeak = pk;
            compressor.Process(wet, n);
            for (int f = 0; f < frames; f++)
            {
                double g = volume.Next();
                int o = f * ch;
                for (int c = 0; c < ch; c++)
                    wet[o + c] = (float)(wet[o + c] * g);
            }

            // Fondu traité/brut puis gain de reprise.
            for (int f = 0; f < frames; f++)
            {
                double m = mix.Next();
                double g = fade.Next();
                int o = f * ch;
                for (int c = 0; c < ch; c++)
                {
                    double dry = buf[offset + o + c];
                    if (double.IsNaN(dry) || double.IsInfinity(dry)) dry = 0.0;
                    buf[offset + o + c] = (float)((wet[o + c] * (1.0 - m) + dry * m) * g);
                }
            }

            if (offset == 0 && n == buf.Length)
            {
                limiter.Process(buf, n);
            }
            else
            {
                // Le limiteur travaille sur le début du tampon : on lui passe le morceau dans le scratch.
                Array.Copy(buf, offset, wet, 0, n);
                limiter.Process(wet, n);
                Array.Copy(wet, 0, buf, offset, n);
            }
        }
    }
}
