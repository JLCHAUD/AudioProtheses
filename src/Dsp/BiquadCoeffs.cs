using System;

namespace AudioProtheses.Dsp
{
    /// <summary>Coefficients d'un filtre biquad (forme directe I), normalisés par a0.</summary>
    public struct BiquadCoeffs
    {
        public double B0, B1, B2, A1, A2;

        /// <summary>Filtre en cloche (peaking EQ, formules RBJ).</summary>
        public static BiquadCoeffs Peaking(double sampleRate, double freq, double q, double gainDb)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * freq / sampleRate;
            double cos = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha / a;

            BiquadCoeffs c = new BiquadCoeffs();
            c.B0 = (1.0 + alpha * a) / a0;
            c.B1 = (-2.0 * cos) / a0;
            c.B2 = (1.0 - alpha * a) / a0;
            c.A1 = (-2.0 * cos) / a0;
            c.A2 = (1.0 - alpha / a) / a0;
            return c;
        }

        /// <summary>Plafond de la compensation de la déformation bilinéaire (voir PeakingWarped).</summary>
        public const double MaxWarpFactor = 2.0;

        /// <summary>
        /// Filtre en cloche à largeur de bande constante en octaves : q fixe la largeur à basse
        /// fréquence, et près de Nyquist la largeur est élargie de w0/sin(w0) pour compenser le
        /// resserrement dû à la transformation bilinéaire. Ce facteur est plafonné à MaxWarpFactor :
        /// sans plafond, une bande 20 kHz à 44,1 kHz deviendrait une étagère couvrant tout l'aigu.
        /// Loin de Nyquist, identique à Peaking(sampleRate, freq, q, gainDb).
        /// </summary>
        public static BiquadCoeffs PeakingWarped(double sampleRate, double freq, double q, double gainDb)
        {
            double w0 = 2.0 * Math.PI * freq / sampleRate;
            double s = Math.Sin(w0);
            double warp = s > 1e-9 ? w0 / s : MaxWarpFactor;
            if (warp > MaxWarpFactor) warp = MaxWarpFactor;
            // sinh(ln2/2 · BW) = 1/(2q) à basse fréquence ; la demi-largeur est multipliée par warp.
            double halfBw = Asinh(1.0 / (2.0 * q));
            double alpha = s * Math.Sinh(halfBw * warp);
            double qEff = s / (2.0 * alpha);
            return Peaking(sampleRate, freq, qEff, gainDb);
        }

        private static double Asinh(double x)
        {
            return Math.Log(x + Math.Sqrt(x * x + 1.0));
        }

        public static BiquadCoeffs Identity()
        {
            BiquadCoeffs c = new BiquadCoeffs();
            c.B0 = 1.0;
            return c;
        }

        /// <summary>Module de la réponse en fréquence, en dB.</summary>
        public double MagnitudeDb(double freq, double sampleRate)
        {
            double w = 2.0 * Math.PI * freq / sampleRate;
            double c1 = Math.Cos(w), s1 = Math.Sin(w);
            double c2 = Math.Cos(2.0 * w), s2 = Math.Sin(2.0 * w);
            double nr = B0 + B1 * c1 + B2 * c2;
            double ni = -(B1 * s1 + B2 * s2);
            double dr = 1.0 + A1 * c1 + A2 * c2;
            double di = -(A1 * s1 + A2 * s2);
            double num = nr * nr + ni * ni;
            double den = dr * dr + di * di;
            return 10.0 * Math.Log10(num / den);
        }

        /// <summary>Traite un échantillon. L'état x1, x2, y1, y2 est dans state[offset..offset+3].</summary>
        public double Process(double x, double[] state, int offset)
        {
            double x1 = state[offset], x2 = state[offset + 1];
            double y1 = state[offset + 2], y2 = state[offset + 3];
            double y = B0 * x + B1 * x1 + B2 * x2 - A1 * y1 - A2 * y2;
            if (Math.Abs(y) < 1e-25) y = 0.0;
            if (Math.Abs(x) < 1e-25) x = 0.0;
            state[offset] = x;
            state[offset + 1] = x1;
            state[offset + 2] = y;
            state[offset + 3] = y1;
            return y;
        }
    }
}
