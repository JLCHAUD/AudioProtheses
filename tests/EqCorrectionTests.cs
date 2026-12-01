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
                    Check.Near(CascadeDb(fs, g, GraphicEq.Centers[i]), -6, 0.05, fs + " Hz, centre " + GraphicEq.Centers[i]);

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
                // Promesse de GraphicEq.Q : ondulation < 0,2 dB (mesurée : 0,08 à 48 kHz, 0,15 à 44,1 kHz).
                Check.True(max - min < 0.2, fs + " Hz : ondulation " + (max - min) + " dB (de " + min + " à " + max + ")");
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

        private static float[] Sine1k(int start, int frames, double amp)
        {
            float[] buf = new float[frames];
            for (int i = 0; i < frames; i++)
                buf[i] = (float)(amp * Math.Sin(2 * Math.PI * 1000 * (start + i) / 48000.0));
            return buf;
        }

        private static double PeakDb(float[] buf, int from, int to, double amp)
        {
            double peak = 0;
            for (int i = from; i < to; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
            return 20 * Math.Log10(peak / amp);
        }

        private static void ApplyEq(ProcessingChain chain, double[] eqGains)
        {
            ChainSettings s = ChainSettings.Default();
            s.Compressor.Enabled = false;
            Array.Copy(eqGains, s.EqGainsDb, GraphicEq.BandCount);
            chain.Apply(s);
        }

        private static ProcessingChain WarmChain(double[] eqGains, double amp)
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            ApplyEq(chain, eqGains);
            float[] warm = Sine1k(0, 9600, amp);
            chain.Process(warm, warm.Length);
            return chain;
        }

        public static void ChainRampsTheCorrectedGains()
        {
            ProcessingChain chain = WarmChain(new double[GraphicEq.BandCount], 0.1);
            double[] five = new double[GraphicEq.BandCount];
            for (int i = 15; i <= 19; i++) five[i] = -6;
            ApplyEq(chain, five);
            int frames = 48000;
            float[] buf = Sine1k(9600, frames, 0.1);
            chain.Process(buf, frames);
            // Rampe de 30 ms = 1440 trames : au début presque rien, à mi-chemin un état intermédiaire.
            double start = PeakDb(buf, 0, 96, 0.1);
            double middle = PeakDb(buf, 672, 768, 0.1);
            double end = PeakDb(buf, frames / 2, frames, 0.1);
            Check.True(start > -1.0, "début de rampe : " + start + " dB");
            Check.True(middle < -1.5 && middle > -4.5, "mi-rampe : " + middle + " dB (attendu entre 0 et -6)");
            Check.Near(end, -6, 0.3, "1 kHz en régime établi");
        }

        public static void RampFlippingInternalSignsHasNoJump()
        {
            // Bande seule de +15 à -15 : chaque gain interne change de signe (environ 55 dB en 30 ms).
            double amp = 0.02;
            double[] up = new double[GraphicEq.BandCount];
            up[17] = 15;
            ProcessingChain chain = WarmChain(up, amp);
            double[] down = new double[GraphicEq.BandCount];
            down[17] = -15;
            ApplyEq(chain, down);
            int frames = 9600;
            float[] buf = Sine1k(9600, frames, amp);
            chain.Process(buf, frames);

            double startPeak = amp * Math.Pow(10, 15 / 20.0);
            // Pas maximal d'un sinus 1 kHz d'amplitude A à 48 kHz : A × 2π × 1000 / 48000.
            double sineStep = startPeak * 2 * Math.PI * 1000 / 48000.0;
            double maxStep = 0, maxPeak = 0;
            for (int i = 1; i < frames; i++)
            {
                maxStep = Math.Max(maxStep, Math.Abs(buf[i] - buf[i - 1]));
                maxPeak = Math.Max(maxPeak, Math.Abs(buf[i]));
            }
            Check.True(maxStep <= 1.2 * sineStep, "saut " + maxStep + " > " + (1.2 * sineStep));
            Check.True(maxPeak <= startPeak * Math.Pow(10, 1 / 20.0), "crête pendant la rampe " + maxPeak + " > départ + 1 dB");
            Check.Near(PeakDb(buf, frames - 480, frames, amp), -15, 0.6, "régime établi");
        }

        public static void PrepareThenApplyEqualsApply()
        {
            ChainSettings s = ChainSettings.Default();
            s.EqGainsDb[17] = 9;
            s.EqGainsDb[5] = -6;
            ProcessingChain a = new ProcessingChain(48000, 1);
            a.Apply(s);
            ProcessingChain b = new ProcessingChain(48000, 1);
            b.Apply(b.Prepare(s));
            float[] x = Sine1k(0, 4800, 0.1);
            float[] y = (float[])x.Clone();
            a.Process(x, x.Length);
            b.Process(y, y.Length);
            for (int i = 0; i < x.Length; i++) Check.Near(y[i], x[i], 0, "échantillon " + i);
        }

        /// <summary>Pente d'audiogramme, graves coupés, et une encoche irréalisable à 8 kHz.</summary>
        private static double[] AudiogramWithNotch()
        {
            double[] s = new double[GraphicEq.BandCount];
            s[2] = -12; s[3] = -12;
            for (int i = 18; i < GraphicEq.BandCount; i++) s[i] = Math.Min(15, 3 * (i - 17));
            s[26] = -15;
            return s;
        }

        public static void UnrealizableNotchStaysLocal()
        {
            double[] s = AudiogramWithNotch();
            double[] g = InternalFor(48000, s);
            // Plus de 2 octaves (6 bandes) sous l'encoche : bandes 0 à 19.
            for (int i = 0; i <= 19; i++)
                Check.Near(CascadeDb(48000, g, GraphicEq.Centers[i]), s[i], 0.3, "centre " + GraphicEq.Centers[i]);
            for (int b = 0; b < g.Length; b++)
                Check.True(Math.Abs(g[b]) <= GraphicEq.MaxInternalGainDb + 1e-9, "borne, bande " + b + " = " + g[b]);
        }

        public static void SingleBandAt15IsExactAtAllRates()
        {
            foreach (double fs in new double[] { 44100, 48000, 96000 })
            {
                foreach (double v in new double[] { 15, -15 })
                {
                    string label = fs + " Hz, " + v + " dB : ";
                    double[] s = new double[GraphicEq.BandCount];
                    s[17] = v;
                    double[] g = InternalFor(fs, s);
                    for (int b = 0; b < g.Length; b++)
                        Check.True(Math.Abs(g[b]) <= GraphicEq.MaxInternalGainDb, label + "borne, bande " + b + " = " + g[b]);
                    Check.Near(CascadeDb(fs, g, 1000), v, 0.1, label + "1 kHz");
                    Check.Near(CascadeDb(fs, g, 800), 0, 0.1, label + "800 Hz");
                    Check.Near(CascadeDb(fs, g, 1250), 0, 0.1, label + "1250 Hz");
                }
            }
        }

        public static void ResponseNeverFarAboveHighestSlider()
        {
            List<double[]> cases = new List<double[]>();
            double[] alt = new double[GraphicEq.BandCount];
            for (int i = 0; i < alt.Length; i++) alt[i] = (i % 2 == 0) ? 15 : -15;
            cases.Add(alt);
            cases.Add(Fill(15));
            double[] lowEdge = Fill(-15);
            lowEdge[0] = 15; lowEdge[1] = 15;
            cases.Add(lowEdge);
            double[] topPair = new double[GraphicEq.BandCount];
            topPair[29] = 15; topPair[30] = 15;
            cases.Add(topPair);
            double[] midPair = new double[GraphicEq.BandCount];
            midPair[17] = 15; midPair[18] = 15;
            cases.Add(midPair);
            double[] single = new double[GraphicEq.BandCount];
            single[17] = 15;
            cases.Add(single);
            cases.Add(AudiogramWithNotch());

            foreach (double fs in new double[] { 44100, 48000, 96000 })
            {
                for (int c = 0; c < cases.Count; c++)
                {
                    double[] s = cases[c];
                    double top = double.MinValue;
                    for (int i = 0; i < s.Length; i++) if (GraphicEq.Centers[i] < fs / 2) top = Math.Max(top, s[i]);
                    double[] g = InternalFor(fs, s);
                    for (int i = 0; i < 600; i++)
                    {
                        double f = 20 * Math.Pow(1000, i / 599.0);
                        double r = CascadeDb(fs, g, f);
                        Check.True(r <= top + 1.0, fs + " Hz, cas " + c + " : " + r + " dB à " + f + " Hz (curseur max " + top + ")");
                    }
                }
            }
        }
    }
}
