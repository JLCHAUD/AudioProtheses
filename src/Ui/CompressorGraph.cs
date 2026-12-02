using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AudioProtheses.Dsp;

namespace AudioProtheses.Ui
{
    /// <summary>
    /// Courbe de transfert statique de la chaîne autour du compresseur (fonctions pures) :
    /// sortie = entrée + gain statique du compresseur + compensation + volume, comme ProcessingChain
    /// (compresseur → volume → limiteur). Compresseur désactivé : ni compression ni compensation
    /// (Compressor.Process vise alors un gain de 1). Brut : la chaîne est contournée, sortie = entrée.
    /// Le limiteur plafonne ensuite à -1 dBFS.
    /// </summary>
    public static class CompressorCurve
    {
        public const double MinDb = -60.0;
        public const double MaxDb = 0.0;
        public const double CeilingDb = -1.0;      // plafond du limiteur (Limiter : 0,891251)
        public const int Points = 241;             // un point tous les 0,25 dB

        public static double InputAt(int i)
        {
            return MinDb + i * (MaxDb - MinDb) / (Points - 1);
        }

        /// <summary>Niveau de sortie (avant limiteur) pour un niveau à l'entrée du compresseur.</summary>
        public static double OutputDb(double inputDb, CompressorSettings c, double volumeDb, bool bypass)
        {
            if (bypass) return inputDb;
            return OutputClamped(inputDb, c == null ? null : c.Clamped(), volumeDb);
        }

        // k : réglages déjà bornés (Clamped), ou null (compresseur absent).
        private static double OutputClamped(double x, CompressorSettings k, double volumeDb)
        {
            double y = x;
            if (k != null && k.Enabled) y = x + Compressor.StaticGainDb(x, k) + k.MakeupDb;
            return y + (UiUtil.IsFinite(volumeDb) ? volumeDb : 0.0);
        }

        /// <summary>Ce qui sort vraiment : le limiteur plafonne à -1 dBFS.</summary>
        public static double Displayed(double outputDb)
        {
            return outputDb > CeilingDb ? CeilingDb : outputDb;
        }

        public static bool IsLimited(double inputDb, CompressorSettings c, double volumeDb, bool bypass)
        {
            return OutputDb(inputDb, c, volumeDb, bypass) > CeilingDb;
        }

        /// <summary>Sortie (avant limiteur) aux Points niveaux d'entrée de -60 à 0 dB.</summary>
        public static double[] Compute(CompressorSettings c, double volumeDb, bool bypass)
        {
            double[] y = new double[Points];
            CompressorSettings k = c == null ? null : c.Clamped();
            for (int i = 0; i < Points; i++)
            {
                double x = InputAt(i);
                y[i] = bypass ? x : OutputClamped(x, k, volumeDb);
            }
            return y;
        }
    }

    /// <summary>Historique circulaire de taille bornée (la plus ancienne valeur à l'indice 0).</summary>
    public sealed class ReductionHistory
    {
        private readonly double[] buf;
        private int start;
        private int count;

        public ReductionHistory(int capacity)
        {
            buf = new double[Math.Max(1, capacity)];
        }

        public int Capacity { get { return buf.Length; } }
        public int Count { get { return count; } }

        public double this[int i]
        {
            get
            {
                if (i < 0 || i >= count) throw new ArgumentOutOfRangeException("i");
                return buf[(start + i) % buf.Length];
            }
        }

        public double Latest
        {
            get { return count == 0 ? 0.0 : this[count - 1]; }
        }

        /// <summary>Ajoute une réduction en dB (≤ 0) ; NaN ou positif compte comme 0, -∞ comme -120.</summary>
        public void Add(double reductionDb)
        {
            double v = reductionDb;
            if (double.IsNaN(v) || v > 0) v = 0.0;
            if (v < -120.0) v = -120.0;
            if (count < buf.Length)
            {
                buf[(start + count) % buf.Length] = v;
                count++;
            }
            else
            {
                buf[start] = v;
                start = (start + 1) % buf.Length;
            }
        }

        public void Clear()
        {
            start = 0;
            count = 0;
        }
    }

    /// <summary>
    /// Courbe de transfert du compresseur : entrée du compresseur en X, sortie en Y (-60 à 0 dB),
    /// diagonale 1:1, zone du genou, seuil, plafond du limiteur à -1 dBFS et point « en direct ».
    /// La courbe est calculée à chaque changement de réglage (SetSettings), jamais dans OnPaint.
    /// </summary>
    public sealed class CompressorGraph : Control
    {
        private const int MarginLeft = 34;
        private const int MarginTop = 8;
        private const int MarginRight = 8;
        private const int MarginBottom = 20;
        private static readonly double[] GridDbs = new double[] { -60, -48, -36, -24, -12, 0 };

        private CompressorSettings settings = CompressorSettings.Default();   // copie bornée
        private double volumeDb;
        private bool bypass;
        private double[] curve;
        private int version;
        private double liveInputDb = -120;
        private bool liveLimited;

        // Coordonnées écran mises en cache (recalculées si la taille ou la courbe change).
        private PointF[] shown;
        private bool[] limited;
        private Size cachedSize;
        private int cachedVersion = -1;

        public CompressorGraph()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Small;
            TabStop = false;
            AccessibleRole = AccessibleRole.Chart;
            AccessibleName = "Courbe du compresseur";
            Recompute();
        }

        protected override Size DefaultSize { get { return new Size(250, 230); } }

        public double ThresholdDb { get { return settings.ThresholdDb; } }
        public double Ratio { get { return settings.Ratio; } }
        public double KneeDb { get { return settings.KneeDb; } }
        public double MakeupDb { get { return settings.MakeupDb; } }
        public double VolumeDb { get { return volumeDb; } }
        public bool Bypass { get { return bypass; } }

        /// <summary>Le compresseur agit sur le son (activé et pas en mode Brut).</summary>
        public bool Active { get { return settings.Enabled && !bypass; } }

        /// <summary>Augmente à chaque recalcul de la courbe (tests).</summary>
        internal int CurveVersion { get { return version; } }

        /// <summary>Copie et borne les réglages ; recalcule la courbe seulement s'ils ont changé.</summary>
        public void SetSettings(CompressorSettings c, double volume, bool bypassed)
        {
            CompressorSettings k;
            if (c == null)
            {
                k = CompressorSettings.Default();
                k.Enabled = false;
            }
            else k = c.Clamped();
            double v = UiUtil.IsFinite(volume) ? volume : 0.0;
            if (Same(k, settings) && v == volumeDb && bypassed == bypass && curve != null) return;
            settings = k;
            volumeDb = v;
            bypass = bypassed;
            Recompute();
            Invalidate();
        }

        private static bool Same(CompressorSettings a, CompressorSettings b)
        {
            return a.Enabled == b.Enabled && a.ThresholdDb == b.ThresholdDb && a.Ratio == b.Ratio
                && a.KneeDb == b.KneeDb && a.MakeupDb == b.MakeupDb;
        }

        private void Recompute()
        {
            curve = CompressorCurve.Compute(settings, volumeDb, bypass);
            version++;
            liveLimited = ComputeLimited(liveInputDb);
            AccessibleDescription = Describe();
        }

        private string Describe()
        {
            string limitedText = liveLimited ? " Son actuel : limité par le plafond de -1 dBFS." : "";
            string vol = "volume " + Fmt(volumeDb) + " dB";
            if (bypass)
                return "Mode brut : le compresseur et le volume sont contournés, la sortie suit l'entrée, plafonnée à -1 dBFS par le limiteur."
                    + limitedText;
            if (!settings.Enabled)
                return "Compresseur désactivé : la sortie suit l'entrée (" + vol + "), plafonnée à -1 dBFS par le limiteur." + limitedText;
            return "Seuil " + Fmt(settings.ThresholdDb) + " dB, taux " + Fmt(settings.Ratio) + ":1, genou " + Fmt(settings.KneeDb)
                + " dB, compensation " + Fmt(settings.MakeupDb) + " dB, " + vol
                + ". Au-dessus de -1 dBFS, le limiteur plafonne la sortie." + limitedText;
        }

        private static bool IsShown(double liveDb)
        {
            return liveDb >= CompressorCurve.MinDb && !double.IsInfinity(liveDb);
        }

        private bool ComputeLimited(double liveDb)
        {
            return IsShown(liveDb) && OutputAt(Math.Min(liveDb, CompressorCurve.MaxDb)) > CompressorCurve.CeilingDb;
        }

        /// <summary>Le son actuel touche le plafond du limiteur (point rouge, cerclé, libellé « limité »).</summary>
        public bool LiveLimited { get { return liveLimited; } }

        private static string Fmt(double v)
        {
            return v.ToString("0.#", UiUtil.Fr);
        }

        /// <summary>Sortie (avant limiteur) pour une entrée, lue dans la courbe précalculée entre -60 et 0 dB.</summary>
        public double OutputAt(double inputDb)
        {
            if (double.IsNaN(inputDb)) return double.NaN;
            if (inputDb < CompressorCurve.MinDb || inputDb > CompressorCurve.MaxDb)
                return CompressorCurve.OutputDb(inputDb, settings, volumeDb, bypass);
            double pos = (inputDb - CompressorCurve.MinDb) / (CompressorCurve.MaxDb - CompressorCurve.MinDb) * (CompressorCurve.Points - 1);
            int i = (int)Math.Floor(pos);
            if (i >= CompressorCurve.Points - 1) return curve[CompressorCurve.Points - 1];
            double f = pos - i;
            return curve[i] + (curve[i + 1] - curve[i]) * f;
        }

        /// <summary>Niveau actuel à l'entrée du compresseur (dBFS) ; sous -60 dB, le point est caché.</summary>
        public double LiveInputDb
        {
            get { return liveInputDb; }
            set
            {
                double v = double.IsNaN(value) ? -120.0 : value;
                bool wasShown = IsShown(liveInputDb);
                bool isShown = IsShown(v);
                if (Math.Abs(v - liveInputDb) < 0.05 && wasShown == isShown) return;
                // Seule la zone du point (ancien et nouveau, avec leurs repères) est redessinée.
                InvalidatePoint(liveInputDb);
                liveInputDb = v;
                InvalidatePoint(liveInputDb);
                bool lim = ComputeLimited(v);
                if (lim != liveLimited)
                {
                    liveLimited = lim;
                    AccessibleDescription = Describe();
                }
            }
        }

        // --------------------------------------------------------------- géométrie

        private const float DotRadius = 5.5f;
        private const int LimitedLabelW = 52;

        /// <summary>Position du point pour un niveau d'entrée (faux s'il est caché).</summary>
        private bool PointAt(double liveDb, Rectangle p, out float px, out float py, out bool lim)
        {
            px = 0; py = 0; lim = false;
            if (!IsShown(liveDb) || p.Width < 40) return false;
            double xin = Math.Min(liveDb, CompressorCurve.MaxDb);
            double yraw = OutputAt(xin);
            lim = yraw > CompressorCurve.CeilingDb;
            px = ToX(xin, p);
            py = ToY(CompressorCurve.Displayed(yraw), p);
            return true;
        }

        private static Rectangle LimitedLabelRect(float px, float py, Rectangle p)
        {
            int x = (int)px - 10 - LimitedLabelW;
            if (x < p.Left + 2) x = (int)px + 10;
            return new Rectangle(x, (int)py + 6, LimitedLabelW, 16);
        }

        // Le point, ses deux repères pointillés et le libellé « limité ».
        private void InvalidatePoint(double liveDb)
        {
            Rectangle p = PlotRect();
            float px, py;
            bool lim;
            if (!IsHandleCreated || !PointAt(liveDb, p, out px, out py, out lim)) return;
            int r = (int)Math.Ceiling(DotRadius) + 3;
            int x = (int)px, y = (int)py;
            Invalidate(new Rectangle(x - r, y - r, 2 * r + 1, 2 * r + 1));
            Invalidate(new Rectangle(x - 2, Math.Min(y, p.Bottom), 5, Math.Abs(p.Bottom - y) + 2));
            Invalidate(new Rectangle(p.Left, y - 2, Math.Max(0, x - p.Left) + 2, 5));
            if (lim) Invalidate(LimitedLabelRect(px, py, p));
        }

        private Rectangle PlotRect()
        {
            int side = Math.Min(ClientSize.Width - MarginLeft - MarginRight, ClientSize.Height - MarginTop - MarginBottom);
            return new Rectangle(MarginLeft, MarginTop, Math.Max(0, side), Math.Max(0, side));
        }

        private static float ToX(double db, Rectangle p)
        {
            return p.X + (float)((db - CompressorCurve.MinDb) / (CompressorCurve.MaxDb - CompressorCurve.MinDb) * p.Width);
        }

        private static float ToY(double db, Rectangle p)
        {
            double d = UiUtil.Clamp(db, CompressorCurve.MinDb - 20, CompressorCurve.MaxDb + 20);
            return p.Bottom - (float)((d - CompressorCurve.MinDb) / (CompressorCurve.MaxDb - CompressorCurve.MinDb) * p.Height);
        }

        private void UpdateCache(Rectangle p)
        {
            if (shown != null && cachedSize == ClientSize && cachedVersion == version) return;
            int n = CompressorCurve.Points;
            if (shown == null) { shown = new PointF[n]; limited = new bool[n]; }
            for (int i = 0; i < n; i++)
            {
                double y = curve[i];
                limited[i] = y > CompressorCurve.CeilingDb;
                shown[i] = new PointF(ToX(CompressorCurve.InputAt(i), p), ToY(CompressorCurve.Displayed(y), p));
            }
            cachedSize = ClientSize;
            cachedVersion = version;
        }

        // --------------------------------------------------------------- dessin

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle p = PlotRect();
            if (p.Width < 40) return;
            UpdateCache(p);
            using (SolidBrush plotBack = new SolidBrush(Theme.Background))
                g.FillRectangle(plotBack, p);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool active = Active;

            // Grille et étiquettes.
            using (Pen grid = new Pen(Theme.Grid, 1f))
            {
                for (int i = 0; i < GridDbs.Length; i++)
                {
                    float x = ToX(GridDbs[i], p);
                    float y = ToY(GridDbs[i], p);
                    g.DrawLine(grid, x, p.Top, x, p.Bottom);
                    g.DrawLine(grid, p.Left, y, p.Right, y);
                    string t = ((int)GridDbs[i]).ToString(UiUtil.Fr);
                    UiUtil.DrawText(g, t, Theme.Small, Theme.Muted, new Rectangle(0, (int)y - 8, MarginLeft - 4, 16), TextFormatFlags.Right);
                    UiUtil.DrawText(g, t, Theme.Small, Theme.Muted, new Rectangle((int)x - 16, p.Bottom + 2, 32, MarginBottom - 2),
                        TextFormatFlags.HorizontalCenter);
                }
            }

            GraphicsState beforeClip = g.Save();
            g.SetClip(p, CombineMode.Intersect);

            // Zone du genou et repère du seuil (seulement si le compresseur agit).
            if (active)
            {
                double t = settings.ThresholdDb, w = settings.KneeDb;
                if (w > 0)
                {
                    float x1 = ToX(t - w / 2, p), x2 = ToX(t + w / 2, p);
                    using (SolidBrush knee = new SolidBrush(Color.FromArgb(34, Theme.Accent)))
                        g.FillRectangle(knee, x1, p.Top, Math.Max(1f, x2 - x1), p.Height);
                }
                float tx = ToX(t, p);
                using (Pen th = new Pen(Color.FromArgb(200, Theme.Accent), 1f))
                {
                    th.DashStyle = DashStyle.Dash;
                    g.DrawLine(th, tx, p.Top, tx, p.Bottom);
                }
            }

            // Diagonale 1:1 (sans traitement).
            using (Pen diag = new Pen(Color.FromArgb(110, Theme.Muted), 1f))
            {
                diag.DashStyle = DashStyle.Dot;
                g.DrawLine(diag, ToX(CompressorCurve.MinDb, p), ToY(CompressorCurve.MinDb, p), ToX(0, p), ToY(0, p));
            }

            // Plafond du limiteur.
            float cy = ToY(CompressorCurve.CeilingDb, p);
            using (Pen ceil = new Pen(Color.FromArgb(200, Theme.Bad), 1f))
            {
                ceil.DashStyle = DashStyle.Dash;
                g.DrawLine(ceil, p.Left, cy, p.Right, cy);
            }

            // Courbe : couleur d'accent (grise si le compresseur n'agit pas) ; la partie plafonnée par le limiteur en rouge,
            // avec en pointillé ce que la courbe donnerait sans lui.
            using (Pen main = new Pen(active ? Theme.Accent : Theme.Muted, 2.5f))
            using (Pen cap = new Pen(Theme.Bad, 3f))
            using (Pen over = new Pen(Color.FromArgb(150, Theme.Bad), 1.2f))
            {
                main.LineJoin = LineJoin.Round;
                over.DashStyle = DashStyle.Dash;
                g.DrawLines(main, shown);
                for (int i = 1; i < shown.Length; i++)
                {
                    if (!limited[i] && !limited[i - 1]) continue;
                    g.DrawLine(cap, shown[i - 1], shown[i]);
                    g.DrawLine(over, ToX(CompressorCurve.InputAt(i - 1), p), ToY(curve[i - 1], p),
                        ToX(CompressorCurve.InputAt(i), p), ToY(curve[i], p));
                }
            }

            g.Restore(beforeClip);

            // Légendes dans le tracé : plafond en haut à gauche, seuil en bas, axes.
            UiUtil.DrawText(g, "plafond -1 dBFS", Theme.Small, Theme.Bad, new Rectangle(p.Left + 4, (int)cy + 1, p.Width - 8, 16), TextFormatFlags.Left);
            UiUtil.DrawText(g, "sortie", Theme.Small, Theme.Muted, new Rectangle(p.Left + 4, (int)cy + 17, p.Width / 2, 16), TextFormatFlags.Left);
            UiUtil.DrawText(g, "entrée", Theme.Small, Theme.Muted, new Rectangle(p.Left, p.Bottom - 18, p.Width - 4, 16), TextFormatFlags.Right);
            if (active)
            {
                float tx = ToX(settings.ThresholdDb, p);
                string label = "seuil " + Fmt(settings.ThresholdDb);
                int lw = 84;
                bool right = tx + 4 + lw <= p.Right - 44;   // ne pas couvrir « entrée »
                Rectangle lr = right ? new Rectangle((int)tx + 4, p.Bottom - 36, lw, 16) : new Rectangle((int)tx - 4 - lw, p.Bottom - 36, lw, 16);
                UiUtil.DrawText(g, label, Theme.Small, Theme.Accent, lr, right ? TextFormatFlags.Left : TextFormatFlags.Right);
            }
            else
            {
                string off = bypass ? "brut : sans traitement" : "compresseur désactivé";
                UiUtil.DrawText(g, off, Theme.Small, Theme.Muted, new Rectangle(p.Left + 4, p.Top + p.Height / 2 - 8, p.Width - 8, 16),
                    TextFormatFlags.HorizontalCenter);
            }

            // Point en direct.
            float px, py;
            bool lim;
            if (PointAt(liveInputDb, p, out px, out py, out lim))
            {
                using (Pen guide = new Pen(Color.FromArgb(90, Theme.Text), 1f))
                {
                    guide.DashStyle = DashStyle.Dot;
                    g.DrawLine(guide, px, p.Bottom, px, py);
                    g.DrawLine(guide, p.Left, py, px, py);
                }
                using (SolidBrush dot = new SolidBrush(lim ? Theme.Bad : Theme.Text))
                using (Pen ring = new Pen(Theme.Background, 2f))
                {
                    g.FillEllipse(dot, px - DotRadius, py - DotRadius, 2 * DotRadius, 2 * DotRadius);
                    g.DrawEllipse(ring, px - DotRadius, py - DotRadius, 2 * DotRadius, 2 * DotRadius);
                }
                if (lim)
                {
                    // Repère non coloré : un cercle clair autour du point et le mot « limité ».
                    using (Pen halo = new Pen(Theme.Text, 1.5f))
                        g.DrawEllipse(halo, px - DotRadius - 2.5f, py - DotRadius - 2.5f, 2 * DotRadius + 5f, 2 * DotRadius + 5f);
                    Rectangle lr = LimitedLabelRect(px, py, p);
                    UiUtil.DrawText(g, "limité", Theme.Small, Theme.Text, lr,
                        lr.X < px ? TextFormatFlags.Right : TextFormatFlags.Left);
                }
            }
        }
    }

    /// <summary>
    /// Bande « historique » : réduction de gain du compresseur sur les 5 dernières secondes
    /// (un échantillon par tour de la minuterie de 40 ms), échelle 0 à -24 dB, le présent à droite.
    /// </summary>
    public sealed class ReductionHistoryGraph : Control
    {
        public const int Seconds = 5;
        public const int TickMs = 40;
        public const double RangeDb = 24.0;
        private const int TextWidth = 92;
        private const int ScaleWidth = 30;
        private static readonly double[] GridDbs = new double[] { 0, -6, -12, -18, -24 };

        private readonly ReductionHistory history = new ReductionHistory(Seconds * 1000 / TickMs);
        private readonly RectangleF[] bars;
        private double describedDb = double.NaN;
        private bool bypass;

        public ReductionHistoryGraph()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Small;
            TabStop = false;
            AccessibleRole = AccessibleRole.Chart;
            AccessibleName = "Historique de la réduction de gain";
            bars = new RectangleF[history.Capacity];
            Describe(0);
        }

        protected override Size DefaultSize { get { return new Size(420, 74); } }

        public ReductionHistory History { get { return history; } }

        /// <summary>Mode Brut : le compresseur n'agit pas sur ce qui est envoyé ; bande grisée.</summary>
        public bool Bypass
        {
            get { return bypass; }
            set
            {
                if (bypass == value) return;
                bypass = value;
                Describe(history.Latest);
                Invalidate();
            }
        }

        /// <summary>Ajoute la réduction actuelle (dB, ≤ 0) et redessine.</summary>
        public void Push(double reductionDb)
        {
            history.Add(reductionDb);
            double cur = history.Latest;
            if (double.IsNaN(describedDb) || Math.Abs(Math.Round(cur * 2) - Math.Round(describedDb * 2)) >= 1) Describe(cur);
            Invalidate();
        }

        private void Describe(double cur)
        {
            describedDb = cur;
            if (bypass)
            {
                AccessibleDescription = "Brut : compresseur sans effet, aucune réduction appliquée au son envoyé.";
                return;
            }
            AccessibleDescription = "Réduction actuelle : " + Math.Abs(cur).ToString("0.0", UiUtil.Fr)
                + " dB. Bande des 5 dernières secondes, de 0 à -24 dB.";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Panel);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < TextWidth + ScaleWidth + 20 || h < 30) return;

            // Texte : titre, valeur actuelle, durée.
            double cur = history.Latest;
            int lineH = h / 3;
            UiUtil.DrawText(g, "Réduction", Theme.Small, Theme.Muted, new Rectangle(0, 0, TextWidth, lineH), TextFormatFlags.Left);
            UiUtil.DrawText(g, bypass ? "Brut" : cur.ToString("0.0", UiUtil.Fr) + " dB", Theme.Font,
                bypass ? Theme.Muted : (cur < -0.5 ? Theme.Warn : Theme.Text), new Rectangle(0, lineH, TextWidth, lineH), TextFormatFlags.Left);
            UiUtil.DrawText(g, "5 dernières s", Theme.Small, Theme.Muted, new Rectangle(0, 2 * lineH, TextWidth, h - 2 * lineH), TextFormatFlags.Left);

            Rectangle p = new Rectangle(TextWidth + ScaleWidth, 6, w - TextWidth - ScaleWidth - 2, h - 12);
            using (SolidBrush back = new SolidBrush(Theme.Background))
                g.FillRectangle(back, p);
            using (Pen grid = new Pen(Theme.Grid, 1f))
            {
                for (int i = 0; i < GridDbs.Length; i++)
                {
                    float y = p.Top + (float)(-GridDbs[i] / RangeDb * p.Height);
                    g.DrawLine(grid, p.Left, y, p.Right, y);
                    if (i % 2 == 0)
                        UiUtil.DrawText(g, ((int)GridDbs[i]).ToString(UiUtil.Fr), Theme.Small, Theme.Muted,
                            new Rectangle(TextWidth, (int)y - 8, ScaleWidth - 4, 16), TextFormatFlags.Right);
                }
            }

            if (bypass)
            {
                UiUtil.DrawText(g, "Brut : compresseur sans effet", Theme.Small, Theme.Muted, p, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                return;
            }

            // Barres depuis le haut (0 dB) vers le bas ; la plus récente au bord droit.
            int n = history.Count;
            if (n == 0) return;
            float slot = p.Width / (float)history.Capacity;
            for (int i = 0; i < n; i++)
            {
                double v = UiUtil.Clamp(history[i], -RangeDb, 0.0);
                float bh = (float)(-v / RangeDb * p.Height);
                float x = p.Right - (n - i) * slot;
                bars[i] = new RectangleF(x, p.Top, Math.Max(1f, slot), bh);
            }
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(210, Theme.Warn)))
            {
                for (int i = 0; i < n; i++)
                    if (bars[i].Height > 0.25f) g.FillRectangle(fill, bars[i]);
            }
        }
    }
}
