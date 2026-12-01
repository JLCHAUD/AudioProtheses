using System;
using System.Drawing;
using System.Windows.Forms;

namespace AudioProtheses.Ui
{
    /// <summary>
    /// Indicateur de niveau : barre horizontale de -60 à 0 dB, libellé à gauche, valeur à droite.
    /// En mode Inverted (réduction de gain), ValueDb est le changement de gain en dB (0 = aucune réduction,
    /// -6 = 6 dB de réduction) et la barre se remplit depuis la droite, en Warn.
    /// </summary>
    public sealed class LevelMeter : Control
    {
        private const double FloorDb = -60.0;

        private string _label = "";
        private double _valueDb = FloorDb;
        private bool _inverted;

        public LevelMeter()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Small;
        }

        protected override Size DefaultSize { get { return new Size(260, 24); } }

        public string Label
        {
            get { return _label; }
            set { _label = value; Invalidate(); }
        }

        public double ValueDb
        {
            get { return _valueDb; }
            set { _valueDb = value; Invalidate(); }
        }

        public bool Inverted
        {
            get { return _inverted; }
            set { _inverted = value; Invalidate(); }
        }

        /// <summary>Couleur selon le niveau : Ok sous -12, Warn de -12 à -3, Bad au-dessus de -3.</summary>
        public static Color ColorFor(double db)
        {
            if (db < -12.0) return Theme.Ok;
            if (db <= -3.0) return Theme.Warn;
            return Theme.Bad;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Panel);

            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 8 || h < 6) return;

            // NaN : traité comme le plancher ; ±Inf et hors plage : bornés.
            double db = double.IsNaN(_valueDb) ? FloorDb : UiUtil.Clamp(_valueDb, FloorDb, 0.0);

            int labelW = string.IsNullOrEmpty(_label) ? 0 : Math.Min(100, w / 3);
            int valueW = Math.Min(64, w / 3);
            int barX = labelW + (labelW > 0 ? 6 : 0);
            int barW = w - barX - valueW - 6;

            UiUtil.DrawText(g, _label, Theme.Small, Theme.Muted, new Rectangle(0, 0, labelW, h),
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            string text = db.ToString("0.0", UiUtil.Fr) + " dB";
            UiUtil.DrawText(g, text, Theme.Small, Theme.Text, new Rectangle(w - valueW, 0, valueW, h), TextFormatFlags.Right);

            if (barW < 4) return;
            int barH = Math.Max(4, Math.Min(12, h - 6));
            int barY = (h - barH) / 2;

            double frac;
            Color color;
            if (_inverted)
            {
                frac = -db / -FloorDb;   // 0 = aucune réduction, 1 = 60 dB
                color = Theme.Warn;
            }
            else
            {
                frac = (db - FloorDb) / -FloorDb;
                color = ColorFor(db);
            }
            frac = UiUtil.Clamp(frac, 0.0, 1.0);
            int fillW = (int)Math.Round(frac * barW);

            using (SolidBrush back = new SolidBrush(Theme.Grid))
            using (SolidBrush fill = new SolidBrush(color))
            {
                g.FillRectangle(back, barX, barY, barW, barH);
                if (fillW > 0)
                {
                    if (_inverted) g.FillRectangle(fill, barX + barW - fillW, barY, fillW, barH);
                    else g.FillRectangle(fill, barX, barY, fillW, barH);
                }
            }
        }
    }
}
