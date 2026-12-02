using System;
using AudioProtheses.Dsp;

namespace AudioProtheses.Audio
{
    public enum TestMode { None, DiscardOutput, SameDeviceMuted }

    /// <summary>Instantané des mesures du moteur (copie : l'appelant peut la garder).</summary>
    public sealed class EngineStats
    {
        public double InPeakDb;              // crête de la capture, avant la chaîne, depuis le dernier GetStats (dBFS, plancher -120)
        public double OutPeakDb;             // crête de ce qui est envoyé, depuis le dernier GetStats (dBFS, plancher -120)
        public double CompressorInputDb = -120;   // crête à l'entrée du compresseur (après pré-gain et égaliseur), depuis le dernier GetStats (dBFS, plancher -120)
        public double CompressorReductionDb;
        public double LimiterReductionDb;
        public bool LimiterWorkingHard;
        public int SampleRate;
        public int Channels;
        public string Format;
        public long CapturedFrames;
        public long SilenceFills;
        public long Drops;
        public double LatencyMs;
        public bool OutputIsHandsFree;
        public bool OutputMuted;             // la sortie ouverte est coupée dans Windows (valide seulement si OutputVolumeKnown)
        public double OutputVolume = -1;     // volume Windows de la sortie, 0 à 1 ; -1 si inconnu
        public bool OutputVolumeKnown;       // faux : lecture impossible (mode test sans rendu, activation refusée, flux fermé)
        public bool RenderOpen;              // le client de rendu vers les prothèses est ouvert (faux en pause et en veille)
    }

    /// <summary>
    /// Le moteur audio vu par l'interface. Toutes les méthodes sont appelables depuis le fil UI ;
    /// StateChanged est levé sur le fil audio (l'interface repasse sur son propre fil).
    /// </summary>
    public interface IEngine
    {
        void Start();
        void Stop();

        void SetOutputDevice(string id);
        void SetAutoRestore(bool on, string restoreCandidateId);
        void ApplySettings(ChainSettings s);

        bool Bypass { get; set; }

        /// <summary>
        /// Pause manuelle des prothèses : le client de rendu est libéré (le lien Bluetooth peut se fermer), la capture
        /// continue, le superviseur ne rouvre rien et ne touche pas à la sortie par défaut de Windows. Non mémorisée.
        /// </summary>
        bool OutputPaused { get; set; }

        /// <summary>Veille : libérer la sortie après holdSeconds de silence continu (borné par SilenceGate).</summary>
        void SetIdleCut(bool on, int holdSeconds);

        EngineState State { get; }
        string StatusMessage { get; }
        event EventHandler StateChanged;

        EngineStats GetStats();
        int ReadSpectrumSamples(float[] dest);

        string RestoreCandidateId { get; }
    }
}
