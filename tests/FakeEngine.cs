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
        public double CompressorInputDb = -30;   // niveau publié à l'entrée du compresseur
        public double InPeakDb = -20;            // crête de la capture publiée
        public EngineState StateValue = EngineState.Running;

        // Pause et veille : la pause simule ce que fait le vrai moteur (état Paused, rendu fermé).
        public bool IdleCutOn;
        public int IdleCutSeconds = -1;
        public int SetIdleCutCount;

        // Sons de Windows : réglage reçu et coupure simulée (publiée seulement pendant l'envoi, comme le vrai moteur).
        public bool SystemSoundsToAidsValue = true;
        public int SetSystemSoundsCount;
        public bool SystemSoundCutValue;
        public long SystemSoundCutsValue;
        public bool SystemSoundSessionFoundValue;
        public double SystemSoundLastLeadMsValue = -1;
        public double SystemSoundMinLeadMsValue = -1;
        public long SystemSoundLeadMeasuresValue;

        private bool bypass;
        private bool paused;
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

        public bool OutputPaused
        {
            get { return paused; }
            set
            {
                paused = value;
                StateValue = value ? EngineState.Paused : EngineState.Running;
            }
        }

        public bool SystemSoundsToAids
        {
            get { return SystemSoundsToAidsValue; }
            set
            {
                SystemSoundsToAidsValue = value;
                SetSystemSoundsCount++;
            }
        }

        public void SetIdleCut(bool on, int holdSeconds)
        {
            IdleCutOn = on;
            IdleCutSeconds = holdSeconds;
            SetIdleCutCount++;
        }

        public EngineState State
        {
            get { return StateValue; }
        }

        public string StatusMessage
        {
            get
            {
                if (StateValue == EngineState.Paused) return AudioEngine.MsgPaused;
                if (StateValue == EngineState.Idle) return AudioEngine.MsgIdle;
                return "Moteur factice";
            }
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
            s.InPeakDb = InPeakDb;
            s.OutPeakDb = -18;
            s.CompressorReductionDb = -3;
            s.CompressorInputDb = CompressorInputDb;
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
            // Comme le vrai moteur : hors envoi, le rendu est fermé et le volume Windows inconnu.
            s.OutputVolumeKnown = OutputVolumeKnown && StateValue == EngineState.Running;
            s.OutputMuted = OutputMuted;
            s.OutputVolume = OutputVolume;
            s.RenderOpen = StateValue == EngineState.Running;
            s.SystemSoundCut = SystemSoundCutValue && !SystemSoundsToAidsValue;
            s.SystemSoundCuts = SystemSoundCutsValue;
            s.SystemSoundSessionFound = SystemSoundSessionFoundValue;
            s.SystemSoundSessionNotified = SystemSoundSessionFoundValue;
            s.SystemSoundLastLeadMs = SystemSoundLastLeadMsValue;
            s.SystemSoundMinLeadMs = SystemSoundMinLeadMsValue;
            s.SystemSoundLeadMeasures = SystemSoundLeadMeasuresValue;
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
