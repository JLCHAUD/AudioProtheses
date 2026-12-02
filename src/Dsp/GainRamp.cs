using System;

namespace AudioProtheses.Dsp
{
    /// <summary>Gain linéaire rampé : chaque changement de cible est atteint en rampMs.</summary>
    public sealed class GainRamp
    {
        private readonly int rampSamples;
        private double target = 1.0;
        private double step;
        private int remaining;

        public GainRamp(double sampleRate, double rampMs)
        {
            rampSamples = (int)Math.Round(rampMs * sampleRate / 1000.0);
            if (rampSamples < 1) rampSamples = 1;
            Current = 1.0;
        }

        public double Current { get; private set; }

        public bool IsRamping
        {
            get { return remaining > 0; }
        }

        public void SetTarget(double linear)
        {
            SetTarget(linear, rampSamples);
        }

        /// <summary>Cible atteinte en « samples » pas (au moins 1) au lieu de la durée par défaut.</summary>
        public void SetTarget(double linear, int samples)
        {
            if (samples < 1) samples = 1;
            target = linear;
            if (Current == target)
            {
                remaining = 0;
                step = 0.0;
                return;
            }
            step = (target - Current) / samples;
            remaining = samples;
        }

        public void Jump(double linear)
        {
            target = linear;
            Current = linear;
            step = 0.0;
            remaining = 0;
        }

        public double Next()
        {
            if (remaining > 0)
            {
                remaining--;
                // Dernier pas : on tombe exactement sur la cible (pas de dérive).
                Current = remaining == 0 ? target : Current + step;
            }
            return Current;
        }
    }
}
