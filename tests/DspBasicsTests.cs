using System;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class DspBasicsTests
    {
        public static void PeakingGainAtCenter()
        {
            BiquadCoeffs up = BiquadCoeffs.Peaking(48000, 1000, 4.32, 12);
            double m = up.MagnitudeDb(1000, 48000);
            Check.True(!double.IsNaN(m), "réponse à +12 dB définie");
            Check.Near(m, 12, 0.01, "gain au centre (+12 dB)");

            BiquadCoeffs down = BiquadCoeffs.Peaking(48000, 1000, 4.32, -9);
            double d = down.MagnitudeDb(1000, 48000);
            Check.True(!double.IsNaN(d), "réponse à -9 dB définie");
            Check.Near(d, -9, 0.01, "gain au centre (-9 dB)");
        }

        public static void PeakingFarFromCenterIsFlat()
        {
            BiquadCoeffs c = BiquadCoeffs.Peaking(48000, 1000, 4.32, 12);
            double low = c.MagnitudeDb(100, 48000);
            double high = c.MagnitudeDb(10000, 48000);
            Check.True(!double.IsNaN(low) && !double.IsNaN(high), "réponses définies");
            Check.True(Math.Abs(low) < 0.5, "100 Hz sous 0,5 dB");
            Check.True(Math.Abs(high) < 0.5, "10 kHz sous 0,5 dB");
        }

        public static void IdentityPassesSignal()
        {
            BiquadCoeffs id = BiquadCoeffs.Identity();
            double[] state = new double[4];
            Random rnd = new Random(1234);
            for (int i = 0; i < 1000; i++)
            {
                double x = rnd.NextDouble() * 2 - 1;
                double y = id.Process(x, state, 0);
                Check.Near(y, x, 1e-12, "échantillon " + i);
            }
        }

        public static void RampReachesTargetIn30ms()
        {
            GainRamp r = new GainRamp(48000, 30);
            Check.Near(r.Current, 1, 1e-12, "départ à 1");
            r.SetTarget(0);
            Check.True(r.IsRamping, "rampe en cours après SetTarget");
            for (int i = 0; i < 720; i++) r.Next();
            Check.Near(r.Current, 0.5, 0.01, "mi-rampe");
            for (int i = 720; i < 1440; i++) r.Next();
            Check.Near(r.Current, 0, 1e-12, "cible atteinte");
            Check.True(!r.IsRamping, "rampe terminée");
        }

        public static void RampWithOwnDuration()
        {
            GainRamp r = new GainRamp(48000, 30);
            r.SetTarget(0, 240);   // 5 ms
            for (int i = 0; i < 239; i++) r.Next();
            Check.True(r.Current > 0, "pas encore à 0 après 239 pas");
            r.Next();
            Check.Near(r.Current, 0, 1e-12, "0 en 240 pas");
            r.SetTarget(1);        // durée par défaut : 30 ms
            for (int i = 0; i < 1439; i++) r.Next();
            Check.True(r.Current < 1, "pas encore à 1 après 1439 pas");
            r.Next();
            Check.Near(r.Current, 1, 1e-12, "1 en 1440 pas");
        }

        public static void RampHasNoJump()
        {
            GainRamp r = new GainRamp(48000, 30);
            r.SetTarget(0);
            double prev = r.Current;
            double max = 1.0 / 1440 + 1e-9;
            for (int i = 0; i < 2000; i++)
            {
                double v = r.Next();
                Check.True(Math.Abs(v - prev) <= max, "pas trop grand à " + i);
                prev = v;
            }
        }
    }
}
