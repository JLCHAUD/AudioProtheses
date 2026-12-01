using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using AudioProtheses.Ui;

namespace AudioProtheses.Tests
{
    public static class UiControlsTests
    {
        // Appel direct de OnPaint par réflexion : une exception remonte en TargetInvocationException
        // (DrawToBitmap l'avale sous PowerShell 5.1).
        private static void Paint(Control c, int w, int h)
        {
            c.Size = new Size(w, h);
            using (Bitmap bmp = new Bitmap(w, h))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                PaintOn(c, g, w, h);
            }
        }

        private static void PaintOn(Control c, Graphics g, int w, int h)
        {
            MethodInfo m = typeof(Control).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
            m.Invoke(c, new object[] { new PaintEventArgs(g, new Rectangle(0, 0, w, h)) });
        }

        private static void Call(Control c, string name, EventArgs e)
        {
            MethodInfo m = typeof(Control).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (m == null) throw new InvalidOperationException("méthode introuvable : " + name);
            m.Invoke(c, new object[] { e });
        }

        private static MouseEventArgs Mouse(MouseButtons b, int x, int y, int delta)
        {
            return new MouseEventArgs(b, 1, x, y, delta);
        }

        private static BandSliders NewBands(List<BandChangedEventArgs> log)
        {
            BandSliders s = new BandSliders();
            s.Size = new Size(600, 200);
            string[] labels = new string[31];
            for (int i = 0; i < 31; i++) labels[i] = "b" + i;
            s.Labels = labels;
            s.Values = new double[31];
            s.ValueChanged += delegate(object o, BandChangedEventArgs e) { log.Add(e); };
            return s;
        }

        private static double[] Filled(int n, double v)
        {
            double[] a = new double[n];
            for (int i = 0; i < n; i++) a[i] = v;
            return a;
        }

        public static void FreqMapping()
        {
            Check.Near(EqGraph.FreqToX(20, 1000), 0, 0.01, "20 Hz");
            Check.Near(EqGraph.FreqToX(20000, 1000), 1000, 0.01, "20 kHz");
            Check.Near(EqGraph.XToFreq(EqGraph.FreqToX(1000, 800), 800), 1000, 0.5, "aller-retour 1 kHz");
        }

        public static void DbMapping()
        {
            Check.Near(EqGraph.DbToY(15, 300), 0, 0.01, "+15 dB");
            Check.Near(EqGraph.DbToY(-15, 300), 300, 0.01, "-15 dB");
            Check.Near(EqGraph.DbToY(0, 300), 150, 0.01, "0 dB");
        }

        public static void SliderSnapsToHalfDb()
        {
            double v = BandSliders.YToDb(37.3f, 300, -15, 15);
            Check.True(v >= -15 && v <= 15, "dans [-15, 15]");
            Check.Near(v * 2, Math.Round(v * 2), 1e-9, "multiple de 0,5");
        }

        public static void ParamSliderSnapsToStep()
        {
            Check.Near(ParamSlider.XToValue(333, 1000, -60, 0, 1), -40, 1e-9, "pas de 1");
        }

        public static void MappingsClampOutOfRange()
        {
            Check.Near(EqGraph.XToFreq(-50, 1000), 20, 1e-9, "X negatif");
            Check.Near(EqGraph.XToFreq(5000, 1000), 20000, 1e-6, "X au-dela");
            Check.Near(EqGraph.XToFreq(10, 0), 20, 1e-9, "largeur 0");
            Check.Near(EqGraph.FreqToX(1, 1000), 0, 0.01, "1 Hz borne");
            Check.Near(EqGraph.FreqToX(1e9, 1000), 1000, 0.01, "1 GHz borne");
            Check.Near(EqGraph.DbToY(100, 300), 0, 0.01, "+100 dB borne");
            Check.Near(EqGraph.DbToY(-100, 300), 300, 0.01, "-100 dB borne");
            Check.Near(ParamSlider.XToValue(-5, 1000, -60, 0, 1), -60, 1e-9, "param X negatif");
            Check.Near(ParamSlider.XToValue(5000, 1000, -60, 0, 1), 0, 1e-9, "param X au-dela");
            Check.Near(ParamSlider.XToValue(10, 0, -60, 0, 1), -60, 1e-9, "param largeur 0");
            Check.Near(BandSliders.YToDb(-10, 300, -15, 15), 15, 1e-9, "Y negatif = max");
            Check.Near(BandSliders.YToDb(999, 300, -15, 15), -15, 1e-9, "Y au-dela = min");
            Check.Near(BandSliders.YToDb(10, 0, -15, 15), -15, 1e-9, "hauteur 0");
        }

        public static void ControlsPaintWithoutError()
        {
            using (EqGraph g = new EqGraph())
            {
                g.Response = delegate(double f) { return 0.0; };
                g.SpectrumDb = Filled(31, -120);
                Paint(g, 400, 200);
                using (Bitmap bmp = new Bitmap(400, 200))
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.Clear(Color.Magenta);
                    PaintOn(g, gr, 400, 200);
                    Check.Equal(bmp.GetPixel(1, 1).ToArgb(), Theme.Background.ToArgb(), "le dessin a eu lieu (fond)");
                }
            }
            using (BandSliders s = new BandSliders())
            {
                s.Labels = new string[] { "20", "25", "31" };
                s.Values = new double[] { 0, 3.5, -2 };
                Paint(s, 400, 200);
            }
            using (ParamSlider p = new ParamSlider())
            {
                p.Label = "Seuil"; p.Unit = "dB";
                p.Min = -60; p.Max = 0; p.Step = 1; p.Value = -20;
                Paint(p, 400, 200);
            }
            using (LevelMeter m = new LevelMeter())
            {
                m.Label = "Entree"; m.ValueDb = -18;
                Paint(m, 400, 200);
                m.Inverted = true; m.ValueDb = -6;
                Paint(m, 400, 200);
            }
        }

        public static void ControlsPaintWithNastyValues()
        {
            int[] sizes = new int[] { 1, 400 };
            foreach (int w in sizes)
            {
                int h = (w == 1) ? 1 : 200;

                using (EqGraph g = new EqGraph())
                {
                    double[] spec = Filled(31, -50);
                    spec[0] = double.NaN; spec[1] = double.PositiveInfinity; spec[2] = double.NegativeInfinity;
                    g.SpectrumDb = spec;
                    g.Response = delegate(double f) { return double.NaN; };
                    g.PreGainDb = double.NaN;
                    Paint(g, w, h);
                    g.Response = delegate(double f) { return f < 1000 ? double.PositiveInfinity : double.NegativeInfinity; };
                    g.PreGainDb = 3;
                    Paint(g, w, h);
                    g.Response = delegate(double f) { throw new InvalidOperationException("boum"); };
                    Paint(g, w, h);
                    g.Response = null;
                    g.SpectrumDb = new double[10];
                    Paint(g, w, h);
                    g.SpectrumDb = null;
                    Paint(g, w, h);
                }

                using (BandSliders s = new BandSliders())
                {
                    s.Values = new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 3, 1000, -1000 };
                    s.Labels = new string[] { "a", "b", "c" };
                    Paint(s, w, h);
                    s.Labels = null;
                    Paint(s, w, h);
                    s.Values = null;
                    Paint(s, w, h);
                    s.Min = 5; s.Max = 5;
                    s.Values = new double[] { 1, 2 };
                    Paint(s, w, h);
                }

                using (ParamSlider p = new ParamSlider())
                {
                    p.Label = null; p.Unit = null;
                    p.Min = 5; p.Max = 5; p.Step = 0;
                    Paint(p, w, h);
                    p.Value = double.NaN;
                    p.Min = double.NaN;
                    Paint(p, w, h);
                }

                using (LevelMeter m = new LevelMeter())
                {
                    double[] bad = new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1000, 1000 };
                    foreach (double v in bad)
                    {
                        m.Inverted = false; m.ValueDb = v; Paint(m, w, h);
                        m.Inverted = true; Paint(m, w, h);
                    }
                    m.Label = null;
                    Paint(m, w, h);
                }
            }
        }

        public static void BandSlidersCopyValuesAndStaySilent()
        {
            using (BandSliders s = new BandSliders())
            {
                int raised = 0;
                s.ValueChanged += delegate(object o, BandChangedEventArgs e) { raised++; };
                double[] mine = new double[] { 1, 2, 3 };
                s.Values = mine;
                mine[0] = 99;
                Check.Near(s.Values[0], 1, 1e-9, "pas d'alias");
                s.Values = new double[] { 4, 5 };
                Check.True(raised == 0, "affecter Values ne leve pas ValueChanged");
            }
        }

        public static void ParamSliderValueClampsAndSnaps()
        {
            using (ParamSlider p = new ParamSlider())
            {
                int raised = 0;
                p.ValueChanged += delegate(object o, EventArgs e) { raised++; };
                p.Min = -60; p.Max = 0; p.Step = 1;
                p.Value = -20.4;
                Check.Near(p.Value, -20, 1e-9, "arrondi au pas");
                p.Value = 50;
                Check.Near(p.Value, 0, 1e-9, "borne haute");
                p.Value = -500;
                Check.Near(p.Value, -60, 1e-9, "borne basse");
                Check.True(raised == 0, "affecter Value ne leve pas ValueChanged");
            }
        }

        public static void LevelMeterColors()
        {
            Check.Equal(LevelMeter.ColorFor(-30).ToArgb(), Theme.Ok.ToArgb(), "-30 dB");
            Check.Equal(LevelMeter.ColorFor(-12).ToArgb(), Theme.Warn.ToArgb(), "-12 dB");
            Check.Equal(LevelMeter.ColorFor(-3).ToArgb(), Theme.Warn.ToArgb(), "-3 dB");
            Check.Equal(LevelMeter.ColorFor(-2).ToArgb(), Theme.Bad.ToArgb(), "-2 dB");
        }

        // Géométrie de NewBands : 600x200, 31 bandes (19,35 px), piste de y=20 à y=182 (0 dB en y=101).

        public static void BandDragRaisesOncePerRoundedValue()
        {
            List<BandChangedEventArgs> log = new List<BandChangedEventArgs>();
            using (BandSliders s = NewBands(log))
            {
                Call(s, "OnMouseDown", Mouse(MouseButtons.Left, 10, 60, 0));
                Check.True(log.Count == 1, "mousedown : 1 evenement");
                Check.Near(log[0].ValueDb, 7.5, 1e-9, "valeur 7,5");
                Call(s, "OnMouseMove", Mouse(MouseButtons.Left, 10, 61, 0));
                Check.True(log.Count == 1, "meme valeur arrondie : pas de doublon");
                Call(s, "OnMouseMove", Mouse(MouseButtons.Left, 10, 70, 0));
                Check.True(log.Count == 2, "nouvelle valeur : 2 evenements");
                Check.Near(log[1].ValueDb, 5.5, 1e-9, "valeur 5,5");
                Call(s, "OnMouseUp", Mouse(MouseButtons.Left, 10, 70, 0));
                Check.True(log.Count == 2, "mouseup : rien");
            }
        }

        public static void BandDragIsLockedToItsBand()
        {
            List<BandChangedEventArgs> log = new List<BandChangedEventArgs>();
            using (BandSliders s = NewBands(log))
            {
                Call(s, "OnMouseDown", Mouse(MouseButtons.Left, 10, 60, 0));
                Call(s, "OnMouseMove", Mouse(MouseButtons.Left, 100, 140, 0));
                Call(s, "OnMouseMove", Mouse(MouseButtons.Left, 300, 30, 0));
                Call(s, "OnMouseUp", Mouse(MouseButtons.Left, 300, 30, 0));
                double[] v = s.Values;
                Check.True(log.Count == 3, "3 changements, tous sur la bande 0");
                foreach (BandChangedEventArgs e in log) Check.True(e.Index == 0, "index 0");
                for (int i = 1; i < v.Length; i++) Check.Near(v[i], 0, 1e-9, "bande " + i + " intacte");
                Check.Near(v[0], 13.0, 1e-9, "bande 0 suit Y");
            }
        }

        public static void BandDoubleClickResetsToZero()
        {
            List<BandChangedEventArgs> log = new List<BandChangedEventArgs>();
            using (BandSliders s = NewBands(log))
            {
                double[] v = new double[31];
                v[3] = 5;
                s.Values = v;
                Call(s, "OnMouseDoubleClick", Mouse(MouseButtons.Left, 65, 40, 0));
                Check.Near(s.Values[3], 0, 1e-9, "remis a 0");
                Check.True(log.Count == 1 && log[0].Index == 3 && log[0].ValueDb == 0, "un evenement bande 3");
            }
        }

        public static void BandWheelAccumulatesAndIgnoresOutside()
        {
            List<BandChangedEventArgs> log = new List<BandChangedEventArgs>();
            using (BandSliders s = NewBands(log))
            {
                Call(s, "OnMouseWheel", Mouse(MouseButtons.None, 65, 100, 120));
                Check.Near(s.Values[3], 0.5, 1e-9, "un cran = +0,5");
                Check.True(log.Count == 1, "1 evenement");
                for (int i = 0; i < 3; i++) Call(s, "OnMouseWheel", Mouse(MouseButtons.None, 65, 100, 30));
                Check.Near(s.Values[3], 0.5, 1e-9, "3 x 30 : rien encore");
                Call(s, "OnMouseWheel", Mouse(MouseButtons.None, 65, 100, 30));
                Check.Near(s.Values[3], 1.0, 1e-9, "4 x 30 = un pas");
                Check.True(log.Count == 2, "2 evenements");
                Call(s, "OnMouseWheel", Mouse(MouseButtons.None, -5, 100, 120));
                Call(s, "OnMouseWheel", Mouse(MouseButtons.None, 700, 100, 120));
                Call(s, "OnMouseWheel", Mouse(MouseButtons.None, 65, 300, 120));
                Check.True(log.Count == 2, "hors du controle : sans effet");
                Check.Near(s.Values[0], 0, 1e-9, "bande du bord intacte");
                Check.Near(s.Values[30], 0, 1e-9, "bande du bord droit intacte");
            }
        }

        public static void ParamSliderRaisesOnlyOnUserChange()
        {
            using (ParamSlider p = new ParamSlider())
            {
                p.Size = new Size(260, 48);
                p.Min = 0; p.Max = 100; p.Step = 1;
                int raised = 0;
                p.ValueChanged += delegate(object o, EventArgs e) { raised++; };
                p.Value = 30;
                Check.True(raised == 0, "affectation : rien");
                Call(p, "OnMouseDown", Mouse(MouseButtons.Left, 130, 30, 0));
                Check.Near(p.Value, 50, 1e-9, "clic au milieu");
                Check.True(raised == 1, "1 evenement");
                Call(p, "OnMouseMove", Mouse(MouseButtons.Left, 130, 30, 0));
                Check.True(raised == 1, "meme valeur : pas de doublon");
                Call(p, "OnMouseMove", Mouse(MouseButtons.Left, 140, 30, 0));
                Check.True(raised == 2, "valeur changee");
                Call(p, "OnMouseUp", Mouse(MouseButtons.Left, 140, 30, 0));
                double v = p.Value;
                Call(p, "OnMouseWheel", Mouse(MouseButtons.None, 100, 20, 120));
                Check.Near(p.Value, v + 1, 1e-9, "un cran = +Step");
                for (int i = 0; i < 4; i++) Call(p, "OnMouseWheel", Mouse(MouseButtons.None, 100, 20, -30));
                Check.Near(p.Value, v, 1e-9, "4 x -30 = -Step");
                int before = raised;
                Call(p, "OnMouseWheel", Mouse(MouseButtons.None, -3, 20, 120));
                Call(p, "OnMouseWheel", Mouse(MouseButtons.None, 100, 500, 120));
                Check.True(raised == before && p.Value == v, "molette hors du controle : sans effet");
                Call(p, "OnKeyDown", new KeyEventArgs(Keys.Right));
                Check.Near(p.Value, v + 1, 1e-9, "fleche droite");
                p.Value = 100;
                before = raised;
                Call(p, "OnKeyDown", new KeyEventArgs(Keys.Right));
                Check.True(raised == before, "a la borne : pas d'evenement");
            }
        }
    }
}
