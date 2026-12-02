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

        // Sons de Windows (réglage « non ») : coupure en cours, nombre de coupures, session « Sons système » trouvée,
        // avance mesurée de la coupure sur l'arrivée du son dans la capture (-1 : pas encore mesurée).
        public bool SystemSoundCut;
        public long SystemSoundCuts;
        public bool SystemSoundSessionFound;
        public bool SystemSoundSessionNotified;   // rappel OnStateChanged en place (sinon : relevé chaque seconde)
        public double SystemSoundLastLeadMs = -1;
        public double SystemSoundMinLeadMs = -1;
        public long SystemSoundLeadMeasures;
        public long SystemSoundLateCuts;     // son capté dans le même tour que la coupure : début passé pendant le fondu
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

        /// <summary>
        /// Faux : quand la session « Sons système » de la sortie captée (bips, notifications de Windows) devient active,
        /// l'envoi aux prothèses est coupé en 5 ms puis repris en 30 ms après le son (SystemSoundGate). Le rendu reste
        /// ouvert (ce n'est ni la pause ni la veille). Vrai (défaut) : rien ne change.
        /// </summary>
        bool SystemSoundsToAids { get; set; }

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
