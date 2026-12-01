using System;
using AudioProtheses.Audio;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    /// <summary>Moteur factice pour les tests de l'interface : mémorise ce qu'on lui demande, ne touche à aucun matériel.</summary>
    public sealed class FakeEngine : IEngine
    {
        public ChainSettings LastSettings;
        public string OutputId;
        public int ApplyCount;

        // Volume Windows de la sortie simulée : par défaut 100 %, non coupée, connue.
        public bool OutputMuted;
        public double OutputVolume = 1;
        public bool OutputVolumeKnown = true;
        public bool OutputIsHandsFree;
        public int SampleRateValue = 48000;
        public EngineState StateValue = EngineState.Running;

        private bool bypass;
        private string restoreCandidateId;

        public void Start() { }

        public void Stop() { }

        public void SetOutputDevice(string id)
        {
            OutputId = id;
        }

        public void SetAutoRestore(bool on, string restoreCandidateId)
        {
            this.restoreCandidateId = restoreCandidateId;
        }

        public void ApplySettings(ChainSettings s)
        {
            LastSettings = s == null ? null : s.Clone();
            ApplyCount++;
        }

        public bool Bypass
        {
            get { return bypass; }
            set { bypass = value; }
        }

        public EngineState State
        {
            get { return StateValue; }
        }

        public string StatusMessage
        {
            get { return "Moteur factice"; }
        }

        // L'état ne change jamais : l'événement n'est jamais levé.
        public event EventHandler StateChanged
        {
            add { }
            remove { }
        }

        public EngineStats GetStats()
        {
            EngineStats s = new EngineStats();
            s.InPeakDb = -20;
            s.OutPeakDb = -18;
            s.CompressorReductionDb = -3;
            s.LimiterReductionDb = 0;
            s.LimiterWorkingHard = false;
            s.SampleRate = SampleRateValue;
            s.Channels = 2;
            s.Format = "48000 Hz, 2 canaux, float 32";
            s.CapturedFrames = 48000;
            s.SilenceFills = 0;
            s.Drops = 0;
            s.LatencyMs = 30;
            s.OutputIsHandsFree = OutputIsHandsFree;
            s.OutputVolumeKnown = OutputVolumeKnown;
            s.OutputMuted = OutputMuted;
            s.OutputVolume = OutputVolume;
            return s;
        }

        public int ReadSpectrumSamples(float[] dest)
        {
            return 0;
        }

        public string RestoreCandidateId
        {
            get { return restoreCandidateId; }
        }
    }
}
