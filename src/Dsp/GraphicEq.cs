using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Égaliseur graphique 31 bandes (tiers d'octave), filtres en cloche en cascade.
    /// SetGains peut être appelé depuis un autre fil que Process.
    /// </summary>
    public sealed class GraphicEq
    {
        public const int BandCount = 31;
        public const double Q = 4.32;
        public const double MinGainDb = -15;
        public const double MaxGainDb = 15;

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
        private readonly object sync = new object();
        private readonly double[] pending = new double[BandCount];   // protégé par sync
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
        }

        public void SetGains(double[] gainsDb)
        {
            lock (sync)
            {
                for (int i = 0; i < BandCount; i++)
                    pending[i] = Clamp(gainsDb[i]);
                dirty = true;
            }
        }

        public double[] GetGains()
        {
            double[] copy = new double[BandCount];
            lock (sync)
            {
                Array.Copy(pending, copy, BandCount);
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
                    Array.Copy(pending, active, BandCount);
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

        /// <summary>Réponse en dB des gains demandés (dernier SetGains), pour la courbe de l'interface.</summary>
        public double ResponseDb(double freq)
        {
            double[] g = GetGains();
            double total = 0;
            for (int b = 0; b < BandCount; b++)
            {
                if (!IsActive(b, g[b])) continue;
                BiquadCoeffs c = BiquadCoeffs.Peaking(sampleRate, Centers[b], Q, g[b]);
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
                    ? BiquadCoeffs.Peaking(sampleRate, Centers[b], Q, active[b])
                    : BiquadCoeffs.Identity();
            }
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
