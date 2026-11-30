using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Chaîne : pré-gain → égaliseur → compresseur → volume → [fondu traité/brut] → gain de reprise → limiteur.
    /// Apply, Bypass et FadeInFromSilence peuvent venir d'un autre fil que Process : ils posent
    /// une demande, prise en compte au début du Process suivant (les rampes ne sont touchées que sur le fil audio).
    /// </summary>
    public sealed class ProcessingChain
    {
        private const double RampMs = 30;
        private const int MaxChunkSamples = 65536;

        private readonly GraphicEq eq;
        private readonly Compressor compressor;
        private readonly Limiter limiter;
        private readonly GainRamp preGain;
        private readonly GainRamp volume;
        private readonly GainRamp mix;        // 0 = traité, 1 = brut
        private readonly GainRamp fade;       // gain de reprise
        private readonly float[] scratch;
        private readonly int chunkSamples;

        private readonly object sync = new object();
        private ChainSettings pending = ChainSettings.Default();   // protégé par sync, jamais modifié après dépôt
        private bool dirty = true;                                 // protégé par sync
        private volatile bool bypass;
        private volatile bool fadeRequested;

        // fil audio seulement
        private bool settingsApplied;
        private bool started;
        private double mixTarget;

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
            mix.Jump(0.0);
            chunkSamples = Math.Max(1, MaxChunkSamples / channels) * channels;
            scratch = new float[chunkSamples];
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

        public double LimiterReductionDb
        {
            get { return limiter.CurrentReductionDb; }
        }

        public bool LimiterWorkingHard
        {
            get { return limiter.IsWorkingHard; }
        }

        public void Apply(ChainSettings s)
        {
            ChainSettings c = s.Clone();
            c.Clamp();
            lock (sync)
            {
                pending = c;
                dirty = true;
            }
        }

        public void FadeInFromSilence()
        {
            fadeRequested = true;
        }

        /// <summary>Traite en place sampleCount échantillons entrelacés (trames x canaux).</summary>
        public void Process(float[] buf, int sampleCount)
        {
            ChainSettings take = null;
            lock (sync)
            {
                if (dirty)
                {
                    take = pending;
                    dirty = false;
                }
            }
            if (take != null) ApplySettings(take);

            if (fadeRequested)
            {
                fadeRequested = false;
                fade.Jump(0.0);
                fade.SetTarget(1.0);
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

        private void ApplySettings(ChainSettings s)
        {
            eq.SetGains(s.EqGainsDb);
            compressor.Configure(s.Compressor);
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

        private void ProcessChunk(float[] buf, int offset, int n)
        {
            int ch = Channels;
            int frames = n / ch;
            float[] wet = scratch;

            // Chemin traité sur une copie ; l'entrée brute reste dans buf.
            for (int f = 0; f < frames; f++)
            {
                double g = preGain.Next();
                int o = f * ch;
                for (int c = 0; c < ch; c++)
                    wet[o + c] = (float)(buf[offset + o + c] * g);
            }
            eq.Process(wet, n);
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
