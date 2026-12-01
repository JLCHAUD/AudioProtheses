using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace AudioProtheses.Ui
{
    public sealed class BandChangedEventArgs : EventArgs
    {
        public BandChangedEventArgs(int index, double valueDb)
        {
            Index = index;
            ValueDb = valueDb;
        }

        public int Index { get; private set; }
        public double ValueDb { get; private set; }
    }

    /// <summary>Rangée de curseurs verticaux, un par bande de l'égaliseur.</summary>
    public sealed class BandSliders : Control
    {
        private const int TopArea = 20;      // texte de survol
        private const int BottomArea = 18;   // étiquettes
        private const double SnapDb = 0.5;

        private string[] _labels;
        private double[] _values = new double[0];
        private double _min;
        private double _max;
        private int _hover = -1;
        private bool _dragging;
        private int _dragIndex = -1;
        private int _wheelAcc;

        public event EventHandler<BandChangedEventArgs> ValueChanged;

        public BandSliders()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Small;
            _min = -15;
            _max = 15;
        }

        protected override Size DefaultSize { get { return new Size(600, 200); } }

        public string[] Labels
        {
            get { return _labels; }
            set { _labels = value; Invalidate(); }
        }

        /// <summary>Valeurs en dB. Copiées à l'affectation ; l'affectation ne lève pas ValueChanged.</summary>
        public double[] Values
        {
            get { return (double[])_values.Clone(); }
            set
            {
                _values = value == null ? new double[0] : (double[])value.Clone();
                Invalidate();
            }
        }

        public double Min
        {
            get { return _min; }
            set { _min = value; Invalidate(); }
        }

        public double Max
        {
            get { return _max; }
            set { _max = value; Invalidate(); }
        }

        /// <summary>Valeur dB pour une position Y dans une piste de hauteur height (haut = max), arrondie à 0,5 et bornée.</summary>
        public static double YToDb(float y, float height, double min, double max)
        {
            if (!(height > 0) || !(max > min)) return min;
            double t = float.IsNaN(y) ? 0.5 : UiUtil.Clamp(y / height, 0.0, 1.0);
            double db = max - t * (max - min);
            db = Math.Round(db / SnapDb, MidpointRounding.AwayFromZero) * SnapDb;
            return UiUtil.Clamp(db, min, max);
        }

        private int Count
        {
            get
            {
                int n = _values.Length;
                if (_labels != null && _labels.Length < n) n = _labels.Length;
                return n;
            }
        }

        private float TrackTop { get { return TopArea; } }
        private float TrackBottom { get { return ClientSize.Height - BottomArea; } }

        private int BandAt(int x)
        {
            int n = Count;
            int w = ClientSize.Width;
            if (n <= 0 || w <= 0) return -1;
            int i = (int)Math.Floor((double)x / w * n);
            if (i < 0) i = 0;
            if (i > n - 1) i = n - 1;
            return i;
        }

        private double SafeValue(int i)
        {
            double v = _values[i];
            if (double.IsNaN(v)) v = 0;
            double lo = Math.Min(_min, _max), hi = Math.Max(_min, _max);
            return UiUtil.Clamp(v, lo, hi);
        }

        private static string Format(double db)
        {
            return db.ToString("+0.0;-0.0;0.0", UiUtil.Fr) + " dB";
        }

        private void SetByUser(int index, double db)
        {
            if (index < 0 || index >= _values.Length) return;
            double v = UiUtil.Clamp(db, Math.Min(_min, _max), Math.Max(_min, _max));
            v = Math.Round(v / SnapDb, MidpointRounding.AwayFromZero) * SnapDb;
            if (_values[index] == v) return;
            _values[index] = v;
            Invalidate();
            EventHandler<BandChangedEventArgs> h = ValueChanged;
            if (h != null) h(this, new BandChangedEventArgs(index, v));
        }

        private void SetFromMouseY(int index, int y)
        {
            if (index < 0) return;
            float top = TrackTop;
            SetByUser(index, YToDb(y - top, TrackBottom - top, _min, _max));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Panel);

            int n = Count;
            double min = _min, max = _max;
            if (n <= 0 || !(max > min)) return;
            float top = TrackTop, bottom = TrackBottom;
            float trackH = bottom - top;
            float width = ClientSize.Width;
            if (trackH < 8 || width < n) return;

            float bw = width / n;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float y0 = top + (float)((max - UiUtil.Clamp(0.0, min, max)) / (max - min)) * trackH;
            float knobW = Math.Max(4f, Math.Min(14f, bw - 3f));
            int hover = (_hover >= 0 && _hover < n) ? _hover : -1;
            int labelStep = bw < 22f ? 2 : 1;

            using (Pen track = new Pen(Theme.Grid, 2f))
            using (Pen tick = new Pen(Theme.Muted, 1f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(160, Theme.Accent)))
            using (SolidBrush knob = new SolidBrush(Theme.Text))
            using (SolidBrush knobHot = new SolidBrush(Theme.Accent))
            {
                for (int i = 0; i < n; i++)
                {
                    float cx = i * bw + bw / 2f;
                    g.DrawLine(track, cx, top, cx, bottom);
                    g.DrawLine(tick, cx - knobW / 2f, y0, cx + knobW / 2f, y0);

                    double v = SafeValue(i);
                    float y = top + (float)((max - v) / (max - min)) * trackH;
                    float fy = Math.Min(y, y0);
                    float fh = Math.Abs(y - y0);
                    if (fh >= 0.5f) g.FillRectangle(fill, cx - 1.5f, fy, 3f, fh);
                    g.FillRectangle(i == hover ? knobHot : knob, cx - knobW / 2f, y - 3f, knobW, 6f);

                    if (_labels != null && i % labelStep == 0)
                    {
                        // Libellé centré sous son curseur.
                        int rw = (int)Math.Ceiling(bw * labelStep);
                        Rectangle r = new Rectangle((int)Math.Round(cx - rw / 2f), (int)bottom + 2, rw, BottomArea - 2);
                        UiUtil.DrawText(g, _labels[i], Theme.Small, Theme.Muted, r, TextFormatFlags.HorizontalCenter);
                    }
                }
            }

            if (hover >= 0)
            {
                string t = Format(SafeValue(hover));
                int cx = (int)Math.Round(hover * bw + bw / 2f);
                int rw = 70;
                int rx = Math.Max(0, Math.Min(ClientSize.Width - rw, cx - rw / 2));
                UiUtil.DrawText(g, t, Theme.Small, Theme.Text, new Rectangle(rx, 0, rw, TopArea), TextFormatFlags.HorizontalCenter);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Focused) Focus();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            // La bande se déduit de X ici, puis reste verrouillée jusqu'au MouseUp.
            _dragIndex = BandAt(e.X);
            _dragging = _dragIndex >= 0;
            _hover = _dragIndex;
            SetFromMouseY(_dragIndex, e.Y);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                if ((e.Button & MouseButtons.Left) != 0) SetFromMouseY(_dragIndex, e.Y);
                return;
            }
            int h = BandAt(e.X);
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging) return;
            _dragging = false;
            _dragIndex = -1;
            _hover = ClientRectangle.Contains(e.Location) ? BandAt(e.X) : -1;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            SetByUser(BandAt(e.X), 0.0);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!ClientRectangle.Contains(e.Location)) return;
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            int i = BandAt(e.X);
            if (i < 0) return;
            _wheelAcc += e.Delta;
            int notches = _wheelAcc / 120;
            if (notches == 0) return;
            _wheelAcc -= notches * 120;
            SetByUser(i, SafeValue(i) + notches * SnapDb);
        }
    }
}
