using System;

namespace AudioProtheses.Dsp
{
    /// <summary>Réglages de la chaîne de traitement (égaliseur, pré-gain, compresseur, volume).</summary>
    public sealed class ChainSettings
    {
        public const double MinPreGainDb = -24, MaxPreGainDb = 6;
        public const double MinVolumeDb = -30, MaxVolumeDb = 12;

        public double[] EqGainsDb = new double[GraphicEq.BandCount];
        public double PreGainDb;
        public double VolumeDb;
        public CompressorSettings Compressor = CompressorSettings.Default();

        public static ChainSettings Default()
        {
            return new ChainSettings();
        }

        public ChainSettings Clone()
        {
            ChainSettings c = new ChainSettings();
            c.EqGainsDb = new double[GraphicEq.BandCount];
            if (EqGainsDb != null)
                Array.Copy(EqGainsDb, c.EqGainsDb, Math.Min(EqGainsDb.Length, GraphicEq.BandCount));
            c.PreGainDb = PreGainDb;
            c.VolumeDb = VolumeDb;
            c.Compressor = Compressor != null ? Compressor.Clone() : CompressorSettings.Default();
            return c;
        }

        /// <summary>Ramène chaque valeur dans sa plage (NaN → 0 ; tableau remis à 31 bandes).</summary>
        public void Clamp()
        {
            double[] fixedGains = new double[GraphicEq.BandCount];
            if (EqGainsDb != null)
                Array.Copy(EqGainsDb, fixedGains, Math.Min(EqGainsDb.Length, GraphicEq.BandCount));
            for (int i = 0; i < fixedGains.Length; i++)
                fixedGains[i] = Limit(fixedGains[i], GraphicEq.MinGainDb, GraphicEq.MaxGainDb);
            EqGainsDb = fixedGains;
            PreGainDb = Limit(PreGainDb, MinPreGainDb, MaxPreGainDb);
            VolumeDb = Limit(VolumeDb, MinVolumeDb, MaxVolumeDb);
            if (Compressor == null) Compressor = CompressorSettings.Default();
        }

        private static double Limit(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return 0;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
