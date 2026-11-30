using System;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class EqTests
    {
        private static double[] Zeros()
        {
            return new double[GraphicEq.BandCount];
        }

        /// <summary>Amplitude crête en régime établi d'un canal (on ignore les 4800 premières trames).</summary>
        private static double SteadyPeak(float[] buf, int frames, int channels, int ch)
        {
            double peak = 0;
            for (int f = 4800; f < frames; f++)
            {
                double v = Math.Abs(buf[f * channels + ch]);
                if (v > peak) peak = v;
            }
            return peak;
        }

        public static void FlatIsIdentity()
        {
            GraphicEq eq = new GraphicEq(48000, 2);
            eq.SetGains(Zeros());
            Random rnd = new Random(42);
            float[] input = new float[4800];
            float[] buf = new float[4800];
            for (int i = 0; i < input.Length; i++)
            {
                input[i] = (float)(rnd.NextDouble() * 2 - 1);
                buf[i] = input[i];
            }
            eq.Process(buf, buf.Length);
            for (int i = 0; i < buf.Length; i++)
                Check.Near(buf[i], input[i], 1e-6, "échantillon " + i);
        }

        public static void SingleBandBoostAtCenter()
        {
            GraphicEq eq = new GraphicEq(48000, 1);
            double[] g = Zeros();
            g[17] = 9;
            eq.SetGains(g);
            double r = eq.ResponseDb(1000);
            Check.True(!double.IsNaN(r), "réponse définie");
            Check.Near(r, 9, 0.5, "ResponseDb(1000)");

            int frames = 48000;
            float[] buf = new float[frames];
            for (int i = 0; i < frames; i++)
                buf[i] = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
            eq.Process(buf, frames);
            double expected = 0.1 * Math.Pow(10, 9 / 20.0);
            double peak = SteadyPeak(buf, frames, 1, 0);
            Check.True(Math.Abs(peak - expected) / expected < 0.03,
                "amplitude mesurée " + peak + " attendue " + expected);
        }

        public static void ResponseIndependentOfSampleRate()
        {
            double[] g = Zeros();
            g[11] = 6;
            GraphicEq a = new GraphicEq(44100, 2);
            GraphicEq b = new GraphicEq(48000, 2);
            a.SetGains(g);
            b.SetGains(g);
            double ra = a.ResponseDb(250);
            double rb = b.ResponseDb(250);
            Check.True(!double.IsNaN(ra) && !double.IsNaN(rb), "réponses définies");
            Check.Near(ra, rb, 0.1, "44100 contre 48000");
        }

        public static void BandsAboveNyquistIgnored()
        {
            GraphicEq eq = new GraphicEq(32000, 2);
            double[] g = Zeros();
            g[30] = 15;
            eq.SetGains(g);
            double r = eq.ResponseDb(1000);
            Check.True(!double.IsNaN(r), "ResponseDb définie");
            Check.Near(r, 0, 0.2, "ResponseDb(1000)");

            float[] buf = new float[9600];
            Random rnd = new Random(7);
            for (int i = 0; i < buf.Length; i++) buf[i] = (float)(rnd.NextDouble() * 0.5 - 0.25);
            eq.Process(buf, buf.Length);
            for (int i = 0; i < buf.Length; i++)
                Check.True(!float.IsNaN(buf[i]) && !float.IsInfinity(buf[i]), "sortie finie " + i);
        }

        public static void GainsClamped()
        {
            GraphicEq eq = new GraphicEq(48000, 2);
            double[] g = new double[GraphicEq.BandCount];
            for (int i = 0; i < g.Length; i++) g[i] = 40;
            eq.SetGains(g);
            double[] got = eq.GetGains();
            for (int i = 0; i < got.Length; i++)
                Check.Near(got[i], 15, 1e-12, "bande " + i);
            g[0] = -40;
            eq.SetGains(g);
            Check.Near(eq.GetGains()[0], -15, 1e-12, "borne basse");
        }

        public static void OctaveGroups()
        {
            Check.Equal<string>("0,1,2,3", string.Join(",", Array.ConvertAll(GraphicEq.OctaveGroup(0), x => x.ToString())), "groupe 0");
            Check.Equal<string>("16,17,18", string.Join(",", Array.ConvertAll(GraphicEq.OctaveGroup(5), x => x.ToString())), "groupe 5");
            Check.Equal<string>("28,29,30", string.Join(",", Array.ConvertAll(GraphicEq.OctaveGroup(9), x => x.ToString())), "groupe 9");
        }

        public static void ApplyOctaveShiftsGroup()
        {
            double[] g = Zeros();
            g[16] = 2; g[17] = 4; g[18] = 6;
            double[] view = GraphicEq.OctaveView(g);
            Check.Near(view[5], 4, 1e-12, "moyenne du groupe 5");
            GraphicEq.ApplyOctave(g, 5, 7);
            Check.Near(g[16], 5, 1e-12, "bande 16");
            Check.Near(g[17], 7, 1e-12, "bande 17");
            Check.Near(g[18], 9, 1e-12, "bande 18");
            Check.Near(g[15], 0, 1e-12, "bande 15 inchangée");
            Check.Near(g[19], 0, 1e-12, "bande 19 inchangée");
        }

        public static void ReactivatedBandHasNoStaleState()
        {
            GraphicEq eq = new GraphicEq(48000, 2);
            double[] g = Zeros();
            g[17] = 9;
            eq.SetGains(g);
            float[] sine = new float[9600];
            for (int i = 0; i < 4800; i++)
            {
                float s = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
                sine[i * 2] = s;
                sine[i * 2 + 1] = s;
            }
            eq.Process(sine, sine.Length);

            g[17] = 0;
            eq.SetGains(g);
            float[] silence = new float[9600];
            eq.Process(silence, silence.Length);

            g[17] = 9;
            eq.SetGains(g);
            float[] after = new float[9600];
            eq.Process(after, after.Length);
            for (int i = 0; i < after.Length; i++)
                Check.True(after[i] == 0f, "silence après réactivation, échantillon " + i + " = " + after[i]);
        }

        public static void StateAtNonZeroOffsetWorks()
        {
            // Bande 17 sur le canal 1 d'un EQ à 2 canaux : l'état n'est pas au début du tableau.
            GraphicEq eq = new GraphicEq(48000, 2);
            double[] g = Zeros();
            g[17] = 9;
            eq.SetGains(g);
            int frames = 48000;
            float[] buf = new float[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                float s = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }
            eq.Process(buf, frames * 2);
            double expected = 0.1 * Math.Pow(10, 9 / 20.0);
            double p0 = SteadyPeak(buf, frames, 2, 0);
            double p1 = SteadyPeak(buf, frames, 2, 1);
            Check.True(Math.Abs(p1 - expected) / expected < 0.03, "canal 1 : " + p1 + " attendu " + expected);
            Check.True(Math.Abs(p0 - expected) / expected < 0.03, "canal 0 : " + p0 + " attendu " + expected);
        }
    }
}
