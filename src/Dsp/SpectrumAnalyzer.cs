using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Spectre en 31 bandes de tiers d'octave sur les 4096 derniers échantillons (fenêtre de Hann).
    /// Fil d'interface seulement (tableaux de travail partagés, pas thread-safe).
    /// Le tableau renvoyé par ThirdOctaveDb est réutilisé à chaque appel (à copier si conservé).
    /// </summary>
    public sealed class SpectrumAnalyzer
    {
        public const int Size = 4096;
        public const double FloorDb = -120;

        private readonly double[] window = new double[Size];
        private readonly double[] re = new double[Size];
        private readonly double[] im = new double[Size];
        private readonly double[] result = new double[GraphicEq.BandCount];
        private readonly int[] firstBin = new int[GraphicEq.BandCount];
        private readonly int[] lastBin = new int[GraphicEq.BandCount];
        private readonly double norm;

        public SpectrumAnalyzer(double sampleRate)
        {
            double binWidth = sampleRate / Size;
            double sumSq = 0;
            for (int i = 0; i < Size; i++)
            {
                window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size);
                sumSq += window[i] * window[i];
            }
            // Sinus d'amplitude A : la somme des |X|^2 sur les cases positives vaut A^2 * N * sumSq / 4
            // (Parseval : N * somme((x*w)^2) = N * A^2/2 * sumSq, moitié positive). On divise par ce
            // facteur : A = 1 donne 1, soit 0 dBFS, quand toute l'énergie est dans la bande.
            norm = 1.0 / (Size * sumSq / 4.0);

            double edge = Math.Pow(2, 1.0 / 6.0);
            int nyquistBin = Size / 2;
            for (int b = 0; b < GraphicEq.BandCount; b++)
            {
                double fc = GraphicEq.Centers[b];
                int lo = (int)Math.Ceiling(fc / edge / binWidth);
                int hi = (int)Math.Floor(fc * edge / binWidth);
                if (hi > nyquistBin) hi = nyquistBin;
                if (lo < 1) lo = 1;
                if (lo > hi)
                {
                    // Aucune case dans la bande : la plus proche du centre.
                    int k = (int)Math.Round(fc / binWidth);
                    if (k < 1) k = 1;
                    if (k > nyquistBin) k = nyquistBin;
                    lo = k; hi = k;
                }
                firstBin[b] = lo;
                lastBin[b] = hi;
            }
        }

        public double[] ThirdOctaveDb(float[] mono)
        {
            int len = mono == null ? 0 : mono.Length;
            int take = len < Size ? len : Size;
            int pad = Size - take;
            int src = len - take;
            for (int i = 0; i < pad; i++) { re[i] = 0; im[i] = 0; }
            for (int i = 0; i < take; i++)
            {
                double v = mono[src + i];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                re[pad + i] = v * window[pad + i];
                im[pad + i] = 0;
            }
            Fft.Transform(re, im);

            for (int b = 0; b < GraphicEq.BandCount; b++)
            {
                double p = 0;
                for (int k = firstBin[b]; k <= lastBin[b]; k++)
                    p += re[k] * re[k] + im[k] * im[k];
                p *= norm;
                result[b] = p <= 1e-12 ? FloorDb : Math.Max(FloorDb, 10 * Math.Log10(p));
            }
            return result;
        }
    }
}
