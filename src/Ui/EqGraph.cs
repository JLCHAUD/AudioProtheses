using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AudioProtheses.Dsp;

namespace AudioProtheses.Ui
{
    /// <summary>Courbe de l'égaliseur avec le spectre du signal en arrière-plan.</summary>
    public sealed class EqGraph : Control
    {
        private const double MinFreq = 20.0;
        private const double MaxFreq = 20000.0;
        private const double RangeDb = 15.0;
        private const double SpectrumFloorDb = -90.0;
        private const int CurvePoints = 300;

        private const int MarginLeft = 34;
        private const int MarginTop = 6;
        private const int MarginRight = 16;
        private const int MarginBottom = 18;

        private static readonly double[] GridFreqs = new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
        private static readonly string[] GridFreqLabels = new string[] { "20", "50", "100", "200", "500", "1k", "2k", "5k", "10k", "20k" };
        private static readonly double[] GridDbs = new double[] { -15, -10, -5, 0, 5, 10, 15 };

        private Func<double, double> _response;
        private double _preGainDb;
        private double[] _spectrumDb;

        public EqGraph()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Small;
        }

        protected override Size DefaultSize { get { return new Size(600, 240); } }

        public Func<double, double> Response
        {
            get { return _response; }
            set { _response = value; Invalidate(); }
        }

        public double PreGainDb
        {
            get { return _preGainDb; }
            set { _preGainDb = value; Invalidate(); }
        }

        public double[] SpectrumDb
        {
            get { return _spectrumDb; }
            set { _spectrumDb = value; Invalidate(); }
        }

        /// <summary>Position X logarithmique (20 Hz à 20 kHz) dans [0, width]. Entrée bornée.</summary>
        public static float FreqToX(double f, float width)
        {
            if (!(width > 0)) return 0f;
            double ff = UiUtil.Clamp(f, MinFreq, MaxFreq);
            return (float)(Math.Log(ff / MinFreq) / Math.Log(MaxFreq / MinFreq) * width);
        }

        /// <summary>Fréquence pour une position X. X hors [0, width] donne les bornes ; largeur ≤ 0 donne 20 Hz.</summary>
        public static double XToFreq(float x, float width)
        {
            if (!(width > 0) || float.IsNaN(x)) return MinFreq;
            double t = UiUtil.Clamp(x / width, 0.0, 1.0);
            return MinFreq * Math.Pow(MaxFreq / MinFreq, t);
        }

        /// <summary>Position Y : +15 dB en haut, -15 dB en bas. Entrée bornée.</summary>
        public static float DbToY(double db, float height)
        {
            if (!(height > 0)) return 0f;
            double d = double.IsNaN(db) ? 0.0 : UiUtil.Clamp(db, -RangeDb, RangeDb);
            return (float)((RangeDb - d) / (2 * RangeDb) * height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Background);

            int pw = ClientSize.Width - MarginLeft - MarginRight;
            int ph = ClientSize.Height - MarginTop - MarginBottom;
            if (pw < 8 || ph < 8) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            float ox = MarginLeft;
            float oy = MarginTop;

            // Grille.
            using (Pen grid = new Pen(Theme.Grid, 1f))
            using (Pen zero = new Pen(Color.FromArgb(150, Theme.Muted), 1f))
            {
                for (int i = 0; i < GridFreqs.Length; i++)
                {
                    float x = ox + FreqToX(GridFreqs[i], pw);
                    g.DrawLine(grid, x, oy, x, oy + ph);
                }
                for (int i = 0; i < GridDbs.Length; i++)
                {
                    float y = oy + DbToY(GridDbs[i], ph);
                    g.DrawLine(GridDbs[i] == 0 ? zero : grid, ox, y, ox + pw, y);
                }
            }

            // Spectre en barres de tiers d'octave.
            double[] spec = _spectrumDb;
            if (spec != null && spec.Length == GraphicEq.Centers.Length)
            {
                using (SolidBrush bar = new SolidBrush(Color.FromArgb(64, Theme.Accent)))
                {
                    double half = Math.Pow(2.0, 1.0 / 6.0);
                    for (int i = 0; i < spec.Length; i++)
                    {
                        double db = spec[i];
                        if (double.IsNaN(db)) continue;
                        db = UiUtil.Clamp(db, SpectrumFloorDb, 0.0);
                        float h = (float)((db - SpectrumFloorDb) / -SpectrumFloorDb * ph);
                        if (h < 0.5f) continue;
                        float x1 = ox + FreqToX(GraphicEq.Centers[i] / half, pw);
                        float x2 = ox + FreqToX(GraphicEq.Centers[i] * half, pw);
                        float w = Math.Max(1f, x2 - x1 - 1f);
                        g.FillRectangle(bar, x1 + 0.5f, oy + ph - h, w, h);
                    }
                }
            }

            // Courbe : Response + PreGainDb sur 300 points logarithmiques.
            Func<double, double> response = _response;
            if (response != null)
            {
                double pre = UiUtil.IsFinite(_preGainDb) ? _preGainDb : 0.0;
                g.SetClip(new RectangleF(ox, oy, pw, ph));
                using (Pen curve = new Pen(Theme.Accent, 2.5f))
                {
                    curve.LineJoin = LineJoin.Round;
                    List<PointF> run = new List<PointF>();
                    for (int i = 0; i < CurvePoints; i++)
                    {
                        double f = MinFreq * Math.Pow(MaxFreq / MinFreq, i / (double)(CurvePoints - 1));
                        double db;
                        try { db = response(f); }
                        catch (Exception) { db = double.NaN; }
                        db += pre;
                        if (double.IsNaN(db))
                        {
                            if (run.Count >= 2) g.DrawLines(curve, run.ToArray());
                            run.Clear();
                            continue;
                        }
                        run.Add(new PointF(ox + FreqToX(f, pw), oy + DbToY(db, ph)));
                    }
                    if (run.Count >= 2) g.DrawLines(curve, run.ToArray());
                }
                g.ResetClip();
            }

            // Étiquettes des axes.
            for (int i = 0; i < GridFreqs.Length; i++)
            {
                int cx = (int)Math.Round(ox + FreqToX(GridFreqs[i], pw));
                Rectangle r = new Rectangle(cx - 16, (int)(oy + ph) + 2, 32, MarginBottom - 2);
                UiUtil.DrawText(g, GridFreqLabels[i], Theme.Small, Theme.Muted, r, TextFormatFlags.HorizontalCenter);
            }
            // Fenêtre basse (petite taille, panneau du compresseur) : une étiquette sur deux, -10, 0 et +10.
            bool sparse = ph / (double)(GridDbs.Length - 1) < 17.0;
            for (int i = 0; i < GridDbs.Length; i++)
            {
                if (sparse && GridDbs[i] % 10 != 0) continue;
                int cy = (int)Math.Round(oy + DbToY(GridDbs[i], ph));
                int v = (int)GridDbs[i];
                string t = v > 0 ? "+" + v : v.ToString();
                Rectangle r = new Rectangle(0, cy - 8, MarginLeft - 4, 16);
                UiUtil.DrawText(g, t, Theme.Small, Theme.Muted, r, TextFormatFlags.Right);
            }
        }
    }
}
