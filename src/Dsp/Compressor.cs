using System;

namespace AudioProtheses.Dsp
{
    public sealed class CompressorSettings
    {
        public bool Enabled;
        public double ThresholdDb, Ratio, AttackMs, ReleaseMs, KneeDb, MakeupDb;

        public static CompressorSettings Default()
        {
            CompressorSettings s = new CompressorSettings();
            s.Enabled = true;
            s.ThresholdDb = -24;
            s.Ratio = 3;
            s.AttackMs = 10;
            s.ReleaseMs = 250;
            s.KneeDb = 6;
            s.MakeupDb = 0;
            return s;
        }

        public CompressorSettings Clone()
        {
            return (CompressorSettings)MemberwiseClone();
        }

        /// <summary>Copie bornée aux plages du compresseur (celle qu'applique Compressor.Configure).</summary>
        public CompressorSettings Clamped()
        {
            CompressorSettings c = Clone();
            c.ThresholdDb = Limit(c.ThresholdDb, -60, 0);
            c.Ratio = Limit(c.Ratio, 1, 20);
            c.AttackMs = Limit(c.AttackMs, 1, 200);
            c.ReleaseMs = Limit(c.ReleaseMs, 20, 1000);
            c.KneeDb = Limit(c.KneeDb, 0, 12);
            c.MakeupDb = Limit(c.MakeupDb, 0, 24);
            return c;
        }

        private static double Limit(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }

    /// <summary>
    /// Compresseur à genou doux, détection stéréo liée (crête de la trame, tous canaux).
    /// Configure peut être appelé depuis un autre fil que Process.
    /// </summary>
    public sealed class Compressor
    {
        private const double SilenceDb = -120.0;

        private readonly double sampleRate;
        private readonly int channels;
        private readonly object sync = new object();
        private CompressorSettings pending = CompressorSettings.Default();   // protégé par sync
        private bool dirty = true;                                           // protégé par sync
        private CompressorSettings active = CompressorSettings.Default();    // fil audio seulement
        private double attackCoef, releaseCoef;
        private readonly GainRamp makeupRamp;                                // rampes 30 ms, fil audio seulement
        private readonly GainRamp mixRamp;                                   // 1 = compresseur actif, 0 = contourné
        private bool configured;
        private double reductionDb;                                          // lissée, <= 0
        private volatile float currentReduction;

        public Compressor(double sampleRate, int channels)
        {
            this.sampleRate = sampleRate;
            this.channels = channels;
            makeupRamp = new GainRamp(sampleRate, 30);
            mixRamp = new GainRamp(sampleRate, 30);
        }

        public double CurrentReductionDb
        {
            get { return currentReduction; }
            private set { currentReduction = (float)value; }
        }

        public void Configure(CompressorSettings s)
        {
            CompressorSettings c = s.Clamped();
            lock (sync)
            {
                pending = c;
                dirty = true;
            }
        }

        /// <summary>Gain statique en dB (y - x) pour un niveau d'entrée en dB.</summary>
        public static double StaticGainDb(double inputDb, CompressorSettings s)
        {
            double x = inputDb;
            double t = s.ThresholdDb, r = s.Ratio, w = s.KneeDb;
            double d = 2.0 * (x - t);
            double y;
            if (w <= 0.0)
                y = d < 0.0 ? x : t + (x - t) / r;
            else if (d < -w)
                y = x;
            else if (Math.Abs(d) <= w)
            {
                double u = x - t + w / 2.0;
                y = x + (1.0 / r - 1.0) * u * u / (2.0 * w);
            }
            else
                y = t + (x - t) / r;
            return y - x;
        }

        /// <summary>Traite en place sampleCount échantillons entrelacés (trames x canaux).</summary>
        public void Process(float[] buf, int sampleCount)
        {
            lock (sync)
            {
                if (dirty)
                {
                    active = pending;
                    dirty = false;
                    attackCoef = Math.Exp(-1.0 / (active.AttackMs * 0.001 * sampleRate));
                    releaseCoef = Math.Exp(-1.0 / (active.ReleaseMs * 0.001 * sampleRate));
                    double makeupTarget = active.Enabled ? Math.Pow(10.0, active.MakeupDb / 20.0) : 1.0;
                    double mixTarget = active.Enabled ? 1.0 : 0.0;
                    if (!configured)
                    {
                        configured = true;
                        makeupRamp.Jump(makeupTarget);
                        mixRamp.Jump(mixTarget);
                    }
                    else
                    {
                        makeupRamp.SetTarget(makeupTarget);
                        mixRamp.SetTarget(mixTarget);
                    }
                }
            }

            if (!active.Enabled && !mixRamp.IsRamping && !makeupRamp.IsRamping)
            {
                reductionDb = 0;
                CurrentReductionDb = 0;
                return;
            }

            int frames = sampleCount / channels;
            for (int f = 0; f < frames; f++)
            {
                int o = f * channels;
                double peak = 0;
                for (int ch = 0; ch < channels; ch++)
                {
                    double v = buf[o + ch];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                    {
                        buf[o + ch] = 0f;
                        continue;
                    }
                    double a = Math.Abs(v);
                    if (a > peak) peak = a;
                }
                double levelDb = peak > 1e-6 ? 20.0 * Math.Log10(peak) : SilenceDb;
                double target = StaticGainDb(levelDb, active);
                double coef = target < reductionDb ? attackCoef : releaseCoef;
                reductionDb = coef * reductionDb + (1.0 - coef) * target;
                if (double.IsNaN(reductionDb) || reductionDb > 0) reductionDb = 0;
                double gain = Math.Pow(10.0, reductionDb * mixRamp.Next() / 20.0) * makeupRamp.Next();
                for (int ch = 0; ch < channels; ch++)
                    buf[o + ch] = (float)(buf[o + ch] * gain);
            }
            CurrentReductionDb = reductionDb;
        }
    }
}
