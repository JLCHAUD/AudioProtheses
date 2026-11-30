using System;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class DynamicsTests
    {
        public static void StaticCurveBelowKnee()
        {
            Check.Near(Compressor.StaticGainDb(-40, CompressorSettings.Default()), 0.0, 1e-9, "gain sous le genou");
        }

        public static void StaticCurveAboveKnee()
        {
            Check.Near(Compressor.StaticGainDb(-12, CompressorSettings.Default()), -8.0, 1e-9, "gain au-dessus du genou");
        }

        public static void StaticCurveContinuousAtKneeEdges()
        {
            CompressorSettings s = CompressorSettings.Default();
            double t = s.ThresholdDb, w = s.KneeDb, r = s.Ratio;
            // bord bas : x = T - W/2, formule 1 (y = x) contre formule 2
            double xLow = t - w / 2;
            double y2Low = xLow + (1 / r - 1) * Math.Pow(xLow - t + w / 2, 2) / (2 * w);
            Check.Near(y2Low, xLow, 1e-9, "continuité bord bas");
            Check.Near(Compressor.StaticGainDb(xLow, s), 0.0, 1e-9, "gain bord bas");
            // bord haut : x = T + W/2, formule 2 contre formule 3
            double xHigh = t + w / 2;
            double y2High = xHigh + (1 / r - 1) * Math.Pow(xHigh - t + w / 2, 2) / (2 * w);
            double y3High = t + (xHigh - t) / r;
            Check.Near(y2High, y3High, 1e-9, "continuité bord haut");
            Check.Near(Compressor.StaticGainDb(xHigh, s), y3High - xHigh, 1e-9, "gain bord haut");
            // juste de part et d'autre
            Check.Near(Compressor.StaticGainDb(xHigh - 1e-7, s), Compressor.StaticGainDb(xHigh + 1e-7, s), 1e-6, "pas de saut en haut");
            Check.Near(Compressor.StaticGainDb(xLow - 1e-7, s), Compressor.StaticGainDb(xLow + 1e-7, s), 1e-6, "pas de saut en bas");
        }

        public static void DisabledIsIdentity()
        {
            CompressorSettings s = CompressorSettings.Default();
            s.Enabled = false;
            Compressor c = new Compressor(48000, 2);
            c.Configure(s);
            Random rnd = new Random(7);
            float[] input = new float[9600];
            for (int i = 0; i < input.Length; i++) input[i] = (float)(rnd.NextDouble() * 2 - 1);
            float[] buf = (float[])input.Clone();
            c.Process(buf, buf.Length);
            for (int i = 0; i < buf.Length; i++)
                if (buf[i] != input[i]) { Check.True(false, "échantillon " + i + " modifié"); return; }
            Check.True(true, "identité");
        }

        public static void CompressorReachesStaticReduction()
        {
            Compressor c = new Compressor(48000, 2);
            c.Configure(CompressorSettings.Default());
            float[] buf = new float[48000 * 2];
            for (int i = 0; i < buf.Length; i++) buf[i] = 0.25f;
            c.Process(buf, buf.Length);
            double expected = Compressor.StaticGainDb(20.0 * Math.Log10(0.25), CompressorSettings.Default());
            Check.Near(c.CurrentReductionDb, expected, 0.05, "réduction établie");
            Check.True(c.CurrentReductionDb < -5.0, "réduction négative");
            double outDb = 20.0 * Math.Log10(buf[buf.Length - 1]);
            Check.Near(outDb, 20.0 * Math.Log10(0.25) + expected, 0.05, "niveau de sortie");
        }

        private static bool AllFiniteWithin(float[] buf, double limit)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                double v = buf[i];
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > limit) return false;
            }
            return true;
        }

        private static float[] Sine(int frames, double amp)
        {
            float[] b = new float[frames * 2];
            for (int f = 0; f < frames; f++)
            {
                float v = (float)(amp * Math.Sin(2 * Math.PI * 440.0 * f / 48000.0));
                b[f * 2] = v; b[f * 2 + 1] = v;
            }
            return b;
        }

        public static void LimiterSurvivesNonFiniteInput()
        {
            float[] bad = new float[] { float.NaN, 0.3f, float.PositiveInfinity, float.NegativeInfinity, 0.2f, float.NaN, float.NaN, float.PositiveInfinity };
            Limiter l = new Limiter(48000, 2);
            l.Process(bad, bad.Length);
            Check.True(AllFiniteWithin(bad, 0.891251 + 1e-6), "sortie finie et <= plafond");
            float[] next = Sine(9600, 2.0);
            l.Process(next, next.Length);
            Check.True(AllFiniteWithin(next, 0.891251 + 1e-6), "sortie suivante bornée");
            double peak = 0;
            for (int i = 4800 * 2; i < next.Length; i++) peak = Math.Max(peak, Math.Abs(next[i]));
            Check.True(peak > 0.5, "limiteur non bloqué à gain 0 (crête " + peak + ")");
            float[] quiet = Sine(4800, 0.5);
            float[] copy = (float[])quiet.Clone();
            Limiter l2 = new Limiter(48000, 2);
            l2.Process(bad, bad.Length);
            l2.Process(quiet, quiet.Length);
            double maxDiff = 0;
            for (int i = 0; i < quiet.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(quiet[i] - copy[i]));
            Check.Near(maxDiff, 0.0, 1e-6, "transparent après valeurs non finies");
        }

        public static void HardKneeIsFinite()
        {
            CompressorSettings s = CompressorSettings.Default();
            s.KneeDb = 0;
            double g = Compressor.StaticGainDb(s.ThresholdDb, s);
            Check.True(!double.IsNaN(g) && !double.IsInfinity(g), "fini à x = T");
            Check.Near(g, 0.0, 1e-9, "gain nul à x = T");
            Check.Near(Compressor.StaticGainDb(s.ThresholdDb + 12, s), -8.0, 1e-9, "genou dur au-dessus");
            s.ThresholdDb = 0;
            Compressor c = new Compressor(48000, 2);
            c.Configure(s);
            float[] buf = new float[4800];
            for (int i = 0; i < buf.Length; i++) buf[i] = 1.0f;
            c.Process(buf, buf.Length);
            Check.True(AllFiniteWithin(buf, 1.0), "sortie finie à crête 1.0");
            Check.True(!double.IsNaN(c.CurrentReductionDb), "réduction non NaN");
        }

        public static void CompressorSurvivesNonFiniteInput()
        {
            Compressor c = new Compressor(48000, 2);
            c.Configure(CompressorSettings.Default());
            float[] bad = new float[] { float.NaN, 0.5f, float.PositiveInfinity, float.NegativeInfinity, 0.2f, float.NaN };
            c.Process(bad, bad.Length);
            Check.True(AllFiniteWithin(bad, 1.0), "sortie finie");
            float[] next = new float[4800];
            for (int i = 0; i < next.Length; i++) next[i] = 0.25f;
            c.Process(next, next.Length);
            Check.True(AllFiniteWithin(next, 1.0), "sortie suivante finie");
            Check.True(!double.IsNaN(c.CurrentReductionDb), "réduction non NaN");
        }

        private static double MaxStep(float[] b, int channels)
        {
            double m = 0;
            for (int i = channels; i < b.Length; i++) m = Math.Max(m, Math.Abs(b[i] - b[i - channels]));
            return m;
        }

        public static void MakeupChangeIsRamped()
        {
            Compressor c = new Compressor(48000, 2);
            c.Configure(CompressorSettings.Default());
            float[] b = new float[48000 * 2];
            for (int i = 0; i < b.Length; i++) b[i] = 0.01f;
            c.Process(b, b.Length);
            CompressorSettings s = CompressorSettings.Default();
            s.MakeupDb = 24;
            c.Configure(s);
            float[] b2 = new float[48000 * 2];
            for (int i = 0; i < b2.Length; i++) b2[i] = 0.01f;
            c.Process(b2, b2.Length);
            double rampStep = 0.01 * (Math.Pow(10, 24.0 / 20) - 1) / 1440.0;
            Check.True(MaxStep(b2, 2) <= rampStep * 1.05 + 1e-6, "pas max " + MaxStep(b2, 2) + " <= " + rampStep);
            Check.Near(b2[b2.Length - 1], 0.01 * Math.Pow(10, 24.0 / 20), 1e-4, "cible atteinte");
        }

        public static void DisablingIsRamped()
        {
            Compressor c = new Compressor(48000, 2);
            c.Configure(CompressorSettings.Default());
            float[] b = new float[48000 * 2];
            for (int i = 0; i < b.Length; i++) b[i] = 0.25f;
            c.Process(b, b.Length);
            Check.True(c.CurrentReductionDb < -5.0, "réduction établie");
            CompressorSettings s = CompressorSettings.Default();
            s.Enabled = false;
            c.Configure(s);
            float[] b2 = new float[48000 * 2];
            for (int i = 0; i < b2.Length; i++) b2[i] = 0.25f;
            c.Process(b2, b2.Length);
            double boundary = Math.Max(Math.Abs(b2[0] - b[b.Length - 2]), Math.Abs(b2[1] - b[b.Length - 1]));
            Check.True(boundary <= 3e-4, "saut à la frontière " + boundary);
            Check.True(MaxStep(b2, 2) <= 3e-4, "pas max " + MaxStep(b2, 2));
            Check.Near(b2[b2.Length - 1], 0.25, 1e-6, "retour au signal d'entrée");
        }

        public static void LimiterNeverExceedsCeiling()
        {
            Limiter l = new Limiter(48000, 2);
            Random rnd = new Random(1);
            int frames = 480000;
            float[] buf = new float[frames * 2];
            for (int i = 0; i < buf.Length; i++) buf[i] = (float)((rnd.NextDouble() * 2 - 1) * 10.0);
            l.Process(buf, buf.Length);
            double max = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double v = Math.Abs(buf[i]);
                if (v > max) max = v;
            }
            Check.True(max <= 0.891251 + 1e-6, "crête " + max + " <= plafond");
        }

        public static void LimiterTransparentBelowCeiling()
        {
            Limiter l = new Limiter(48000, 2);
            int frames = 48000;
            float[] input = new float[frames * 2];
            for (int f = 0; f < frames; f++)
            {
                float v = (float)(0.5 * Math.Sin(2 * Math.PI * 440.0 * f / 48000.0));
                input[f * 2] = v; input[f * 2 + 1] = v;
            }
            float[] buf = (float[])input.Clone();
            l.Process(buf, buf.Length);
            double maxDiff = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double d = Math.Abs(buf[i] - input[i]);
                if (d > maxDiff) maxDiff = d;
            }
            Check.Near(maxDiff, 0.0, 1e-6, "écart maximal");
            Check.True(!l.IsWorkingHard, "IsWorkingHard faux");
        }

        public static void LimiterReportsWorkingHard()
        {
            Limiter l = new Limiter(48000, 2);
            int frames = 9600; // 0,2 s
            float[] buf = new float[frames * 2];
            for (int f = 0; f < frames; f++)
            {
                float v = (float)(2.0 * Math.Sin(2 * Math.PI * 440.0 * f / 48000.0));
                buf[f * 2] = v; buf[f * 2 + 1] = v;
            }
            l.Process(buf, buf.Length);
            Check.True(l.IsWorkingHard, "IsWorkingHard vrai");
            Check.True(l.CurrentReductionDb < -1.0, "réduction " + l.CurrentReductionDb);
        }
    }
}
