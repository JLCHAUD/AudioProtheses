using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AudioProtheses.Ui
{
    /// <summary>Curseur horizontal d'un paramètre (libellé, valeur arrondie au pas, unité).</summary>
    public sealed class ParamSlider : Control
    {
        private const int Pad = 8;
        private const int KnobSize = 12;

        private string _label = "";
        private string _unit = "";
        private double _min;
        private double _max = 100;
        private double _step = 1;
        private double _value;
        private bool _dragging;
        private int _wheelAcc;

        public event EventHandler ValueChanged;

        public ParamSlider()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Font;
        }

        protected override Size DefaultSize { get { return new Size(260, 48); } }

        public string Label
        {
            get { return _label; }
            set { _label = value; Invalidate(); }
        }

        public string Unit
        {
            get { return _unit; }
            set { _unit = value; Invalidate(); }
        }

        public double Min
        {
            get { return _min; }
            set { _min = value; Resnap(); }
        }

        public double Max
        {
            get { return _max; }
            set { _max = value; Resnap(); }
        }

        public double Step
        {
            get { return _step; }
            set { _step = value; Resnap(); }
        }

        /// <summary>Valeur bornée et arrondie au pas. L'affectation ne lève pas ValueChanged.</summary>
        public double Value
        {
            get { return _value; }
            set
            {
                if (double.IsNaN(value)) return;
                _value = Snap(value, _min, _max, _step);
                Invalidate();
            }
        }

        private void Resnap()
        {
            _value = Snap(_value, _min, _max, _step);
            Invalidate();
        }

        /// <summary>Borne dans [min, max] puis arrondit au pas (à partir de min).</summary>
        internal static double Snap(double v, double min, double max, double step)
        {
            if (double.IsNaN(min) || double.IsNaN(max) || !(max > min))
                return double.IsNaN(min) ? 0.0 : min;
            double r = UiUtil.Clamp(v, min, max);
            if (step > 0 && UiUtil.IsFinite(step))
            {
                r = min + Math.Round((r - min) / step, MidpointRounding.AwayFromZero) * step;
                r = Math.Round(r, 10);
                r = UiUtil.Clamp(r, min, max);
            }
            return r;
        }

        /// <summary>Valeur pour une position X dans une piste de largeur width. X borné ; largeur ≤ 0 donne min.</summary>
        public static double XToValue(float x, float width, double min, double max, double step)
        {
            if (!(width > 0) || !(max > min)) return min;
            double t = float.IsNaN(x) ? 0.0 : UiUtil.Clamp(x / width, 0.0, 1.0);
            return Snap(min + t * (max - min), min, max, step);
        }

        private double EffectiveStep
        {
            get { return (_step > 0 && UiUtil.IsFinite(_step)) ? _step : (_max - _min) / 100.0; }
        }

        private void SetByUser(double v)
        {
            double nv = Snap(v, _min, _max, _step);
            if (nv == _value) return;
            _value = nv;
            Invalidate();
            EventHandler h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void SetFromMouse(int x)
        {
            SetByUser(XToValue(x - Pad, ClientSize.Width - 2 * Pad, _min, _max, _step));
        }

        private string FormatValue()
        {
            double s = Math.Abs(_step);
            int dec = 0;
            while (dec < 4 && UiUtil.IsFinite(s))
            {
                double scaled = s * Math.Pow(10, dec);
                if (Math.Abs(scaled - Math.Round(scaled)) < 1e-9) break;
                dec++;
            }
            string text = _value.ToString("F" + dec, UiUtil.Fr);
            if (!string.IsNullOrEmpty(_unit)) text += " " + _unit;
            return text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Panel);

            int w = ClientSize.Width, h = ClientSize.Height;
            int trackW = w - 2 * Pad;
            if (trackW < 8 || h < 16) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int trackY = h - 10;
            int textH = Math.Max(0, trackY - KnobSize / 2 - 2);
            Rectangle area = new Rectangle(Pad, 0, trackW, textH);
            UiUtil.DrawText(g, _label, Theme.Font, Theme.Text, area, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            UiUtil.DrawText(g, FormatValue(), Theme.Font, Theme.Muted, area, TextFormatFlags.Right);

            double frac = 0.0;
            if (_max > _min && !double.IsNaN(_value))
                frac = UiUtil.Clamp((_value - _min) / (_max - _min), 0.0, 1.0);
            float kx = Pad + (float)(frac * trackW);

            using (Pen track = new Pen(Theme.Grid, 4f))
            using (Pen fill = new Pen(Theme.Accent, 4f))
            using (SolidBrush knob = new SolidBrush(Theme.Text))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                fill.StartCap = LineCap.Round; fill.EndCap = LineCap.Round;
                g.DrawLine(track, Pad, trackY, Pad + trackW, trackY);
                if (kx > Pad) g.DrawLine(fill, Pad, trackY, kx, trackY);
                g.FillEllipse(knob, kx - KnobSize / 2f, trackY - KnobSize / 2f, KnobSize, KnobSize);
                if (Focused)
                {
                    using (Pen ring = new Pen(Theme.Accent, 1.5f))
                    {
                        g.DrawEllipse(ring, kx - KnobSize / 2f - 2.5f, trackY - KnobSize / 2f - 2.5f, KnobSize + 5f, KnobSize + 5f);
                    }
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            _dragging = true;
            SetFromMouse(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && (e.Button & MouseButtons.Left) != 0) SetFromMouse(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Focused) Focus();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!ClientRectangle.Contains(e.Location)) return;
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            _wheelAcc += e.Delta;
            int notches = _wheelAcc / 120;
            if (notches == 0) return;
            _wheelAcc -= notches * 120;
            SetByUser(_value + notches * EffectiveStep);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    SetByUser(_value - EffectiveStep);
                    e.Handled = true;
                    break;
                case Keys.Right:
                case Keys.Up:
                    SetByUser(_value + EffectiveStep);
                    e.Handled = true;
                    break;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }
    }
}
