using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using AudioProtheses.Dsp;
using AudioProtheses.Ui;

namespace AudioProtheses.Tests
{
    public static class CompressorGraphTests
    {
        private static CompressorSettings Comp(double threshold, double ratio, double knee, double makeup)
        {
            CompressorSettings c = CompressorSettings.Default();
            c.Enabled = true;
            c.ThresholdDb = threshold;
            c.Ratio = ratio;
            c.KneeDb = knee;
            c.MakeupDb = makeup;
            return c;
        }

        private static void Paint(Control c, int w, int h)
        {
            c.Size = new Size(w, h);
            using (Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h)))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                MethodInfo m = typeof(Control).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
                m.Invoke(c, new object[] { new PaintEventArgs(g, new Rectangle(0, 0, w, h)) });
            }
        }

        public static void CurveIsDiagonalBelowKnee()
        {
            CompressorSettings c = Comp(-24, 4, 6, 0);
            // Genou de 6 dB : il commence à -27 dB.
            for (double x = -60; x <= -27.0001; x += 0.5)
                Check.Near(CompressorCurve.OutputDb(x, c, 0, false), x, 1e-9, "sous le genou, x = " + x);
        }

        public static void CurveSlopeIsOneOverRatioAboveKnee()
        {
            CompressorSettings c = Comp(-24, 4, 6, 0);
            double a = CompressorCurve.OutputDb(-18, c, 0, false);
            double b = CompressorCurve.OutputDb(-6, c, 0, false);
            Check.Near(a, -24 + 6 / 4.0, 1e-9, "x = -18 : seuil + (x - seuil) / taux");
            Check.Near((b - a) / 12.0, 0.25, 1e-9, "pente 1/4 au-dessus du genou");
            CompressorSettings hard = Comp(-30, 2, 0, 0);
            Check.Near(CompressorCurve.OutputDb(-30.01, hard, 0, false), -30.01, 1e-9, "genou franc : diagonale juste sous le seuil");
            Check.Near(CompressorCurve.OutputDb(-10, hard, 0, false), -20, 1e-9, "genou franc : pente 1/2");
        }

        public static void CurveKneeIsContinuous()
        {
            CompressorSettings c = Comp(-24, 8, 12, 0);
            double step = 0.01;
            double prev = CompressorCurve.OutputDb(-40, c, 0, false);
            for (double x = -40 + step; x <= -5; x += step)
            {
                double y = CompressorCurve.OutputDb(x, c, 0, false);
                double dy = y - prev;
                Check.True(dy >= -1e-9 && dy <= step + 1e-9, "monotone, pente entre 0 et 1 à x = " + x);
                prev = y;
            }
            // Bords du genou : -30 et -18.
            Check.Near(CompressorCurve.OutputDb(-30, c, 0, false), -30, 1e-9, "début du genou sur la diagonale");
            Check.Near(CompressorCurve.OutputDb(-18, c, 0, false), -24 + 6 / 8.0, 1e-9, "fin du genou sur la droite de pente 1/taux");
        }

        public static void CurveAddsMakeupAndVolumeLikeTheChain()
        {
            CompressorSettings c = Comp(-24, 3, 6, 6);
            for (double x = -60; x <= 0; x += 3)
            {
                double expected = x + Compressor.StaticGainDb(x, c) + 6 - 4;
                Check.Near(CompressorCurve.OutputDb(x, c, -4, false), expected, 1e-9, "gain statique + compensation + volume, x = " + x);
            }
            c.Enabled = false;
            Check.Near(CompressorCurve.OutputDb(-10, c, -4, false), -14, 1e-9, "désactivé : ni compression ni compensation, volume seul");
            c.Enabled = true;
            Check.Near(CompressorCurve.OutputDb(-10, c, -4, true), -10, 1e-9, "brut : ni compresseur ni volume");
        }

        // Bout en bout : un niveau continu (DC, crête = niveau, pas d'écart crête/lissage) traverse la vraie chaîne
        // (pré-gain → égaliseur plat → compresseur → volume → limiteur) pendant 1 s ; l'enveloppe du compresseur
        // (attaque 10 ms, relâchement 250 ms) et le limiteur (relâchement 150 ms) sont alors stabilisés à mieux
        // que 1e-6 dB. Tolérance 0,05 dB : arrondis float et genou évalué au même niveau. Si l'ordre de la chaîne,
        // la compensation ou le volume divergent de la courbe, l'écart dépasse de loin cette tolérance.
        private static void CheckChainMatchesCurve(ChainSettings s, double[] inputDb, string what)
        {
            foreach (double inDb in inputDb)
            {
                ProcessingChain chain = new ProcessingChain(48000, 1);
                chain.Apply(s);
                float level = (float)Math.Pow(10, inDb / 20.0);
                float[] buf = new float[4800];
                double compInDb = double.NaN, outPeak = 0;
                for (int block = 0; block < 10; block++)
                {
                    for (int i = 0; i < buf.Length; i++) buf[i] = level;
                    chain.Process(buf, buf.Length);
                    compInDb = 20 * Math.Log10(chain.CompressorInputPeak);
                    outPeak = 0;
                    for (int i = buf.Length - 480; i < buf.Length; i++) outPeak = Math.Max(outPeak, Math.Abs(buf[i]));
                }
                double measured = 20 * Math.Log10(outPeak);
                double expected = CompressorCurve.Displayed(CompressorCurve.OutputDb(compInDb, s.Compressor, s.VolumeDb, false));
                Check.Near(measured, expected, 0.05, what + ", entrée " + inDb + " dB (compresseur " + compInDb.ToString("0.00") + " dB)");
            }
        }

        public static void CurveMatchesProcessingChain()
        {
            ChainSettings s = ChainSettings.Default();
            s.PreGainDb = 3;
            s.VolumeDb = -4;
            s.Compressor = Comp(-24, 4, 6, 6);
            CheckChainMatchesCurve(s, new double[] { -45, -30, -26, -24, -20, -12, -6 }, "compresseur actif");

            s.Compressor.Enabled = false;
            s.Compressor.MakeupDb = 12;
            s.VolumeDb = 2;
            CheckChainMatchesCurve(s, new double[] { -40, -20, -10 }, "compresseur désactivé (compensation ignorée)");

            s.Compressor = Comp(-30, 2, 0, 24);
            s.VolumeDb = 6;
            Check.True(CompressorCurve.IsLimited(-9, s.Compressor, 6, false), "le cas suivant est bien au plafond");
            CheckChainMatchesCurve(s, new double[] { -12, -6 }, "plafond -1 dBFS");
        }

        public static void CurveUsesClampedSettingsLikeCompressor()
        {
            CompressorSettings c = Comp(-24, 0.2, 40, 99);
            CompressorSettings k = c.Clamped();
            Check.Near(k.Ratio, 1, 0, "taux borné à 1");
            Check.Near(k.KneeDb, 12, 0, "genou borné à 12");
            Check.Near(k.MakeupDb, 24, 0, "compensation bornée à 24");
            Check.Near(CompressorCurve.OutputDb(-30, c, 0, false), -30 + 24, 1e-9, "taux 1 : seule la compensation (bornée) s'ajoute");
        }

        public static void CeilingCapsDisplayedOutput()
        {
            Check.Near(CompressorCurve.CeilingDb, -1, 0, "plafond du limiteur");
            Check.Near(CompressorCurve.Displayed(-0.2), -1, 1e-12, "au-dessus : plafonné");
            Check.Near(CompressorCurve.Displayed(-6), -6, 1e-12, "en dessous : inchangé");
            CompressorSettings c = Comp(-24, 2, 0, 18);
            Check.True(CompressorCurve.OutputDb(0, c, 0, false) > -1, "compensation forte : la courbe brute dépasse -1 dBFS");
            Check.True(CompressorCurve.IsLimited(0, c, 0, false), "ce point est écrêté par le limiteur");
            Check.True(!CompressorCurve.IsLimited(-40, c, 0, false), "un point bas ne l'est pas");
        }

        public static void ComputeSamplesWholeRange()
        {
            CompressorSettings c = Comp(-24, 4, 6, 0);
            double[] y = CompressorCurve.Compute(c, 0, false);
            Check.Equal(y.Length, CompressorCurve.Points, "nombre de points");
            Check.Near(CompressorCurve.InputAt(0), -60, 1e-12, "premier point à -60 dB");
            Check.Near(CompressorCurve.InputAt(CompressorCurve.Points - 1), 0, 1e-12, "dernier point à 0 dB");
            for (int i = 0; i < y.Length; i++)
                Check.Near(y[i], CompressorCurve.OutputDb(CompressorCurve.InputAt(i), c, 0, false), 1e-12, "point " + i);
        }

        public static void HistoryIsBoundedAndOrdered()
        {
            ReductionHistory h = new ReductionHistory(5);
            Check.Equal(h.Count, 0, "vide au départ");
            for (int i = 1; i <= 3; i++) h.Add(-i);
            Check.Equal(h.Count, 3, "3 valeurs");
            Check.Near(h[0], -1, 0, "la plus ancienne en premier");
            Check.Near(h[2], -3, 0, "la plus récente en dernier");
            for (int i = 4; i <= 8; i++) h.Add(-i);
            Check.Equal(h.Count, 5, "taille bornée à la capacité");
            for (int i = 0; i < 5; i++) Check.Near(h[i], -(i + 4), 0, "ordre après le tour, indice " + i);
            Check.Near(h.Latest, -8, 0, "dernière valeur");
            h.Add(double.NaN);
            Check.Near(h.Latest, 0, 0, "NaN rangé comme 0 (aucune réduction)");
            h.Clear();
            Check.Equal(h.Count, 0, "vidé");
        }

        public static void HistoryCoversFiveSecondsAt40Ms()
        {
            using (ReductionHistoryGraph g = new ReductionHistoryGraph())
            {
                Check.Equal(g.History.Capacity, 125, "5 s à un échantillon toutes les 40 ms");
                for (int i = 0; i < 300; i++) g.Push(-i % 30);
                Check.Equal(g.History.Count, 125, "jamais plus de 5 s");
            }
        }

        public static void GraphPrecomputesOnSettingsChange()
        {
            using (CompressorGraph g = new CompressorGraph())
            {
                CompressorSettings c = Comp(-24, 4, 6, 0);
                g.SetSettings(c, 0, false);
                Check.Near(g.ThresholdDb, -24, 0, "seuil affiché");
                Check.Near(g.OutputAt(-6), CompressorCurve.OutputDb(-6, c, 0, false), 1e-9, "courbe précalculée");
                int version = g.CurveVersion;
                g.SetSettings(c, 0, false);
                Check.Equal(g.CurveVersion, version, "mêmes réglages : pas de nouveau calcul");
                c.ThresholdDb = -30;
                Check.Near(g.ThresholdDb, -24, 0, "le graphe garde sa propre copie");
                g.SetSettings(c, 0, false);
                Check.True(g.CurveVersion != version, "réglage changé : courbe recalculée");
                Check.True(g.AccessibleDescription.Contains("-30"), "description accessible à jour : " + g.AccessibleDescription);
                c.Enabled = false;
                g.SetSettings(c, 0, false);
                Check.True(!g.Active, "compresseur désactivé : courbe grise");
                Check.True(g.AccessibleDescription.Contains("désactivé"), "description : désactivé");
                Check.True(!string.IsNullOrEmpty(g.AccessibleName), "nom accessible");
            }
        }

        public static void LimitedStateIsAccessible()
        {
            using (CompressorGraph g = new CompressorGraph())
            {
                g.SetSettings(Comp(-30, 2, 0, 24), 6, false);
                g.LiveInputDb = -6;
                Check.True(g.LiveLimited, "point au plafond");
                Check.True(g.AccessibleDescription.Contains("limité"), "description : limité : " + g.AccessibleDescription);
                g.LiveInputDb = -50;
                Check.True(!g.LiveLimited, "point bas : pas limité");
                Check.True(!g.AccessibleDescription.Contains("limité"), "description sans « limité » : " + g.AccessibleDescription);
                g.LiveInputDb = -6;
                Paint(g, 260, 230);   // repère non coloré (contour + libellé) dessiné sans erreur
            }
        }

        public static void MovingPointInvalidatesOnlyItsArea()
        {
            using (CompressorGraph g = new CompressorGraph())
            {
                g.Size = new Size(260, 230);
                g.CreateControl();
                g.SetSettings(Comp(-24, 3, 6, 0), 0, false);
                g.LiveInputDb = -30;
                System.Collections.Generic.List<Rectangle> rects = new System.Collections.Generic.List<Rectangle>();
                g.Invalidated += delegate(object o, InvalidateEventArgs e) { rects.Add(e.InvalidRect); };
                g.LiveInputDb = -20;
                Check.True(rects.Count > 0, "le déplacement du point redessine quelque chose");
                long area = 0;
                foreach (Rectangle r in rects)
                {
                    Check.True(r != g.ClientRectangle, "pas tout le contrôle");
                    area += (long)r.Width * r.Height;
                }
                Check.True(area < 260L * 230 / 2, "zone redessinée limitée au point et à ses repères : " + area);
                rects.Clear();
                g.SetSettings(Comp(-20, 3, 6, 0), 0, false);
                Check.True(rects.Count > 0, "changement de réglage : redessin complet");
            }
        }

        public static void GraphsPaintWithNastyValues()
        {
            using (CompressorGraph g = new CompressorGraph())
            using (ReductionHistoryGraph h = new ReductionHistoryGraph())
            {
                Paint(g, 260, 230);
                Paint(h, 400, 70);
                g.SetSettings(Comp(-24, 3, 6, 18), 6, false);
                double[] live = new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -120, -30, 0, 12 };
                foreach (double v in live)
                {
                    g.LiveInputDb = v;
                    Paint(g, 260, 230);
                    Paint(g, 1, 1);
                    Paint(g, 40, 30);
                    h.Push(v);
                    Paint(h, 400, 70);
                    Paint(h, 1, 1);
                    Paint(h, 30, 20);
                }
                g.SetSettings(Comp(0, 20, 0, 0), -30, true);
                Paint(g, 260, 230);
                g.SetSettings(null, double.NaN, false);
                Paint(g, 260, 230);
            }
        }
    }
}
