using System;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class ChainTests
    {
        private const double Ceiling = 0.891251;

        private static ChainSettings NoCompressor()
        {
            ChainSettings s = ChainSettings.Default();
            s.Compressor.Enabled = false;
            return s;
        }

        private static float[] Constant(int frames, int channels, float value)
        {
            float[] buf = new float[frames * channels];
            for (int i = 0; i < buf.Length; i++) buf[i] = value;
            return buf;
        }

        /// <summary>Sinus 1 kHz entrelacé ; le canal muet (si >= 0) reste à 0. startFrame garde la phase entre blocs.</summary>
        private static float[] Sine(int startFrame, int frames, int channels, double rate, double amp, int silentChannel)
        {
            float[] buf = new float[frames * channels];
            for (int f = 0; f < frames; f++)
            {
                float v = (float)(amp * Math.Sin(2 * Math.PI * 1000 * (startFrame + f) / rate));
                for (int ch = 0; ch < channels; ch++)
                    buf[f * channels + ch] = ch == silentChannel ? 0f : v;
            }
            return buf;
        }

        private static double MaxStep(float[] buf, int from, int to)
        {
            double max = 0;
            for (int i = from + 1; i < to; i++)
            {
                double d = Math.Abs(buf[i] - buf[i - 1]);
                if (d > max) max = d;
            }
            return max;
        }

        public static void DefaultIsTransparentBelowLimiter()
        {
            ProcessingChain chain = new ProcessingChain(48000, 2);
            chain.Apply(NoCompressor());
            float[] input = Sine(0, 4800, 2, 48000, 0.1, -1);
            float[] buf = (float[])input.Clone();
            chain.Process(buf, buf.Length);
            for (int i = 0; i < buf.Length; i++)
                Check.Near(buf[i], input[i], 1e-5, "échantillon " + i);
        }

        public static void CompressorInputPeakIsMeasuredAfterPreGain()
        {
            ProcessingChain chain = new ProcessingChain(48000, 2);
            ChainSettings s = NoCompressor();
            s.PreGainDb = 6;
            chain.Apply(s);
            float[] buf = Sine(0, 4800, 2, 48000, 0.1, -1);
            chain.Process(buf, buf.Length);
            Check.Near(chain.CompressorInputPeak, 0.1 * Math.Pow(10, 6 / 20.0), 0.002, "crête à l'entrée du compresseur = entrée + pré-gain");
            float[] quiet = Sine(4800, 4800, 2, 48000, 0.01, -1);
            chain.Process(quiet, quiet.Length);
            Check.Near(chain.CompressorInputPeak, 0.01 * Math.Pow(10, 6 / 20.0), 0.0005, "remise à zéro à chaque Process");
            float[] silence = new float[960];
            chain.Process(silence, silence.Length);
            Check.Near(chain.CompressorInputPeak, 0, 0, "silence : 0");
        }

        public static void FirstApplyJumpsToTarget()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            ChainSettings s = NoCompressor();
            s.VolumeDb = 6;
            s.PreGainDb = -6;
            chain.Apply(s);
            float[] buf = Constant(10, 1, 0.1f);
            chain.Process(buf, buf.Length);
            // -6 dB puis +6 dB : gain total 1, déjà établi dès le premier échantillon.
            Check.Near(buf[0], 0.1, 1e-5, "premier échantillon");
            Check.Near(buf[9], 0.1, 1e-5, "dernier échantillon");
        }

        public static void VolumeRamped()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            float[] warm = Constant(480, 1, 0.1f);
            chain.Process(warm, warm.Length);

            ChainSettings s = NoCompressor();
            s.VolumeDb = 6;
            chain.Apply(s);
            float[] buf = Constant(4800, 1, 0.1f);
            chain.Process(buf, buf.Length);

            double limit = (0.1 * (Math.Pow(10, 6 / 20.0) - 1)) / 1440 + 1e-7;
            double step = MaxStep(buf, 0, buf.Length);
            Check.True(step <= limit, "écart max " + step + " > " + limit);
            Check.Near(buf[buf.Length - 1], 0.1 * Math.Pow(10, 6 / 20.0), 1e-4, "volume atteint");
            // La rampe a bien lieu (pas de saut instantané).
            Check.True(buf[0] < 0.1002, "début de rampe " + buf[0]);
        }

        public static void BypassCrossfadeHasNoJump()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            ChainSettings s = NoCompressor();
            s.EqGainsDb[17] = 15;
            chain.Apply(s);

            float[] a = Sine(0, 9612, 1, 48000, 0.1, -1);
            chain.Process(a, a.Length);
            double steady = MaxStep(a, 4800, a.Length);
            Check.True(steady > 0.05, "signal traité amplifié " + steady);

            chain.Bypass = true;
            float[] b = Sine(9612, 9600, 1, 48000, 0.1, -1);
            chain.Process(b, b.Length);
            // Inclut la jonction avec le bloc précédent.
            float[] joined = new float[a.Length + b.Length];
            Array.Copy(a, joined, a.Length);
            Array.Copy(b, 0, joined, a.Length, b.Length);
            double stepOn = MaxStep(joined, a.Length - 1, joined.Length);
            Check.True(stepOn < 2 * steady, "bypass activé : écart " + stepOn + " >= " + (2 * steady));
            // Une fois le fondu fini, le brut passe (amplitude 0,1).
            double tail = 0;
            for (int i = 4800; i < b.Length; i++) tail = Math.Max(tail, Math.Abs(b[i]));
            Check.Near(tail, 0.1, 2e-3, "signal brut");

            chain.Bypass = false;
            float[] c = Sine(19212, 9600, 1, 48000, 0.1, -1);
            chain.Process(c, c.Length);
            float[] joined2 = new float[b.Length + c.Length];
            Array.Copy(b, joined2, b.Length);
            Array.Copy(c, 0, joined2, b.Length, c.Length);
            double stepOff = MaxStep(joined2, b.Length - 1, joined2.Length);
            Check.True(stepOff < 2 * steady, "bypass désactivé : écart " + stepOff + " >= " + (2 * steady));
            double tail2 = 0;
            for (int i = 4800; i < c.Length; i++) tail2 = Math.Max(tail2, Math.Abs(c[i]));
            Check.True(tail2 > 0.5, "signal traité de retour " + tail2);
        }

        public static void FadeInFromSilenceStartsAtZero()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            float[] warm = Constant(480, 1, 0.5f);
            chain.Process(warm, warm.Length);

            chain.FadeInFromSilence();
            float[] buf = Constant(4800, 1, 0.5f);
            chain.Process(buf, buf.Length);
            Check.True(buf[0] <= 0.5 / 1440 + 1e-7, "premier échantillon " + buf[0]);
            Check.Near(buf[1440], 0.5, 1e-4, "après 1440 trames");
        }

        // Pause ou veille des prothèses : fondu vers 0 en 30 ms avant de fermer le rendu, puis reprise rampée.
        public static void FadeOutThenInIsRamped()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            float[] warm = Constant(4800, 1, 0.5f);
            chain.Process(warm, warm.Length);

            chain.FadeOut();
            float[] buf = Constant(4800, 1, 0.5f);
            chain.Process(buf, buf.Length);
            Check.True(buf[0] > 0.49, "début du fondu encore plein " + buf[0]);
            Check.True(MaxStep(buf, 0, buf.Length) < 0.5 / 1000, "fondu de sortie sans saut : " + MaxStep(buf, 0, buf.Length));
            Check.True(Math.Abs(buf[1440]) < 1e-6 && Math.Abs(buf[4799]) < 1e-6, "silence après 30 ms");

            float[] still = Constant(480, 1, 0.5f);
            chain.Process(still, still.Length);
            Check.True(Math.Abs(still[479]) < 1e-6, "reste à 0 tant qu'on ne demande rien");

            chain.FadeIn();
            float[] back = Constant(4800, 1, 0.5f);
            chain.Process(back, back.Length);
            Check.True(back[0] <= 0.5 / 1440 + 1e-7, "reprise depuis 0 : " + back[0]);
            Check.True(MaxStep(back, 0, back.Length) < 0.5 / 1000, "reprise sans saut");
            Check.Near(back[1440], 0.5, 1e-4, "plein niveau après 30 ms");

            // Fondu interrompu : la reprise part du gain courant, sans saut.
            chain.FadeOut();
            float[] half = Constant(720, 1, 0.5f);
            chain.Process(half, half.Length);
            chain.FadeIn();
            float[] again = Constant(4800, 1, 0.5f);
            chain.Process(again, again.Length);
            Check.True(Math.Abs(again[0] - half[719]) < 0.5 / 1000, "reprise depuis le gain courant : " + half[719] + " → " + again[0]);
        }

        // Flux rouvert pendant une pause : la chaîne reste à 0 (rien d'affiché comme envoyé) jusqu'au fondu d'ouverture.
        public static void MuteHoldsSilenceUntilFadeIn()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            chain.Mute();
            float[] buf = Constant(4800, 1, 0.5f);
            chain.Process(buf, buf.Length);
            for (int i = 0; i < buf.Length; i++) Check.True(buf[i] == 0f, "muet, échantillon " + i);
            chain.FadeInFromSilence();
            float[] back = Constant(4800, 1, 0.5f);
            chain.Process(back, back.Length);
            Check.True(back[0] <= 0.5 / 1440 + 1e-7, "reprise depuis 0 : " + back[0]);
            Check.Near(back[1440], 0.5, 1e-4, "plein niveau après 30 ms");
        }

        public static void SixChannelsAt44100()
        {
            int channels = 6;
            ProcessingChain chain = new ProcessingChain(44100, channels);
            ChainSettings s = NoCompressor();
            s.EqGainsDb[17] = 9;
            chain.Apply(s);
            int frames = 44100;
            float[] buf = Sine(0, frames, channels, 44100, 0.1, 5);
            chain.Process(buf, buf.Length);
            for (int ch = 0; ch < channels; ch++)
            {
                double peak = 0;
                for (int f = 4800; f < frames; f++)
                    peak = Math.Max(peak, Math.Abs(buf[f * channels + ch]));
                if (ch == 5)
                {
                    Check.Near(peak, 0, 1e-9, "canal muet");
                }
                else
                {
                    double db = 20 * Math.Log10(peak / 0.1);
                    Check.Near(db, 9, 0.6, "gain du canal " + ch);
                }
            }
        }

        // Son de Windows coupé : silence en 5 ms sans saut, reprise en 30 ms, à l'entrée de la chaîne (le compresseur
        // ne voit pas le bip). Indépendant du fondu de pause/veille.
        public static void SystemSoundCutIsShortAndClickFree()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            float[] warm = Constant(4800, 1, 0.5f);
            chain.Process(warm, warm.Length);
            Check.True(!chain.SystemSoundCut, "pas de coupure par défaut");

            chain.SystemSoundCut = true;
            float[] buf = Constant(4800, 1, 0.5f);
            chain.Process(buf, buf.Length);
            Check.True(buf[0] > 0.49, "début du fondu encore plein " + buf[0]);
            Check.True(MaxStep(buf, 0, buf.Length) <= 0.5 / 240 + 1e-6, "fondu de 5 ms sans saut : " + MaxStep(buf, 0, buf.Length));
            Check.True(Math.Abs(buf[238]) > 0 && Math.Abs(buf[239]) < 1e-6, "silence en 5 ms (240 trames) : " + buf[238] + " / " + buf[239]);
            Check.True(Math.Abs(buf[4799]) < 1e-6, "silence ensuite");
            Check.True(chain.CompressorInputPeak > 0.49, "le morceau contenait encore le début du fondu");

            float[] mid = Constant(480, 1, 0.5f);
            chain.Process(mid, mid.Length);
            Check.True(chain.CompressorInputPeak < 1e-6, "pendant la coupure, le compresseur ne voit rien (graphe cohérent)");

            chain.SystemSoundCut = false;
            float[] back = Constant(4800, 1, 0.5f);
            chain.Process(back, back.Length);
            Check.True(back[0] <= 0.5 / 1440 + 1e-7, "reprise depuis 0 : " + back[0]);
            Check.True(MaxStep(back, 0, back.Length) < 0.5 / 1000, "reprise sans saut");
            Check.Near(back[1440], 0.5, 1e-4, "plein niveau après 30 ms");
        }

        public static void SystemSoundCutAlsoCutsRawPathAndComposesWithFade()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Bypass = true;
            chain.Apply(NoCompressor());
            chain.SystemSoundCut = true;
            float[] buf = Constant(4800, 1, 0.5f);
            chain.Process(buf, buf.Length);
            Check.True(Math.Abs(buf[4799]) < 1e-6, "son brut coupé aussi");

            // Fondu de veille pendant la coupure, puis fin de coupure : rien ne remonte tant que le fondu de veille tient.
            chain.FadeOut();
            float[] b2 = Constant(4800, 1, 0.5f);
            chain.Process(b2, b2.Length);
            chain.SystemSoundCut = false;
            float[] b3 = Constant(4800, 1, 0.5f);
            chain.Process(b3, b3.Length);
            Check.True(Math.Abs(b3[4799]) < 1e-6, "fondu de veille toujours à 0 : silence");
            chain.FadeIn();
            float[] b4 = Constant(4800, 1, 0.5f);
            chain.Process(b4, b4.Length);
            Check.True(MaxStep(b4, 0, b4.Length) < 0.5 / 1000, "reprise sans saut");
            Check.True(b4[4799] > 0.49, "plein niveau");
        }

        public static void OutputNeverAboveCeiling()
        {
            ProcessingChain chain = new ProcessingChain(48000, 2);
            ChainSettings s = ChainSettings.Default();
            s.PreGainDb = 6;
            s.VolumeDb = 12;
            for (int i = 0; i < s.EqGainsDb.Length; i++) s.EqGainsDb[i] = 15;
            s.Compressor.Enabled = true;
            s.Compressor.MakeupDb = 24;
            chain.Apply(s);
            Random rnd = new Random(3);
            double max = 0;
            for (int block = 0; block < 20; block++)
            {
                float[] buf = new float[2048];
                for (int i = 0; i < buf.Length; i++) buf[i] = (float)(rnd.NextDouble() * 2 - 1);
                chain.Process(buf, buf.Length);
                for (int i = 0; i < buf.Length; i++) max = Math.Max(max, Math.Abs(buf[i]));
            }
            Check.True(max <= Ceiling + 1e-6, "crête " + max);
            Check.True(max > 0.5, "le signal passe bien (crête " + max + ")");
        }

        public static void BypassPathIsAlsoLimited()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Bypass = true;
            chain.Apply(NoCompressor());
            float[] buf = Constant(4800, 1, 1.0f);
            chain.Process(buf, buf.Length);
            double max = 0;
            for (int i = 0; i < buf.Length; i++) max = Math.Max(max, Math.Abs(buf[i]));
            Check.True(max <= Ceiling + 1e-6, "crête brute " + max);
        }

        public static void PartialFrameIsSilenced()
        {
            ProcessingChain chain = new ProcessingChain(48000, 2);
            chain.Apply(NoCompressor());
            float[] buf = new float[] { 0.1f, 0.1f, 0.1f, 0.1f, 0.9f };
            chain.Process(buf, buf.Length);
            Check.Near(buf[3], 0.1, 1e-5, "dernière trame complète");
            Check.True(buf[4] == 0f, "échantillon orphelin " + buf[4]);
        }

        public static void LargeBlockEqualsSmallBlocks()
        {
            int channels = 2;
            int frames = 100000;
            float[] input = Sine(0, frames, channels, 48000, 0.7, -1);
            ChainSettings s = ChainSettings.Default();
            s.EqGainsDb[17] = 6;

            ProcessingChain a = new ProcessingChain(48000, channels);
            a.Apply(s);
            float[] big = (float[])input.Clone();
            a.Process(big, big.Length);

            ProcessingChain b = new ProcessingChain(48000, channels);
            b.Apply(s);
            float[] small = (float[])input.Clone();
            float[] piece = new float[960 * channels];
            for (int pos = 0; pos < small.Length; pos += piece.Length)
            {
                int n = Math.Min(piece.Length, small.Length - pos);
                Array.Copy(small, pos, piece, 0, n);
                b.Process(piece, n);
                Array.Copy(piece, 0, small, pos, n);
            }
            for (int i = 0; i < big.Length; i++)
                Check.Near(big[i], small[i], 1e-6, "échantillon " + i);
        }

        public static void NonFiniteInputDoesNotKillChain()
        {
            for (int mode = 0; mode < 3; mode++)
            {
                bool comp = mode != 1;
                bool byp = mode == 2;
                string label = "mode " + mode + " : ";
                ProcessingChain chain = new ProcessingChain(48000, 1);
                ChainSettings s = ChainSettings.Default();
                s.Compressor.Enabled = comp;
                s.EqGainsDb[17] = 6;
                chain.Apply(s);
                chain.Bypass = byp;

                float[] a = Sine(0, 4800, 1, 48000, 0.1, -1);
                a[100] = float.NaN;
                chain.Process(a, a.Length);
                float[] b = Sine(4800, 4800, 1, 48000, 0.1, -1);
                b[200] = float.PositiveInfinity;
                b[300] = float.NegativeInfinity;
                chain.Process(b, b.Length);
                float[] c = Sine(9600, 9600, 1, 48000, 0.1, -1);
                chain.Process(c, c.Length);

                double max = 0;
                for (int i = 0; i < c.Length; i++)
                {
                    Check.True(!float.IsNaN(c[i]) && !float.IsInfinity(c[i]), label + "sortie finie " + i);
                    max = Math.Max(max, Math.Abs(c[i]));
                }
                Check.True(max > 0.05, label + "sortie non nulle après NaN/Inf (crête " + max + ")");
                for (int i = 0; i < b.Length; i++)
                    Check.True(!float.IsNaN(b[i]) && !float.IsInfinity(b[i]), label + "bloc Inf fini " + i);
            }
        }

        public static void EqChangeIsRamped()
        {
            ProcessingChain chain = new ProcessingChain(48000, 1);
            chain.Apply(NoCompressor());
            float[] warm = Sine(0, 4812, 1, 48000, 0.05, -1);
            chain.Process(warm, warm.Length);

            ChainSettings s = NoCompressor();
            s.EqGainsDb[17] = 15;
            chain.Apply(s);
            int frames = 9600;
            float[] buf = Sine(4812, frames, 1, 48000, 0.05, -1);
            chain.Process(buf, buf.Length);

            double finalPeak = 0;
            for (int i = frames - 480; i < frames; i++) finalPeak = Math.Max(finalPeak, Math.Abs(buf[i]));
            Check.Near(20 * Math.Log10(finalPeak / 0.05), 15, 0.6, "régime établi");

            int reached = -1;
            for (int w = 0; w + 48 <= frames; w += 48)
            {
                double p = 0;
                for (int i = w; i < w + 48; i++) p = Math.Max(p, Math.Abs(buf[i]));
                if (p >= 0.95 * finalPeak) { reached = w; break; }
            }
            Check.True(reached >= 1200, "régime atteint trop tôt, trame " + reached);

            double steady = MaxStep(buf, frames - 480, frames);
            double all = MaxStep(buf, 0, frames);
            Check.True(all <= 2 * steady, "saut " + all + " > 2 x " + steady);
        }

        public static void SettingsClampAndClone()
        {
            ChainSettings s = ChainSettings.Default();
            s.PreGainDb = 50;
            s.VolumeDb = -100;
            s.EqGainsDb[0] = 99;
            s.EqGainsDb[1] = double.NaN;
            s.Clamp();
            Check.Near(s.PreGainDb, 6, 1e-12, "pré-gain");
            Check.Near(s.VolumeDb, -30, 1e-12, "volume");
            Check.Near(s.EqGainsDb[0], 15, 1e-12, "bande 0");
            Check.Near(s.EqGainsDb[1], 0, 1e-12, "bande NaN");
            Check.Equal<int>(s.EqGainsDb.Length, 31, "31 bandes");

            ChainSettings c = s.Clone();
            c.EqGainsDb[5] = 3;
            c.Compressor.Ratio = 9;
            Check.Near(s.EqGainsDb[5], 0, 1e-12, "tableau indépendant");
            Check.True(s.Compressor.Ratio != 9, "compresseur indépendant");
        }
    }
}
