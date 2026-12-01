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

        EngineState State { get; }
        string StatusMessage { get; }
        event EventHandler StateChanged;

        EngineStats GetStats();
        int ReadSpectrumSamples(float[] dest);

        string RestoreCandidateId { get; }
    }
}
