using System;

namespace AudioProtheses.Dsp
{
    /// <summary>FFT radix-2 en place (temps vers fréquence, sans normalisation).</summary>
    public static class Fft
    {
        public static void Transform(double[] re, double[] im)
        {
            if (re == null || im == null)
                throw new ArgumentException("Tableaux requis.");
            int n = re.Length;
            if (im.Length != n)
                throw new ArgumentException("re et im doivent avoir la même longueur.");
            if (n < 1 || (n & (n - 1)) != 0)
                throw new ArgumentException("La longueur doit être une puissance de 2.");

            // Permutation par inversion de bits
            int j = 0;
            for (int i = 0; i < n - 1; i++)
            {
                if (i < j)
                {
                    double t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m) { j -= m; m >>= 1; }
                j += m;
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                int half = len >> 1;
                double ang = -2.0 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int start = 0; start < n; start += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < half; k++)
                    {
                        int a = start + k, b = a + half;
                        double tr = re[b] * cr - im[b] * ci;
                        double ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }
    }
}
