using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Égaliseur graphique 31 bandes (tiers d'octave), filtres en cloche larges en cascade.
    /// Les curseurs (±15 dB) ne sont pas les gains des filtres : EqCorrection calcule des gains
    /// internes pour que la réponse réelle à chaque centre vaille le curseur, sans bosses entre
    /// les centres.
    /// SetGains (curseurs, calcul de la correction) : jamais sur le fil audio.
    /// SetInternalGains (gains déjà corrigés, sans allocation) : utilisable sur le fil audio.
    /// Les deux peuvent être appelés depuis un autre fil que Process.
    /// </summary>
    public sealed class GraphicEq
    {
        public const int BandCount = 31;
        /// <summary>
        /// Q nominal des bandes. 4,32 (tiers d'octave « pur ») faisait des bosses de plusieurs dB entre
        /// les centres. 2,0 donne, après correction, un plateau dont l'ondulation reste &lt; 0,2 dB de
        /// 31,5 Hz à 16 kHz (mesuré : 0,08 dB à 48 kHz, 0,15 dB à 44,1 kHz ; testé) ; en dessous (1,8),
        /// une bande seule à ±15 entourée de 0 demande plus de ±30 dB internes.
        /// </summary>
        public const double Q = 2.0;
        public const double MinGainDb = -15;
        public const double MaxGainDb = 15;
        /// <summary>
        /// Borne des gains internes. Le cas réaliste le plus exigeant, une bande seule à ±15 entourée
        /// de bandes à 0, demande ≈ ±28 dB (ses voisines tirent en sens inverse). Au-delà, les gains ne
        /// font que se combattre entre voisines (réglage irréalisable : encoche isolée de 30 dB, curseurs
        /// alternés) : la correction régularise les seules bandes concernées plutôt que de les laisser
        /// grandir (voir EqCorrection). La sécurité auditive reste assurée par le limiteur.
        /// </summary>
        public const double MaxInternalGainDb = 30;

        public static readonly double[] Centers = new double[]
        {
            20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630,
            800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000,
            12500, 16000, 20000
        };

        public static readonly double[] OctaveCenters = new double[]
        {
            31.5, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000
        };

        private readonly double sampleRate;
        private readonly int channels;
        private readonly EqCorrection correction;
        private readonly object sync = new object();
        private readonly double[] pending = new double[BandCount];   // curseurs, protégé par sync
        private readonly double[] pendingInternal = new double[BandCount];   // gains internes, protégé par sync
        private bool dirty;                                          // protégé par sync
        private readonly double[] active = new double[BandCount];    // fil audio seulement
        private readonly BiquadCoeffs[] coeffs = new BiquadCoeffs[BandCount];
        private readonly bool[] used = new bool[BandCount];
        private readonly double[] state;                             // [canal][bande][x1,x2,y1,y2]

        public GraphicEq(double sampleRate, int channels)
        {
            this.sampleRate = sampleRate;
            this.channels = channels;
            state = new double[channels * BandCount * 4];
            for (int i = 0; i < BandCount; i++) coeffs[i] = BiquadCoeffs.Identity();
            correction = new EqCorrection(sampleRate, Q, MaxInternalGainDb);
        }

        /// <summary>Règle les curseurs (bornés à ±15 dB) et calcule la correction. Pas sur le fil audio.</summary>
        public void SetGains(double[] gainsDb)
        {
            double[] sliders = new double[BandCount];
            for (int i = 0; i < BandCount; i++) sliders[i] = Clamp(gainsDb[i]);
            double[] internalDb = correction.Solve(sliders);
            lock (sync)
            {
                Array.Copy(sliders, pending, BandCount);
                Array.Copy(internalDb, pendingInternal, BandCount);
                dirty = true;
            }
        }

        /// <summary>Gains internes pour ces curseurs (bornés au passage), sans rien appliquer. Pas sur le fil audio.</summary>
        public double[] ComputeInternalGains(double[] gainsDb)
        {
            double[] sliders = new double[BandCount];
            for (int i = 0; i < BandCount; i++) sliders[i] = Clamp(gainsDb[i]);
            return correction.Solve(sliders);
        }

        /// <summary>
        /// Applique des gains internes déjà corrigés (rampe de ProcessingChain). Sans allocation.
        /// GetGains garde alors les derniers curseurs passés à SetGains.
        /// </summary>
        public void SetInternalGains(double[] internalDb)
        {
            lock (sync)
            {
                for (int i = 0; i < BandCount; i++)
                    pendingInternal[i] = ClampInternal(internalDb[i]);
                dirty = true;
            }
        }

        /// <summary>Derniers curseurs passés à SetGains.</summary>
        public double[] GetGains()
        {
            double[] copy = new double[BandCount];
            lock (sync)
            {
                Array.Copy(pending, copy, BandCount);
            }
            return copy;
        }

        /// <summary>Gains internes en attente ou en service (ceux des filtres).</summary>
        public double[] GetInternalGains()
        {
            double[] copy = new double[BandCount];
            lock (sync)
            {
                Array.Copy(pendingInternal, copy, BandCount);
            }
            return copy;
        }

        /// <summary>Traite en place sampleCount échantillons entrelacés (trames x canaux).</summary>
        public void Process(float[] interleaved, int sampleCount)
        {
            lock (sync)
            {
                if (dirty)
                {
                    Array.Copy(pendingInternal, active, BandCount);
                    dirty = false;
                    Recompute();
                }
            }

            int frames = sampleCount / channels;
            for (int f = 0; f < frames; f++)
            {
                for (int ch = 0; ch < channels; ch++)
                {
                    int idx = f * channels + ch;
                    double x = interleaved[idx];
                    int chBase = ch * BandCount * 4;
                    for (int b = 0; b < BandCount; b++)
                    {
                        if (!used[b]) continue;
                        x = coeffs[b].Process(x, state, chBase + b * 4);
                    }
                    interleaved[idx] = (float)x;
                }
            }
        }

        /// <summary>Réponse réelle en dB des filtres (gains internes en attente), pour la courbe de l'interface.</summary>
        public double ResponseDb(double freq)
        {
            double[] g = GetInternalGains();
            double total = 0;
            for (int b = 0; b < BandCount; b++)
            {
                if (!IsActive(b, g[b])) continue;
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, Centers[b], Q, g[b]);
                total += c.MagnitudeDb(freq, sampleRate);
            }
            return total;
        }

        private bool IsActive(int band, double gainDb)
        {
            return gainDb != 0.0 && Centers[band] < sampleRate / 2.0;
        }

        // Les états des bandes restées actives sont conservés (pas de clic au changement de réglage).
        // Une bande réactivée repart d'un état nul : son historique est périmé (elle était sautée).
        private void Recompute()
        {
            for (int b = 0; b < BandCount; b++)
            {
                bool nowUsed = IsActive(b, active[b]);
                if (nowUsed && !used[b])
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        int o = ch * BandCount * 4 + b * 4;
                        state[o] = 0; state[o + 1] = 0; state[o + 2] = 0; state[o + 3] = 0;
                    }
                }
                used[b] = nowUsed;
                coeffs[b] = used[b]
                    ? BiquadCoeffs.PeakingWarped(sampleRate, Centers[b], Q, active[b])
                    : BiquadCoeffs.Identity();
            }
        }

        private static double ClampInternal(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            if (v < -MaxInternalGainDb) return -MaxInternalGainDb;
            if (v > MaxInternalGainDb) return MaxInternalGainDb;
            return v;
        }

        private static double Clamp(double v)
        {
            if (double.IsNaN(v)) return 0;
            if (v < MinGainDb) return MinGainDb;
            if (v > MaxGainDb) return MaxGainDb;
            return v;
        }

        // ---- Vue 10 bandes (octaves) ----

        public static int[] OctaveGroup(int octave)
        {
            int c = 2 + 3 * octave;
            if (octave == 0) return new int[] { 0, 1, 2, 3 };
            return new int[] { c - 1, c, c + 1 };
        }

        public static double[] OctaveView(double[] gains31)
        {
            double[] view = new double[OctaveCenters.Length];
            for (int o = 0; o < view.Length; o++)
            {
                int[] grp = OctaveGroup(o);
                double sum = 0;
                for (int i = 0; i < grp.Length; i++) sum += gains31[grp[i]];
                view[o] = sum / grp.Length;
            }
            return view;
        }

        public static void ApplyOctave(double[] gains31, int octave, double newValueDb)
        {
            int[] grp = OctaveGroup(octave);
            double sum = 0;
            for (int i = 0; i < grp.Length; i++) sum += gains31[grp[i]];
            double delta = newValueDb - sum / grp.Length;
            for (int i = 0; i < grp.Length; i++)
                gains31[grp[i]] = Clamp(gains31[grp[i]] + delta);
        }
    }
}
