using System;

namespace AudioProtheses.Dsp
{
    /// <summary>
    /// Correction de l'interaction entre les bandes de l'égaliseur : à partir des curseurs, calcule
    /// les gains internes des filtres pour que la réponse réelle à chaque fréquence centrale soit
    /// égale à la valeur du curseur (des bandes larges voisines s'additionnent sinon).
    ///
    /// Méthode : matrice d'interaction M (réponse en dB de chaque filtre à chaque centre, par dB de
    /// gain, mesurée à ReferenceGainDb), résolution par Gauss, puis Refinements itérations sur la
    /// réponse réelle, qui n'est pas linéaire en gain.
    ///
    /// Deux garde-fous, actifs seulement là où il le faut. Les bandes concernées forment l'ensemble
    /// « souple » R ; toutes les autres gardent une équation exacte à leur centre, si bien qu'un
    /// réglage irréalisable à un endroit ne déplace pas les bandes éloignées. Pour R, on minimise
    /// (moindres carrés, complément de Schur) l'écart à leurs centres et aux milieux surveillés,
    /// plus λ_j·g_j² par bande :
    /// - Borne : une bande dont le gain interne dépasse ±MaxInternalGainDb (encoche de 30 dB,
    ///   curseurs alternés) entre dans R, et son λ part de FirstLambda et double jusqu'à ce qu'elle
    ///   rentre dans la borne (au plus deux fois le λ minimal nécessaire).
    /// - Dépassement : si la réponse réelle au milieu de deux centres dépasse de plus de
    ///   OvershootToleranceDb le curseur le plus haut (deux bandes voisines à +15 entourées de 0),
    ///   ce milieu devient une équation visant ce curseur, et les deux bandes qui l'encadrent
    ///   entrent dans R.
    ///
    /// Immuable après construction : Solve peut être appelé depuis n'importe quel fil. Il alloue et
    /// coûte de l'ordre de la milliseconde : jamais sur le fil audio.
    /// </summary>
    public sealed class EqCorrection
    {
        public const double ReferenceGainDb = 6.0;
        public const int Refinements = 3;
        public const double OvershootToleranceDb = 0.8;
        /// <summary>Intervalle non surveillé si son centre haut dépasse cette fraction de fs : la bande y est déformée quoi qu'on fasse.</summary>
        public const double WatchedMaxFraction = 0.4;
        private const double FirstLambda = 1e-4;
        private const int MaxLambdaSteps = 60;
        private const int MaxOvershootPasses = 3;

        private readonly double sampleRate;
        private readonly double q;
        private readonly double maxGainDb;
        private readonly int n;              // bandes actives (centre < Nyquist)
        private readonly int[] bands;        // leurs indices
        private readonly double[] rowFreq;   // n centres puis n − 1 milieux (moyenne géométrique)
        private readonly double[,] a;        // [ligne][bande active], dB par dB de gain

        public EqCorrection(double sampleRate, double q, double maxInternalGainDb)
        {
            this.sampleRate = sampleRate;
            this.q = q;
            maxGainDb = maxInternalGainDb;

            int count = 0;
            for (int b = 0; b < GraphicEq.BandCount; b++)
                if (GraphicEq.Centers[b] < sampleRate / 2.0) count++;
            n = count;
            bands = new int[n];
            int k = 0;
            for (int b = 0; b < GraphicEq.BandCount; b++)
                if (GraphicEq.Centers[b] < sampleRate / 2.0) bands[k++] = b;

            int rows = n > 0 ? 2 * n - 1 : 0;
            rowFreq = new double[rows];
            for (int i = 0; i < n; i++) rowFreq[i] = GraphicEq.Centers[bands[i]];
            for (int i = 0; i + 1 < n; i++) rowFreq[n + i] = Math.Sqrt(rowFreq[i] * rowFreq[i + 1]);

            a = new double[rows, n];
            for (int j = 0; j < n; j++)
            {
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, rowFreq[j], q, ReferenceGainDb);
                for (int r = 0; r < rows; r++)
                    a[r, j] = c.MagnitudeDb(rowFreq[r], sampleRate) / ReferenceGainDb;
            }
        }

        /// <summary>Gains internes (31 valeurs, dB) pour des curseurs déjà bornés. Curseurs tous à 0 → zéros exacts.</summary>
        public double[] Solve(double[] sliderDb)
        {
            double[] result = new double[GraphicEq.BandCount];
            if (n == 0) return result;
            int rows = rowFreq.Length;
            double[] y = new double[rows];   // cibles : curseurs aux centres, puis aux milieux surveillés
            bool any = false;
            double top = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                double v = sliderDb[bands[i]];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                y[i] = v;
                if (v != 0.0) any = true;
                top = Math.Max(top, v);
            }
            if (!any) return result;

            bool[] soft = new bool[n];
            bool[] mid = new bool[n - 1];
            double[] lambda = new double[n];
            double[] g = null;

            for (int pass = 0; pass <= MaxOvershootPasses; pass++)
            {
                g = SolveOnce(y, soft, mid, lambda);
                if (pass == MaxOvershootPasses) break;

                // Dépassement de la réponse réelle aux milieux, au-dessus du curseur le plus haut.
                // Les creux (lobes latéraux d'une bande seule, creux de 16 à 20 kHz à 44,1 kHz) ne
                // sont pas surveillés : sans danger, et les corriger dégraderait les centres.
                double[] r = Actual(g);
                bool added = false;
                for (int k = 0; k + 1 < n; k++)
                {
                    if (mid[k] || rowFreq[k + 1] > WatchedMaxFraction * sampleRate) continue;
                    if (r[n + k] <= top + OvershootToleranceDb) continue;
                    mid[k] = true;
                    y[n + k] = top;
                    soft[k] = true;
                    soft[k + 1] = true;
                    added = true;
                }
                if (!added) break;
            }

            for (int j = 0; j < n; j++)
                result[bands[j]] = (double.IsNaN(g[j]) || double.IsInfinity(g[j])) ? 0.0 : g[j];
            return result;
        }

        /// <summary>Solution bornée (λ locaux) puis raffinement sur la réponse réelle.</summary>
        private double[] SolveOnce(double[] y, bool[] soft, bool[] mid, double[] lambda)
        {
            int rows = rowFreq.Length;
            double[] g = Structured(y, soft, mid, lambda);
            for (int step = 0; step < MaxLambdaSteps; step++)
            {
                bool over = false;
                for (int j = 0; j < n; j++)
                {
                    if (Math.Abs(g[j]) > maxGainDb || double.IsNaN(g[j]))
                    {
                        soft[j] = true;
                        lambda[j] = lambda[j] == 0.0 ? FirstLambda : lambda[j] * 2.0;
                        over = true;
                    }
                }
                if (!over) break;
                g = Structured(y, soft, mid, lambda);
            }

            // Réponse visée = prédiction linéaire de cette solution (les curseurs, là où tout est réalisable).
            double[] p = new double[rows];
            for (int r = 0; r < rows; r++)
            {
                double s = 0;
                for (int j = 0; j < n; j++) s += a[r, j] * g[j];
                p[r] = s;
            }
            ClampAll(g);
            for (int it = 0; it < Refinements; it++)
            {
                double[] act = Actual(g);
                double[] e = new double[rows];
                for (int r = 0; r < rows; r++) e[r] = p[r] - act[r];
                double[] d = Structured(e, soft, mid, lambda);
                for (int j = 0; j < n; j++) g[j] += d[j];
                ClampAll(g);
            }
            return g;
        }

        private double[] Actual(double[] g)
        {
            int rows = rowFreq.Length;
            double[] r = new double[rows];
            for (int j = 0; j < n; j++)
            {
                if (g[j] == 0.0) continue;
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, rowFreq[j], q, g[j]);
                for (int i = 0; i < rows; i++)
                    r[i] += c.MagnitudeDb(rowFreq[i], sampleRate);
            }
            return r;
        }

        /// <summary>
        /// Bandes fermes F : équation exacte à leur centre. Bandes souples R : moindres carrés sur leurs
        /// centres et les milieux surveillés, plus λ_j·g_j². Avec g_F = M_FF⁻¹ (y_F − M_FR g_R), chaque
        /// ligne surveillée devient une équation en g_R seul (complément de Schur).
        /// </summary>
        private double[] Structured(double[] y, bool[] soft, bool[] mid, double[] lambda)
        {
            int nf = 0, nr = 0;
            for (int j = 0; j < n; j++) { if (soft[j]) nr++; else nf++; }
            int[] f = new int[nf];
            int[] rs = new int[nr];
            nf = 0; nr = 0;
            for (int j = 0; j < n; j++) { if (soft[j]) rs[nr++] = j; else f[nf++] = j; }

            // M_FF [X | z] = [M_FR | y_F]
            double[,] x = new double[nf, nr + 1];
            if (nf > 0)
            {
                double[,] mff = new double[nf, nf];
                for (int i = 0; i < nf; i++)
                {
                    for (int j = 0; j < nf; j++) mff[i, j] = a[f[i], f[j]];
                    for (int j = 0; j < nr; j++) x[i, j] = a[f[i], rs[j]];
                    x[i, nr] = y[f[i]];
                }
                Gauss(mff, x, nf, nr + 1);
            }

            double[] g = new double[n];
            if (nr > 0)
            {
                double[,] nm = new double[nr, nr + 1];
                for (int j = 0; j < nr; j++) nm[j, j] = lambda[rs[j]];
                double[] c = new double[nr];
                int rows = rowFreq.Length;
                for (int r = 0; r < rows; r++)
                {
                    bool watched = r < n ? soft[r] : mid[r - n];
                    if (!watched) continue;
                    double d = y[r];
                    for (int i = 0; i < nf; i++) d -= a[r, f[i]] * x[i, nr];
                    for (int j = 0; j < nr; j++)
                    {
                        double s = a[r, rs[j]];
                        for (int i = 0; i < nf; i++) s -= a[r, f[i]] * x[i, j];
                        c[j] = s;
                    }
                    for (int i = 0; i < nr; i++)
                    {
                        if (c[i] == 0.0) continue;
                        for (int j = 0; j < nr; j++) nm[i, j] += c[i] * c[j];
                        nm[i, nr] += c[i] * d;
                    }
                }
                double[,] sq = new double[nr, nr];
                double[,] rhs = new double[nr, 1];
                for (int i = 0; i < nr; i++)
                {
                    for (int j = 0; j < nr; j++) sq[i, j] = nm[i, j];
                    rhs[i, 0] = nm[i, nr];
                }
                Gauss(sq, rhs, nr, 1);
                for (int j = 0; j < nr; j++) g[rs[j]] = rhs[j, 0];
            }
            for (int i = 0; i < nf; i++)
            {
                double s = x[i, nr];
                for (int j = 0; j < nr; j++) s -= x[i, j] * g[rs[j]];
                g[f[i]] = s;
            }
            return g;
        }

        /// <summary>Résout m · X = b en place (b devient X), élimination de Gauss avec pivot partiel.</summary>
        private static void Gauss(double[,] m, double[,] b, int size, int cols)
        {
            for (int k = 0; k < size; k++)
            {
                int piv = k;
                for (int i = k + 1; i < size; i++)
                    if (Math.Abs(m[i, k]) > Math.Abs(m[piv, k])) piv = i;
                if (piv != k)
                {
                    for (int j = 0; j < size; j++) { double t = m[k, j]; m[k, j] = m[piv, j]; m[piv, j] = t; }
                    for (int j = 0; j < cols; j++) { double t = b[k, j]; b[k, j] = b[piv, j]; b[piv, j] = t; }
                }
                double diag = m[k, k];
                if (Math.Abs(diag) < 1e-15) diag = diag < 0 ? -1e-15 : 1e-15;
                for (int i = k + 1; i < size; i++)
                {
                    double fct = m[i, k] / diag;
                    if (fct == 0.0) continue;
                    for (int j = k; j < size; j++) m[i, j] -= fct * m[k, j];
                    for (int j = 0; j < cols; j++) b[i, j] -= fct * b[k, j];
                }
            }
            for (int k = size - 1; k >= 0; k--)
            {
                double diag = m[k, k];
                if (Math.Abs(diag) < 1e-15) diag = diag < 0 ? -1e-15 : 1e-15;
                for (int j = 0; j < cols; j++)
                {
                    double s = b[k, j];
                    for (int i = k + 1; i < size; i++) s -= m[k, i] * b[i, j];
                    b[k, j] = s / diag;
                }
            }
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
    }
}
