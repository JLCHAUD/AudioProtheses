using System;
using System.Collections.Generic;
using AudioProtheses.Dsp;
using AudioProtheses.Settings;

namespace AudioProtheses.Tests
{
    /// <summary>
    /// Égaliseur adouci : bandes larges (Q = 2) et correction de l'interaction entre bandes.
    /// La réponse est recalculée ici, indépendamment de GraphicEq.ResponseDb, à partir des gains
    /// internes et des biquads en cascade.
    /// </summary>
    public static class EqCorrectionTests
    {
        // Plage vérifiée : 31,5 Hz (bande 2) à 16 kHz (bande 29). Les bandes 20 Hz et 20 kHz sont
        // des bords : au-delà, rien ne les prolonge et la réponse retombe vers 0 dB.
        private const int FirstChecked = 2;
        private const int LastChecked = 29;
        private const int StepsPerInterval = 24;

        private static double[] Fill(double db)
        {
            double[] g = new double[GraphicEq.BandCount];
            for (int i = 0; i < g.Length; i++) g[i] = db;
            return g;
        }

        /// <summary>Réponse en dB des biquads en cascade, à partir des gains internes.</summary>
        private static double CascadeDb(double sampleRate, double[] internalDb, double freq)
        {
            double total = 0;
            for (int b = 0; b < GraphicEq.BandCount; b++)
            {
                if (internalDb[b] == 0.0 || GraphicEq.Centers[b] >= sampleRate / 2.0) continue;
                BiquadCoeffs c = BiquadCoeffs.PeakingWarped(sampleRate, GraphicEq.Centers[b], GraphicEq.Q, internalDb[b]);
                total += c.MagnitudeDb(freq, sampleRate);
            }
            return total;
        }

        private static double[] InternalFor(double sampleRate, double[] sliders)
        {
            GraphicEq eq = new GraphicEq(sampleRate, 1);
            eq.SetGains(sliders);
            return eq.GetInternalGains();
        }

        private static double Between(int band, int step)
        {
            double lo = GraphicEq.Centers[band], hi = GraphicEq.Centers[band + 1];
            return lo * Math.Pow(hi / lo, step / (double)StepsPerInterval);
        }

        /// <summary>Amplitude (dB) d'un sinus traité, en régime établi.</summary>
        private static double SineGainDb(GraphicEq eq, double sampleRate, double freq)
        {
            int frames = (int)sampleRate;
            float[] buf = new float[frames];
            for (int i = 0; i < frames; i++)
                buf[i] = (float)(0.1 * Math.Sin(2 * Math.PI * freq * i / sampleRate));
            eq.Process(buf, frames);
            double peak = 0;
            for (int i = frames / 2; i < frames; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
            return 20 * Math.Log10(peak / 0.1);
        }

        public static void QIsWide()
        {
            Check.True(GraphicEq.Q >= 1.4 && GraphicEq.Q <= 2.5, "Q dans [1,4 ; 2,5] : " + GraphicEq.Q);
        }

        public static void AllBandsMinus6IsFlatPlateau()
        {
            foreach (double fs in new double[] { 48000, 44100 })
            {
                double[] g = InternalFor(fs, Fill(-6));
                for (int i = FirstChecked; i <= LastChecked; i++)
                    Check.Near(CascadeDb(fs, g, GraphicEq.Centers[i]), -6, 0.5, fs + " Hz, centre " + GraphicEq.Centers[i]);

                double min = double.MaxValue, max = double.MinValue;
                for (int i = FirstChecked; i < LastChecked; i++)
                {
                    for (int k = 0; k <= StepsPerInterval; k++)
                    {
                        double r = CascadeDb(fs, g, Between(i, k));
                        min = Math.Min(min, r);
                        max = Math.Max(max, r);
                    }
                }
                Check.True(max - min < 1.0, fs + " Hz : ondulation " + (max - min) + " dB (de " + min + " à " + max + ")");
            }
        }

        public static void FiveNeighborBandsMinus6HaveNoHump()
        {
            double[] s = new double[GraphicEq.BandCount];
            for (int i = 15; i <= 19; i++) s[i] = -6;   // 630 Hz à 1,6 kHz
            double[] g = InternalFor(48000, s);
            for (int i = 15; i <= 19; i++)
                Check.Near(CascadeDb(48000, g, GraphicEq.Centers[i]), -6, 1.0, "centre " + GraphicEq.Centers[i]);
            for (int i = 15; i < 19; i++)
            {
                for (int k = 0; k <= StepsPerInterval; k++)
                {
                    double f = Between(i, k);
                    Check.Near(CascadeDb(48000, g, f), -6, 1.0, "entre les centres, " + f + " Hz");
                }
            }
            // Le son traité suit la réponse calculée.
            GraphicEq eq = new GraphicEq(48000, 1);
            eq.SetGains(s);
            Check.Near(SineGainDb(eq, 48000, 1000), -6, 0.3, "sinus 1 kHz traité");
        }

        public static void SingleBandPlus6AtCenter()
        {
            double[] s = new double[GraphicEq.BandCount];
            s[17] = 6;
            double[] g = InternalFor(48000, s);
            Check.Near(CascadeDb(48000, g, 1000), 6, 0.5, "1 kHz");
            Check.Near(CascadeDb(48000, g, 800), 0, 0.5, "800 Hz (voisine à 0)");
            Check.Near(CascadeDb(48000, g, 1250), 0, 0.5, "1250 Hz (voisine à 0)");
        }

        public static void FlatGivesExactlyZeroInternalGains()
        {
            double[] g = InternalFor(48000, new double[GraphicEq.BandCount]);
            for (int b = 0; b < g.Length; b++)
                Check.True(g[b] == 0.0, "bande " + b + " = " + g[b]);
        }

        public static void ResponseDbIsTheCascade()
        {
            double[] s = new double[GraphicEq.BandCount];
            for (int i = 15; i <= 19; i++) s[i] = -6;
            s[25] = 9;
            GraphicEq eq = new GraphicEq(48000, 1);
            eq.SetGains(s);
            double[] g = eq.GetInternalGains();
            foreach (double f in new double[] { 50, 700, 1000, 3000, 6300, 15000 })
                Check.Near(eq.ResponseDb(f), CascadeDb(48000, g, f), 1e-9, "ResponseDb(" + f + ")");
        }

        public static void ExtremeAlternatingIsBoundedAndStable()
        {
            foreach (double fs in new double[] { 48000, 44100, 32000 })
            {
                for (int phase = 0; phase < 2; phase++)
                {
                    string label = fs + " Hz, phase " + phase + " : ";
                    double[] s = new double[GraphicEq.BandCount];
                    for (int i = 0; i < s.Length; i++) s[i] = (i % 2 == phase) ? 15 : -15;
                    GraphicEq eq = new GraphicEq(fs, 2);
                    eq.SetGains(s);
                    double[] g = eq.GetInternalGains();
                    for (int b = 0; b < g.Length; b++)
                    {
                        Check.True(!double.IsNaN(g[b]) && !double.IsInfinity(g[b]), label + "gain interne fini, bande " + b);
                        Check.True(Math.Abs(g[b]) <= GraphicEq.MaxInternalGainDb + 1e-9, label + "gain interne borné, bande " + b + " = " + g[b]);
                        if (g[b] == 0.0 || GraphicEq.Centers[b] >= fs / 2) continue;
                        BiquadCoeffs c = BiquadCoeffs.PeakingWarped(fs, GraphicEq.Centers[b], GraphicEq.Q, g[b]);
                        // Pôles de z² + a1 z + a2 dans le cercle unité (triangle de stabilité).
                        Check.True(Math.Abs(c.A2) < 1 && Math.Abs(c.A1) < 1 + c.A2, label + "pôles stables, bande " + b);
                    }
                    for (int i = 0; i < 200; i++)
                    {
                        double f = 20 * Math.Pow(1000, i / 199.0);
                        double r = eq.ResponseDb(f);
                        Check.True(!double.IsNaN(r) && !double.IsInfinity(r), label + "réponse finie à " + f);
                    }

                    float[] buf = new float[19200];
                    Random rnd = new Random(11);
                    for (int i = 0; i < buf.Length; i++) buf[i] = (float)(rnd.NextDouble() * 0.5 - 0.25);
                    eq.Process(buf, buf.Length);
                    for (int i = 0; i < buf.Length; i++)
                        Check.True(!float.IsNaN(buf[i]) && !float.IsInfinity(buf[i]), label + "sortie finie " + i);
                }
            }
        }

        public static void SmoothSettingsNeedNoOscillation()
        {
            // Un réglage lisse ne doit pas produire de gains internes alternés + / − entre voisines.
            double[] s = new double[GraphicEq.BandCount];
            for (int i = 0; i < s.Length; i++) s[i] = 8 * Math.Sin(i / 5.0);
            double[] g = InternalFor(48000, s);
            for (int b = FirstChecked; b < LastChecked; b++)
            {
                bool zigzag = (g[b] - g[b - 1]) * (g[b + 1] - g[b]) < 0
                    && Math.Abs(g[b] - g[b - 1]) > 1 && Math.Abs(g[b + 1] - g[b]) > 1;
                Check.True(!zigzag, "dents de scie autour de la bande " + b + " : "
                    + g[b - 1] + " / " + g[b] + " / " + g[b + 1]);
                Check.Near(CascadeDb(48000, g, GraphicEq.Centers[b]), s[b], 0.5, "centre " + GraphicEq.Centers[b]);
            }
        }

        public static void BuiltInPresetsHitTheirSliders()
        {
            List<Preset> presets = PresetStore.BuiltIns();
            foreach (Preset p in presets)
            {
                double[] g = InternalFor(48000, p.Chain.EqGainsDb);
                for (int i = FirstChecked; i <= LastChecked; i++)
                    Check.Near(CascadeDb(48000, g, GraphicEq.Centers[i]), p.Chain.EqGainsDb[i], 0.5,
                        p.Name + ", centre " + GraphicEq.Centers[i]);
            }
        }

        public static void BandsAboveNyquistHaveZeroInternalGain()
        {
            double[] g = InternalFor(32000, Fill(6));
            Check.True(g[29] == 0.0 && g[30] == 0.0, "16 et 20 kHz à 32 kHz : " + g[29] + " / " + g[30]);
            Check.Near(CascadeDb(32000, g, 1000), 6, 0.5, "1 kHz");
        }

        public static void ChainRampsTheCorrectedGains()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            ChainSettings flat = ChainSettings.Default();
            flat.Compressor.Enabled = false;
            chain.Apply(flat);
            float[] warm = new float[4800];
            chain.Process(warm, warm.Length);

            ChainSettings s = ChainSettings.Default();
            s.Compressor.Enabled = false;
            for (int i = 15; i <= 19; i++) s.EqGainsDb[i] = -6;
            chain.Apply(s);
            int frames = 48000;
            float[] buf = new float[frames];
            for (int i = 0; i < frames; i++)
                buf[i] = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
            chain.Process(buf, frames);
            double peak = 0;
            for (int i = frames / 2; i < frames; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
            Check.Near(20 * Math.Log10(peak / 0.1), -6, 0.3, "1 kHz en régime établi");
        }
    }
}
