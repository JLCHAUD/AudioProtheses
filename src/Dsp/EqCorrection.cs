using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Correction de l'interaction entre les bandes de l'égaliseur : à partir des curseurs, calcule
    /// les gains internes des filtres pour que la réponse réelle à chaque fréquence centrale soit
    /// égale à la valeur du curseur (des bandes larges voisines s'additionnent sinon).
    ///
    /// Méthode : matrice d'interaction M (réponse en dB de chaque filtre à chaque centre, par dB de
    /// gain, mesurée à ReferenceGainDb), résolution par moindres carrés (équations normales, Gauss),
    /// puis Refinements itérations sur la réponse réelle, qui n'est pas linéaire en gain.
    /// Si la solution exacte dépasse ±MaxInternalGainDb (réglage irréalisable, par exemple des
    /// curseurs alternés +15/−15), une régularisation de Tikhonov (λ, cherché par dichotomie) prend
    /// le compromis le plus lisse qui tient dans la borne, au lieu d'écrêter des gains qui se
    /// combattent.
    ///
    /// Immuable après construction : Solve peut être appelé depuis n'importe quel fil. Il alloue et
    /// coûte de l'ordre de la milliseconde : jamais sur le fil audio.
    /// </summary>
    public sealed class EqCorrection
    {
        public const double ReferenceGainDb = 6.0;
        public const int Refinements = 3;

        private readonly double sampleRate;
        private readonly double q;
        private readonly double maxGainDb;
        private readonly int[] bands;        // indices des bandes actives (centre < Nyquist)
        private readonly double[,] m;        // [centre i][bande j], dB par dB de gain
        private readonly double[,] mtm;      // Mᵀ M

        public EqCorrection(double sampleRate, double q, double maxInternalGainDb)
        {
            this.sampleRate = sampleRate;
            this.q = q;
            maxGainDb = maxInternalGainDb;

            int count = 0;
            for (int b = 0; b < GraphicEq.BandCount; b++)
                if (GraphicEq.Centers[b] < sampleRate / 2.0) count++;
            bands = new int[count];
            int k = 0;
            for (int b = 0; b < GraphicEq.BandCount; b++)
                if (GraphicEq.Centers[b] < sampleRate / 2.0) bands[k++] = b;

            m = new double[count, count];
            for (int j = 0; j < count; j++)
            {
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, GraphicEq.Centers[bands[j]], q, ReferenceGainDb);
                for (int i = 0; i < count; i++)
                    m[i, j] = c.MagnitudeDb(GraphicEq.Centers[bands[i]], sampleRate) / ReferenceGainDb;
            }
            mtm = new double[count, count];
            for (int i = 0; i < count; i++)
                for (int j = 0; j < count; j++)
                {
                    double s = 0;
                    for (int r = 0; r < count; r++) s += m[r, i] * m[r, j];
                    mtm[i, j] = s;
                }
        }

        /// <summary>Gains internes (31 valeurs, dB) pour des curseurs déjà bornés. Curseurs tous à 0 → zéros exacts.</summary>
        public double[] Solve(double[] sliderDb)
        {
            int n = bands.Length;
            double[] result = new double[GraphicEq.BandCount];
            double[] t = new double[n];
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                double v = sliderDb[bands[i]];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                t[i] = v;
                if (v != 0.0) any = true;
            }
            if (!any) return result;

            // 1. Solution linéaire exacte ; régularisée seulement si elle sort de la borne.
            double lambda = 0;
            double[] g = SolveRegularized(t, 0);
            if (MaxAbs(g) > maxGainDb)
            {
                double hi = 1e-3;
                double[] gh = SolveRegularized(t, hi);
                while (MaxAbs(gh) > maxGainDb && hi < 1e6)
                {
                    hi *= 4;
                    gh = SolveRegularized(t, hi);
                }
                double lo = hi / 4;
                for (int it = 0; it < 30; it++)
                {
                    double mid = Math.Sqrt(lo * hi);
                    if (MaxAbs(SolveRegularized(t, mid)) > maxGainDb) lo = mid; else hi = mid;
                }
                lambda = hi;
                g = SolveRegularized(t, lambda);
            }

            // 2. Réponse visée = prédiction linéaire de cette solution (égale aux curseurs si λ = 0).
            double[] p = new double[n];
            for (int i = 0; i < n; i++)
            {
                double s = 0;
                for (int j = 0; j < n; j++) s += m[i, j] * g[j];
                p[i] = s;
            }
            ClampAll(g);

            // 3. Raffinement sur la réponse réelle (non linéaire en gain).
            for (int it = 0; it < Refinements; it++)
            {
                double[] r = ActualAtCenters(g);
                double[] e = new double[n];
                for (int i = 0; i < n; i++) e[i] = p[i] - r[i];
                double[] d = SolveRegularized(e, lambda);
                for (int j = 0; j < n; j++) g[j] += d[j];
                ClampAll(g);
            }

            for (int j = 0; j < n; j++)
                result[bands[j]] = (double.IsNaN(g[j]) || double.IsInfinity(g[j])) ? 0.0 : g[j];
            return result;
        }

        private double[] ActualAtCenters(double[] g)
        {
            int n = bands.Length;
            double[] r = new double[n];
            for (int j = 0; j < n; j++)
            {
                if (g[j] == 0.0) continue;
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, GraphicEq.Centers[bands[j]], q, g[j]);
                for (int i = 0; i < n; i++)
                    r[i] += c.MagnitudeDb(GraphicEq.Centers[bands[i]], sampleRate);
            }
            return r;
        }

        /// <summary>Résout (MᵀM + λI) x = Mᵀ y par élimination de Gauss avec pivot partiel.</summary>
        private double[] SolveRegularized(double[] y, double lambda)
        {
            int n = bands.Length;
            double[,] a = new double[n, n];
            double[] x = new double[n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) a[i, j] = mtm[i, j];
                a[i, i] += lambda;
                double s = 0;
                for (int r = 0; r < n; r++) s += m[r, i] * y[r];
                x[i] = s;
            }
            for (int k = 0; k < n; k++)
            {
                int piv = k;
                for (int i = k + 1; i < n; i++)
                    if (Math.Abs(a[i, k]) > Math.Abs(a[piv, k])) piv = i;
                if (piv != k)
                {
                    for (int j = 0; j < n; j++)
                    {
                        double tmp = a[k, j]; a[k, j] = a[piv, j]; a[piv, j] = tmp;
                    }
                    double tx = x[k]; x[k] = x[piv]; x[piv] = tx;
                }
                double diag = a[k, k];
                if (Math.Abs(diag) < 1e-15) diag = 1e-15;
                for (int i = k + 1; i < n; i++)
                {
                    double f = a[i, k] / diag;
                    if (f == 0.0) continue;
                    for (int j = k; j < n; j++) a[i, j] -= f * a[k, j];
                    x[i] -= f * x[k];
                }
            }
            for (int k = n - 1; k >= 0; k--)
            {
                double s = x[k];
                for (int j = k + 1; j < n; j++) s -= a[k, j] * x[j];
                double diag = a[k, k];
                if (Math.Abs(diag) < 1e-15) diag = 1e-15;
                x[k] = s / diag;
            }
            return x;
        }

        private void ClampAll(double[] g)
        {
            for (int j = 0; j < g.Length; j++)
            {
                if (double.IsNaN(g[j])) g[j] = 0;
                else if (g[j] > maxGainDb) g[j] = maxGainDb;
                else if (g[j] < -maxGainDb) g[j] = -maxGainDb;
            }
        }

        private static double MaxAbs(double[] v)
        {
            double mx = 0;
            for (int i = 0; i < v.Length; i++)
            {
                double a = Math.Abs(v[i]);
                if (double.IsNaN(a)) return double.PositiveInfinity;
                if (a > mx) mx = a;
            }
            return mx;
        }
    }
}
