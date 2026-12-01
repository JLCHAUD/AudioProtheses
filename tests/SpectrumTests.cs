using System;
using AudioProtheses.Audio;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class SpectrumTests
    {
        public static void FftOfImpulseIsFlat()
        {
            double[] re = new double[8];
            double[] im = new double[8];
            re[0] = 1;
            Fft.Transform(re, im);
            for (int k = 0; k < 8; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                Check.Near(mag, 1.0, 1e-9, "|X[" + k + "]|");
            }
        }

        public static void FftRejectsBadLengths()
        {
            bool threw = false;
            try { Fft.Transform(new double[6], new double[6]); }
            catch (ArgumentException) { threw = true; }
            Check.True(threw, "longueur 6 refusée");

            threw = false;
            try { Fft.Transform(new double[8], new double[4]); }
            catch (ArgumentException) { threw = true; }
            Check.True(threw, "longueurs différentes refusées");
        }

        public static void SinePeaksInItsBand()
        {
            double fs = 48000;
            float[] x = new float[SpectrumAnalyzer.Size];
            for (int i = 0; i < x.Length; i++)
                x[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / fs);
            SpectrumAnalyzer a = new SpectrumAnalyzer(fs);
            double[] db = a.ThirdOctaveDb(x);
            Check.True(db.Length == 31, "31 bandes");
            Check.True(!double.IsNaN(db[17]), "bande 17 définie");
            Check.Near(db[17], 0, 1.5, "bande 1 kHz");
            Check.True(db[13] <= db[17] - 20, "bande 13 au moins 20 dB plus bas");
            Check.True(db[21] <= db[17] - 20, "bande 21 au moins 20 dB plus bas");
        }

        public static void SilenceIsFloor()
        {
            SpectrumAnalyzer a = new SpectrumAnalyzer(48000);
            double[] db = a.ThirdOctaveDb(new float[SpectrumAnalyzer.Size]);
            for (int b = 0; b < db.Length; b++)
                Check.Near(db[b], -120, 1e-9, "bande " + b);
        }

        public static void ShortInputIsPaddedAndNonFiniteIsZero()
        {
            SpectrumAnalyzer a = new SpectrumAnalyzer(48000);
            float[] x = new float[100];
            x[5] = float.NaN;
            x[6] = float.PositiveInfinity;
            double[] db = a.ThirdOctaveDb(x);
            for (int b = 0; b < db.Length; b++)
                Check.Near(db[b], -120, 1e-9, "bande " + b);
        }

        public static void RingKeepsLatest()
        {
            SampleRing r = new SampleRing(10);
            float[] data = new float[15];
            for (int i = 0; i < 15; i++) data[i] = i + 1;
            r.WriteInterleaved(data, 15, 1);
            float[] dest = new float[4];
            int n = r.ReadLatest(dest);
            Check.True(n == 4, "4 copiés");
            Check.True(dest[0] == 12 && dest[1] == 13 && dest[2] == 14 && dest[3] == 15, "12..15");

            SampleRing s = new SampleRing(10);
            s.WriteInterleaved(new float[] { 1, 3 }, 2, 2);
            float[] d2 = new float[4];
            int m = s.ReadLatest(d2);
            Check.True(m == 1, "une trame stéréo = un échantillon mono");
            Check.True(d2[0] == 2, "moyenne (1+3)/2");
        }

        public static void RingEmptyAndPartialFrame()
        {
            SampleRing r = new SampleRing(10);
            Check.True(r.ReadLatest(new float[4]) == 0, "vide : 0 copié");
            r.WriteInterleaved(new float[] { 1, 3, 9 }, 3, 2);
            float[] d = new float[4];
            Check.True(r.ReadLatest(d) == 1, "trame partielle ignorée");
        }
    }
}
