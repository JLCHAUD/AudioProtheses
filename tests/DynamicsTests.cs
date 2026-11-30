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
