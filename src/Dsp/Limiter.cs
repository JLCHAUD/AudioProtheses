using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Limiteur de sécurité : attaque instantanée, relâchement 150 ms, stéréo lié.
    /// Le signal de sortie ne dépasse jamais le plafond (−1 dBFS).
    /// </summary>
    public sealed class Limiter
    {
        public const double CeilingDb = -1.0;
        private const double ReleaseSeconds = 0.150;
        private const double HardSeconds = 0.100;
        private const double HardThresholdDb = -1.0;

        private readonly int channels;
        private readonly double ceiling;
        private readonly double releaseCoef;
        private readonly int hardFrames;
        private double envelope;
        private int hardRun;
        private volatile float currentReduction;
        private volatile bool workingHard;

        public Limiter(double sampleRate, int channels)
        {
            this.channels = channels;
            ceiling = Math.Pow(10.0, CeilingDb / 20.0);
            releaseCoef = Math.Exp(-1.0 / (ReleaseSeconds * sampleRate));
            hardFrames = (int)Math.Ceiling(HardSeconds * sampleRate);
        }

        public double CurrentReductionDb
        {
            get { return currentReduction; }
            private set { currentReduction = (float)value; }
        }

        public bool IsWorkingHard
        {
            get { return workingHard; }
            private set { workingHard = value; }
        }

        /// <summary>Traite en place sampleCount échantillons entrelacés (trames x canaux).</summary>
        public void Process(float[] buf, int sampleCount)
        {
            int frames = sampleCount / channels;
            double gain = 1.0;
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
                envelope = Math.Max(peak, envelope * releaseCoef);
                if (double.IsNaN(envelope) || double.IsInfinity(envelope)) envelope = peak;
                gain = envelope > ceiling ? ceiling / envelope : 1.0;

                for (int ch = 0; ch < channels; ch++)
                {
                    double y = buf[o + ch] * gain;
                    if (!(y <= ceiling && y >= -ceiling))   // dernier recours (arrondis, NaN -> 0)
                        y = double.IsNaN(y) ? 0.0 : (y > 0 ? ceiling : -ceiling);
                    buf[o + ch] = (float)y;
                }

                // gain < 10^(-1/20) <=> réduction de plus de 1 dB
                if (gain < 0.8912509381337456) hardRun++;
                else hardRun = 0;
            }
            CurrentReductionDb = gain < 1.0 ? 20.0 * Math.Log10(gain) : 0.0;
            IsWorkingHard = hardRun >= hardFrames;
        }
    }
}
