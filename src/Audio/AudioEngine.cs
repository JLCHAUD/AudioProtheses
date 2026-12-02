using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using AudioProtheses.Dsp;
using AudioProtheses.Interop;

namespace AudioProtheses.Audio
{
    /// <summary>
    /// Moteur audio : capture loopback de la sortie par défaut → chaîne → sortie prothèses.
    /// Tous les objets COM du flux sont créés, utilisés et relâchés sur le fil audio (MTA) ; le fil UI
    /// ne lit que des champs protégés par « sync ». Tout ce qui est écrit dans le tampon de rendu sort
    /// de la chaîne (donc du limiteur) ou est du silence.
    /// </summary>
    public sealed class AudioEngine : IEngine, IDisposable
    {
        private const int ClsctxAll = 23;
        private const int StreamFlagsLoopback = 0x00020000;
        private const int StreamFlagsEventCallback = 0x00040000;
        private const int StreamFlagsAutoConvertPcm = unchecked((int)0x80000000);
        private const int StreamFlagsSrcDefaultQuality = 0x08000000;
        private const uint BufferFlagsSilent = 0x2;
        private const int DeviceInvalidated = unchecked((int)0x88890004); // AUDCLNT_E_DEVICE_INVALIDATED
        internal const int UnsupportedFormat = unchecked((int)0x88890008); // AUDCLNT_E_UNSUPPORTED_FORMAT
        private const long CaptureBufferHns = 1000000;  // 100 ms
        private const long RenderBufferHns = 1000000;   // 100 ms
        private const int TargetMs = 25, CapMs = 50, DropToMs = 12;
        private const int SpectrumRingFrames = 8192;
        private const float MutedGain = 1e-5f;          // -100 dB (mode SameDeviceMuted)
        private const int StopTimeoutMs = 2000;
        private const int RenderWaitMs = 200;
        private const int SuperviseEveryMs = 1000;
        private const int RetryAfterFaultMs = 2000;
        private const int DiscardPollMs = 10;
        private const int IdlePollMs = 50;

        private static readonly Guid IidAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        private static readonly Guid IidAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        private static readonly Guid IidAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
        private static readonly Guid IidEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static readonly Guid SubtypeIeeeFloat = new Guid("00000003-0000-0010-8000-00aa00389b71");

        private const string MsgStopped = "Arrêté";
        private const string MsgLoop = "Les prothèses sont la sortie par défaut : envoi suspendu pour éviter l'écho. Mets les haut-parleurs du PC en sortie par défaut.";
        private const string MsgRestoring = "Les prothèses étaient la sortie par défaut : remise des haut-parleurs du PC en cours";
        internal const string MsgPaused = "En pause : rien n'est envoyé aux prothèses";
        internal const string MsgIdle = "En veille (pas de son) : envoi coupé";

        private readonly TestMode mode;

        // Démarrage / arrêt (jamais pris par le fil audio).
        private readonly object lifecycle = new object();
        private volatile Thread thread;
        private volatile ManualResetEvent stopEvent;

        // Partagé avec le fil UI : protégé par sync (verrous courts, jamais d'appel externe dedans
        // sauf ProcessingChain.Apply(Prepared)/Bypass, rapides et qui ne reprennent pas ce verrou ;
        // le calcul coûteux, ProcessingChain.Prepare, se fait hors du verrou). Exception : le premier
        // Apply d'une chaîne neuve, dans Reopen, une fois par ouverture du flux.
        private readonly object sync = new object();
        private EngineState state = EngineState.Stopped;
        private string statusMessage = MsgStopped;
        private string outputId;
        private bool autoRestore;
        private string restoreCandidateId;
        private ChainSettings settings = ChainSettings.Default();
        private bool bypass;
        private bool checkRequested;
        private bool errorLatched;
        private ProcessingChain currentChain;
        private SampleRing currentRing;
        private double inPeakLin, outPeakLin, compInPeakLin;
        private double lifetimeInPeakLin, lifetimeOutPeakLin; // diagnostic et tests : jamais remis à zéro, sans plancher
        private long capturedFrames, silenceFills, dropsBase, streamDrops;
        private int sampleRate, channels;
        private string formatText = "";
        private double latencyMs;
        private bool outputIsHandsFree;
        private bool outputMuted;
        private double outputVolume = -1;
        private bool outputVolumeKnown;
        private bool manualPause;
        private bool idleCutOn = true;
        private int idleHoldMs = SilenceGate.DefaultHoldSeconds * 1000;
        private bool renderOpen;
        private bool systemSoundsToAids = true;
        private bool sysCutPublished, sysSessionFound, sysSessionNotified;
        private long sysCuts, sysLeadMeasures, sysLateCuts;
        private double sysLastLeadMs = -1, sysMinLeadMs = -1;

        // Fil audio seulement.
        private OpenStream stream;
        private readonly SilenceGate gate = new SilenceGate();
        private readonly SystemSoundGate sysGate = new SystemSoundGate();
        private bool cutSystemSounds;
        private Stopwatch clock = Stopwatch.StartNew();
        private long nowMs;
        private bool restoreFailed;
        private string lastDefaultId;
        private string lastDefaultName;
        private float localIn, localOut, localCompIn;
        private long localCaptured, localSilence;
        private double localLatencyMs;

        public AudioEngine(TestMode mode)
        {
            this.mode = mode;
        }

        public event EventHandler StateChanged;

        // ---------------------------------------------------------------- pilotage

        public void Start()
        {
            lock (lifecycle)
            {
                Thread t = thread;
                if (t != null)
                {
                    ManualResetEvent ev = stopEvent;
                    bool stopping = ev != null && ev.WaitOne(0);
                    if (t.IsAlive && !stopping) return;            // déjà en marche
                    if (t == Thread.CurrentThread) return;         // appelé par un abonné pendant l'arrêt
                    if (t.IsAlive && !t.Join(StopTimeoutMs)) return; // l'ancien fil ne s'arrête pas : on ne double pas
                    thread = null;
                    stopEvent = null;
                }

                lock (sync)
                {
                    errorLatched = false;
                    checkRequested = true;
                }
                ManualResetEvent stop = new ManualResetEvent(false);
                Thread nt = new Thread(Run);
                nt.IsBackground = true;
                nt.Priority = ThreadPriority.Highest;
                nt.SetApartmentState(ApartmentState.MTA);
                nt.Name = "AudioProtheses audio";
                stopEvent = stop;
                thread = nt;
                nt.Start(stop);
            }
        }

        public void Stop()
        {
            // Appel depuis un abonné de StateChanged (fil audio) : on signale seulement.
            if (Thread.CurrentThread == thread)
            {
                ManualResetEvent self = stopEvent;
                if (self != null) self.Set();
                return;
            }
            lock (lifecycle)
            {
                Thread t = thread;
                ManualResetEvent ev = stopEvent;
                if (t == null) return;
                if (ev != null) ev.Set();
                if (t.Join(StopTimeoutMs))
                {
                    thread = null;
                    stopEvent = null;
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        // ---------------------------------------------------------------- configuration

        public void SetOutputDevice(string id)
        {
            lock (sync)
            {
                outputId = id;
                errorLatched = false;
                checkRequested = true;
            }
        }

        public void SetAutoRestore(bool on, string restoreCandidateId)
        {
            lock (sync)
            {
                autoRestore = on;
                this.restoreCandidateId = restoreCandidateId;
            }
        }

        public void ApplySettings(ChainSettings s)
        {
            ChainSettings c = s == null ? ChainSettings.Default() : s.Clone();
            // La correction de l'égaliseur (~1 à 2 ms) se calcule hors du verrou que prend le fil audio ;
            // sous le verrou, seulement le dépôt du résultat. Si la chaîne a changé entre-temps
            // (réouverture du flux), on recommence avec la nouvelle.
            ProcessingChain chain;
            lock (sync) { chain = currentChain; }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ProcessingChain.Prepared p = chain != null ? chain.Prepare(c) : null;
                lock (sync)
                {
                    if (currentChain == chain)
                    {
                        settings = c;
                        if (chain != null) chain.Apply(p);
                        return;
                    }
                    chain = currentChain;
                }
            }
            // Réouvertures en rafale (rarissime) : dépôt complet sous le verrou.
            lock (sync)
            {
                settings = c;
                if (currentChain != null) currentChain.Apply(c);
            }
        }

        public bool Bypass
        {
            get { lock (sync) { return bypass; } }
            set
            {
                lock (sync)
                {
                    bypass = value;
                    if (currentChain != null) currentChain.Bypass = value;
                }
            }
        }

        public bool OutputPaused
        {
            get { lock (sync) { return manualPause; } }
            set
            {
                lock (sync)
                {
                    if (manualPause == value) return;
                    manualPause = value;
                    checkRequested = true;   // le superviseur réévalue (remise de la sortie par défaut, larsen…)
                }
            }
        }

        public bool SystemSoundsToAids
        {
            get { lock (sync) { return systemSoundsToAids; } }
            set
            {
                lock (sync)
                {
                    if (systemSoundsToAids == value) return;
                    systemSoundsToAids = value;
                    checkRequested = true;   // la supervision ouvre ou libère la session « Sons système » tout de suite
                }
            }
        }

        public void SetIdleCut(bool on, int holdSeconds)
        {
            lock (sync)
            {
                idleCutOn = on;
                idleHoldMs = SilenceGate.ClampHoldSeconds(holdSeconds) * 1000;
            }
        }

        // ---------------------------------------------------------------- état et mesures

        public EngineState State
        {
            get { lock (sync) { return state; } }
        }

        public string StatusMessage
        {
            get { lock (sync) { return statusMessage; } }
        }

        public string RestoreCandidateId
        {
            get { lock (sync) { return restoreCandidateId; } }
        }

        public EngineStats GetStats()
        {
            EngineStats st = new EngineStats();
            lock (sync)
            {
                st.InPeakDb = ToDb(inPeakLin);
                st.OutPeakDb = ToDb(outPeakLin);
                st.CompressorInputDb = ToDb(compInPeakLin);
                inPeakLin = 0;
                outPeakLin = 0;
                compInPeakLin = 0;
                ProcessingChain c = currentChain;
                if (c != null)
                {
                    st.CompressorReductionDb = c.CompressorReductionDb;
                    st.LimiterReductionDb = c.LimiterReductionDb;
                    st.LimiterWorkingHard = c.LimiterWorkingHard;
                }
                st.SampleRate = sampleRate;
                st.Channels = channels;
                st.Format = formatText;
                st.CapturedFrames = capturedFrames;
                st.SilenceFills = silenceFills;
                st.Drops = dropsBase + streamDrops;
                st.LatencyMs = latencyMs;
                st.OutputIsHandsFree = outputIsHandsFree;
                st.OutputVolumeKnown = outputVolumeKnown;
                st.OutputMuted = outputVolumeKnown && outputMuted;
                st.OutputVolume = outputVolumeKnown ? outputVolume : -1;
                st.RenderOpen = renderOpen;
                st.SystemSoundCut = sysCutPublished;
                st.SystemSoundCuts = sysCuts;
                st.SystemSoundSessionFound = sysSessionFound;
                st.SystemSoundSessionNotified = sysSessionNotified;
                st.SystemSoundLastLeadMs = sysLastLeadMs;
                st.SystemSoundMinLeadMs = sysMinLeadMs;
                st.SystemSoundLeadMeasures = sysLeadMeasures;
                st.SystemSoundLateCuts = sysLateCuts;
            }
            return st;
        }

        /// <summary>Crêtes linéaires maximales depuis la construction (entrée captée, sortie envoyée), sans plancher.</summary>
        internal void GetLifetimePeaks(out double inLinear, out double outLinear)
        {
            lock (sync)
            {
                inLinear = lifetimeInPeakLin;
                outLinear = lifetimeOutPeakLin;
            }
        }

        public int ReadSpectrumSamples(float[] dest)
        {
            if (dest == null) return 0;
            SampleRing r;
            lock (sync) { r = currentRing; }
            return r == null ? 0 : r.ReadLatest(dest);
        }

        // ---------------------------------------------------------------- format (fonctions pures)

        internal static bool IsFloat32(int formatTag, int bitsPerSample, Guid subFormat)
        {
            if (bitsPerSample != 32) return false;
            if (formatTag == 3) return true; // WAVE_FORMAT_IEEE_FLOAT
            return formatTag == 0xFFFE && subFormat == SubtypeIeeeFloat; // WAVE_FORMAT_EXTENSIBLE
        }

        internal static string DescribeFormat(int rate, int channelCount, bool isFloat, int bits)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} Hz, {1} {2}, {3} {4}",
                rate, channelCount, channelCount > 1 ? "canaux" : "canal", isFloat ? "float" : "entier", bits);
        }

        private static double ToDb(double lin)
        {
            if (lin <= 1e-6 || double.IsNaN(lin)) return -120.0;
            double db = 20.0 * Math.Log10(lin);
            return db < -120.0 ? -120.0 : db;
        }

        // ---------------------------------------------------------------- fil audio

        private sealed class OpenStream
        {
            public IMMDeviceEnumerator Enumerator;
            public IMMDevice CaptureDevice;
            public IMMDevice RenderDevice;
            public IAudioEndpointVolume EndpointVolume;   // null : volume Windows illisible (état « inconnu »)
            public IAudioClient CaptureClient;
            public IAudioClient RenderClient;
            public IAudioCaptureClient Capture;
            public IAudioRenderClient Render;
            public AutoResetEvent RenderEvent;
            public IntPtr Format;
            public string CaptureId;
            public string RenderTargetId;   // la sortie voulue, même quand le rendu est fermé (pause, veille)
            public string RenderId;         // la sortie réellement ouverte ; null quand le rendu est fermé
            public string RenderName;
            public bool HandsFree;
            public string FormatText;
            public int SampleRate;
            public int Channels;
            public int RenderBufferFrames;
            public ProcessingChain Chain;
            public LatencyBuffer Latency;
            public SampleRing Ring;
            public float[] Work;
            public float[] Out;
            public RenderLink Link;         // ouverture/fermeture du rendu selon la porte (null en DiscardOutput)
            public SystemSoundSession SystemSession;   // « Sons système » de la sortie captée ; null si réglage « oui » ou introuvable
        }

        internal sealed class FormatNotSupportedException : Exception
        {
            public FormatNotSupportedException(string message) : base(message) { }
        }

        internal sealed class ChainFaultException : Exception
        {
            public ChainFaultException(Exception inner) : base(inner.Message, inner) { }
        }

        // La capture et le rendu désignent le même périphérique : on capterait ce qu'on envoie.
        internal sealed class LoopRiskException : Exception
        {
            public LoopRiskException() : base(MsgLoop) { }
        }

        // AUDCLNT_E_UNSUPPORTED_FORMAT à l'Initialize du rendu.
        internal sealed class RenderFormatRefusedException : Exception
        {
            public RenderFormatRefusedException(string formatText) : base(formatText) { FormatText = formatText; }
            public string FormatText { get; private set; }
        }

        internal sealed class FaultDecision
        {
            public EngineState State;
            public string Message;
            public bool Retry;   // réessayer dans 2 s
            public bool Latch;   // ne plus rien rouvrir avant Start ou SetOutputDevice
        }

        /// <summary>Choisit l'état, le message et la suite à donner après une exception (fonction pure).</summary>
        internal static FaultDecision ClassifyFault(Exception ex, TestMode mode)
        {
            FaultDecision d = new FaultDecision();
            bool aids = mode == TestMode.None;
            if (ex is LoopRiskException)
            {
                d.State = EngineState.LoopPrevented;
                d.Message = MsgLoop;
            }
            else if (ex is FormatNotSupportedException)
            {
                d.State = EngineState.Error;
                d.Message = ex.Message;
                d.Latch = true;
            }
            else if (ex is RenderFormatRefusedException)
            {
                d.State = EngineState.WaitingForDevice;
                d.Message = (aids ? "Les prothèses refusent" : "La sortie audio refuse") + " le format audio ("
                    + ((RenderFormatRefusedException)ex).FormatText + ") : nouvel essai dans 2 s";
                d.Retry = true;
            }
            else if (ex is ChainFaultException)
            {
                d.State = EngineState.Error;
                d.Message = "Erreur dans le traitement du son, envoi coupé : " + Describe(ex.InnerException);
                d.Latch = true;
            }
            else if (ex is COMException || ex.HResult == DeviceInvalidated)
            {
                d.State = EngineState.WaitingForDevice;
                d.Message = (aids ? "Prothèses ou sortie audio indisponibles" : "Sortie audio indisponible") + " : nouvelle tentative dans 2 s";
                d.Retry = true;
            }
            else
            {
                d.State = EngineState.Error;
                d.Message = "Erreur du moteur audio : " + Describe(ex);
                d.Latch = true;
            }
            return d;
        }

        /// <summary>Vrai si ouvrir ce couple capture/rendu renverrait vers le périphérique capté.</summary>
        internal static bool IsLoopRisk(TestMode mode, string captureId, string renderId)
        {
            if (mode == TestMode.SameDeviceMuted || mode == TestMode.DiscardOutput) return false;
            return string.IsNullOrEmpty(captureId) || string.IsNullOrEmpty(renderId) || SameId(captureId, renderId);
        }

        /// <summary>
        /// Remplissage du rendu (fonction pure). Données : jusqu'à min(libre, 2·cible − remplissage).
        /// Si, après ces données, le remplissage reste sous cible/4, on comble par du silence jusqu'à la cible
        /// (recentrage de la réserve, même quand quelques données étaient disponibles).
        /// </summary>
        internal static void PlanRenderFill(int freeFrames, int paddingFrames, int availableFrames, int targetFrames,
            out int dataFrames, out int silenceFrames)
        {
            int room = Math.Min(freeFrames, 2 * targetFrames - paddingFrames);
            if (room < 0) room = 0;
            dataFrames = Math.Min(room, Math.Max(0, availableFrames));
            silenceFrames = 0;
            int after = paddingFrames + dataFrames;
            if (after < targetFrames / 4)
            {
                silenceFrames = Math.Min(room - dataFrames, targetFrames - after);
                if (silenceFrames < 0) silenceFrames = 0;
            }
        }

        // Test seulement : ouvre puis referme un flux sur ce couple d'ID, sur le fil appelant.
        // Renvoie vrai si l'ouverture a été refusée pour risque de larsen.
        internal bool ProbeOpenRefusedAsLoop(string captureId, string renderId)
        {
            OpenStream s;
            try
            {
                s = Open(captureId, renderId, true);
            }
            catch (LoopRiskException)
            {
                return true;
            }
            Close(s);
            return false;
        }

        private void Run(object arg)
        {
            ManualResetEvent stop = (ManualResetEvent)arg;
            IntPtr mmcss = IntPtr.Zero;
            bool period = false;
            stream = null;
            restoreFailed = false;
            lastDefaultId = null;
            lastDefaultName = null;
            ResetLocals();
            clock = Stopwatch.StartNew();
            nowMs = 0;
            gate.Reset(0);   // au lancement : actif (la pause n'est pas mémorisée)
            try
            {
                DeviceManager.KeepTimerResolution();
                try { period = Native.timeBeginPeriod(1) == 0; } catch (Exception) { period = false; }
                try
                {
                    int taskIndex = 0;
                    mmcss = Native.AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
                }
                catch (Exception)
                {
                    mmcss = IntPtr.Zero; // MMCSS indisponible : on continue sans
                }

                try
                {
                    Loop(stop);
                }
                catch (Exception ex)
                {
                    // Défaut imprévu hors des zones protégées de la boucle : tout est fermé, on attend Stop.
                    CloseStream();
                    lock (sync) { errorLatched = true; }
                    SetState(EngineState.Error, "Erreur du moteur audio : " + Describe(ex));
                    stop.WaitOne();
                }
            }
            catch (Exception)
            {
                // Une exception non attrapée sur un fil d'arrière-plan tuerait l'application.
            }
            finally
            {
                CloseStream();
                if (mmcss != IntPtr.Zero)
                {
                    try { Native.AvRevertMmThreadCharacteristics(mmcss); } catch (Exception) { }
                }
                if (period)
                {
                    try { Native.timeEndPeriod(1); } catch (Exception) { }
                }
                SetState(EngineState.Stopped, MsgStopped);
            }
        }

        private void Loop(ManualResetEvent stop)
        {
            long nextCheck = 0;
            long retryAt = 0;
            while (true)
            {
                bool timedOut = false;
                OpenStream s = stream;
                if (s != null && s.RenderEvent != null)
                {
                    timedOut = !s.RenderEvent.WaitOne(RenderWaitMs);
                    if (stop.WaitOne(0)) return;
                }
                else
                {
                    if (stop.WaitOne(s != null ? DiscardPollMs : IdlePollMs)) return;
                }

                long now = clock.ElapsedMilliseconds;
                nowMs = now;
                bool requested;
                lock (sync)
                {
                    requested = checkRequested;
                    checkRequested = false;
                    gate.ManualPause = manualPause;
                    gate.AutoEnabled = idleCutOn;
                    gate.HoldMs = idleHoldMs;
                    cutSystemSounds = !systemSoundsToAids;
                }
                sysGate.Enabled = cutSystemSounds;
                if (requested) retryAt = 0;

                if (requested || timedOut || now >= nextCheck)
                {
                    nextCheck = now + SuperviseEveryMs;
                    if (now >= retryAt)
                    {
                        try
                        {
                            Supervise();
                        }
                        catch (Exception ex)
                        {
                            if (HandleFault(ex)) retryAt = clock.ElapsedMilliseconds + RetryAfterFaultMs;
                        }
                    }
                    PublishOutputVolume();
                    MaintainSystemSession();
                }

                s = stream;
                if (s != null)
                {
                    try
                    {
                        Pump(s);
                    }
                    catch (Exception ex)
                    {
                        if (HandleFault(ex)) retryAt = clock.ElapsedMilliseconds + RetryAfterFaultMs;
                    }
                }
                PublishLocals();
            }
        }

        private static bool SameId(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private void Supervise()
        {
            string defaultId = DeviceManager.GetDefaultOutputId();
            if (!SameId(defaultId, lastDefaultId))
            {
                restoreFailed = false;
                lastDefaultId = defaultId;
                // Lu seulement quand la sortie par défaut change, pas à chaque seconde.
                lastDefaultName = mode == TestMode.None ? DeviceManager.GetOutputName(defaultId) : null;
            }

            string wantedOut;
            bool auto;
            string candidate;
            bool latched;
            lock (sync)
            {
                wantedOut = outputId;
                auto = autoRestore;
                candidate = restoreCandidateId;
                latched = errorLatched;
            }
            if (latched) return;

            string captured = stream != null ? stream.CaptureId : null;
            string restoreTarget = null;
            SupervisorAction action;
            string renderTarget;
            bool outputPresent = true;

            if (mode == TestMode.None)
            {
                DeviceSnapshot snap = new DeviceSnapshot();
                snap.DefaultOutputId = defaultId;
                snap.DefaultOutputName = lastDefaultName;
                snap.OutputId = wantedOut;
                snap.OutputPresent = DeviceManager.IsActive(wantedOut);
                outputPresent = snap.OutputPresent;

                string next = Supervisor.NextRestoreCandidate(candidate, snap);
                lock (sync)
                {
                    // Si l'interface a changé le candidat entre-temps, sa valeur l'emporte.
                    if (string.Equals(restoreCandidateId, candidate, StringComparison.Ordinal))
                        restoreCandidateId = next;
                    candidate = restoreCandidateId;
                }

                // La liste des sorties n'est lue que si la règle « défaut = prothèses » peut s'appliquer.
                if (auto && !restoreFailed && snap.OutputPresent && !string.IsNullOrEmpty(wantedOut)
                    && SameId(defaultId, wantedOut))
                    restoreTarget = Supervisor.ChooseRestoreTarget(candidate, wantedOut, DeviceManager.ListOutputs());

                action = Supervisor.Decide(snap, captured, auto, restoreTarget, restoreFailed);
                renderTarget = wantedOut;
            }
            else
            {
                // Modes de test : seules comptent l'absence et le changement de la sortie par défaut.
                if (string.IsNullOrEmpty(defaultId)) action = SupervisorAction.WaitForDevice;
                else if (!SameId(captured, defaultId)) action = SupervisorAction.StartOrRestart;
                else action = SupervisorAction.None;
                renderTarget = mode == TestMode.SameDeviceMuted ? defaultId : null;
            }

            action = Supervisor.WhilePaused(action, gate.ManualPause);

            switch (action)
            {
                case SupervisorAction.None:
                    if (stream != null && mode == TestMode.None && !SameId(stream.RenderTargetId, wantedOut))
                        Reopen(defaultId, renderTarget); // l'utilisateur a choisi une autre sortie
                    break;

                case SupervisorAction.HoldPaused:
                    // Prothèses absentes pendant la pause : pas d'attente ni de bulle. La capture continue
                    // de suivre la sortie par défaut (vu-mètre d'entrée), le rendu reste fermé.
                    if (string.IsNullOrEmpty(defaultId)) CloseStream();
                    else if (stream == null || !SameId(stream.CaptureId, defaultId)) Reopen(defaultId, renderTarget);
                    SetState(EngineState.Paused, MsgPaused);
                    break;

                case SupervisorAction.StartOrRestart:
                    // La capture s'ouvre sur l'ID que le superviseur vient de vérifier, jamais sur
                    // « la sortie par défaut du moment », qui a pu basculer sur les prothèses entre-temps.
                    Reopen(defaultId, renderTarget);
                    break;

                case SupervisorAction.RestoreDefault:
                    CloseStream(); // pause immédiate : on capterait les prothèses
                    string error;
                    if (DeviceManager.TrySetDefaultOutput(restoreTarget, out error))
                    {
                        SetState(EngineState.LoopPrevented, MsgRestoring);
                    }
                    else
                    {
                        restoreFailed = true;
                        SetState(EngineState.LoopPrevented, MsgLoop);
                    }
                    break;

                case SupervisorAction.PreventLoop:
                    CloseStream();
                    SetState(EngineState.LoopPrevented, MsgLoop);
                    break;

                case SupervisorAction.WaitForDevice:
                    CloseStream();
                    string msg;
                    if (mode == TestMode.None && string.IsNullOrEmpty(wantedOut))
                        msg = "Aucune sortie choisie pour les prothèses";
                    else if (mode == TestMode.None && !outputPresent)
                        msg = "Prothèses absentes : en attente";
                    else
                        msg = "Aucune sortie audio par défaut : en attente";
                    SetState(EngineState.WaitingForDevice, msg);
                    break;
            }
        }

        private void Reopen(string captureId, string renderId)
        {
            CloseStream();
            GateDecision d = gate.Decide(nowMs);
            bool attach = mode != TestMode.DiscardOutput && d == GateDecision.Send;
            OpenStream s = Open(captureId, renderId, attach);

            lock (sync)
            {
                s.Chain.Apply(settings);
                s.Chain.Bypass = bypass;
                currentChain = s.Chain;
                currentRing = s.Ring;
                sampleRate = s.SampleRate;
                channels = s.Channels;
                formatText = s.FormatText;
                streamDrops = 0;
            }
            stream = s;
            if (mode == TestMode.DiscardOutput)
            {
                s.Chain.FadeInFromSilence();
                PublishRenderOpen(false);
                SetState(EngineState.Running, RunningMessage(s));
                return;
            }
            // Rendu ouvert : fondu depuis le silence et publication (mains libres, volume) ; sinon chaîne muette.
            s.Link = new RenderLink(new StreamSide(this, s));
            s.Link.Started(attach, d);
        }

        /// <summary>Le côté moteur de la machine d'état du rendu, pour un flux (fil audio).</summary>
        private sealed class StreamSide : IRenderSide
        {
            private readonly AudioEngine e;
            private readonly OpenStream s;

            public StreamSide(AudioEngine e, OpenStream s)
            {
                this.e = e;
                this.s = s;
            }

            public void OpenRender() { e.LinkRender(s); }
            public void CloseRender() { e.DetachRender(s); }
            public void RenderOpened() { e.PublishRenderOpened(s); }
            public void FadeInFromSilence() { s.Chain.FadeInFromSilence(); }
            public void FadeOut() { s.Chain.FadeOut(); }
            public void FadeIn() { s.Chain.FadeIn(); }
            public void Mute() { s.Chain.Mute(); }
            public void SetRunning() { e.SetState(EngineState.Running, e.RunningMessage(s)); }
            public void SetGateState(GateDecision d) { e.SetGateState(d); }
        }

        // À chaque ouverture effective du rendu : « mains libres » et volume Windows lus sur la sortie réellement ouverte.
        private void PublishRenderOpened(OpenStream s)
        {
            lock (sync)
            {
                renderOpen = true;
                outputIsHandsFree = s.HandsFree;
            }
            PublishOutputVolume();
        }

        private string RunningMessage(OpenStream s)
        {
            if (mode == TestMode.DiscardOutput) return "Mode test : son capté, rien n'est envoyé";
            if (mode == TestMode.SameDeviceMuted) return "Mode test : envoi à -100 dB vers la sortie par défaut";
            return "Envoi vers " + s.RenderName;
        }

        private void SetGateState(GateDecision d)
        {
            if (d == GateDecision.Paused) SetState(EngineState.Paused, MsgPaused);
            else SetState(EngineState.Idle, MsgIdle);
        }

        private void PublishRenderOpen(bool open)
        {
            lock (sync) { renderOpen = open; }
        }

        /// <summary>Ouvre ou ferme la sortie des prothèses selon la porte (fil audio, à chaque tour de pompe, avec ou sans paquet capté).</summary>
        private void UpdateRenderLink(OpenStream s)
        {
            if (s.Link == null) return;   // DiscardOutput
            s.Link.Update(gate.Decide(nowMs), nowMs);
        }

        private void LinkRender(OpenStream s)
        {
            try
            {
                ResolveRender(s);
                ActivateRender(s);
            }
            catch (Exception)
            {
                DetachRender(s);
                throw;
            }
            // L'ouverture (Bluetooth) a pu bloquer : ce qui a été capté entre-temps est jeté, et l'on repart
            // d'un tampon vide (sans compter de saut de dérive) ; RenderLink demande ensuite le fondu depuis le silence.
            DrainCaptureBacklog(s);
            s.Latency.Clear();
        }

        private void DetachRender(OpenStream s)
        {
            ReleaseRender(s);
            lock (sync)
            {
                renderOpen = false;
                latencyMs = 0;
                outputVolumeKnown = false;
                outputMuted = false;
                outputVolume = -1;
            }
        }

        private void DrainCaptureBacklog(OpenStream s)
        {
            uint packet;
            s.Capture.GetNextPacketSize(out packet);
            while (packet > 0)
            {
                IntPtr data;
                uint frames;
                uint flags;
                ulong devicePosition;
                ulong qpcPosition;
                s.Capture.GetBuffer(out data, out frames, out flags, out devicePosition, out qpcPosition);
                s.Capture.ReleaseBuffer(frames);
                localCaptured += frames;
                s.Capture.GetNextPacketSize(out packet);
            }
        }

        private OpenStream Open(string captureId, string renderId, bool attachRender)
        {
            OpenStream s = new OpenStream();
            try
            {
                s.Enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                s.Enumerator.GetDevice(captureId, out s.CaptureDevice);
                s.CaptureDevice.GetId(out s.CaptureId);
                if (mode != TestMode.DiscardOutput)
                {
                    s.RenderTargetId = mode == TestMode.SameDeviceMuted ? s.CaptureId : renderId;
                    // Garde anti-larsen sur les ID réels, avant d'activer quoi que ce soit ; sans rendu, rien à garder
                    // (ResolveRender refait la vérification à l'ouverture différée).
                    if (attachRender) ResolveRender(s);
                }
                s.CaptureClient = ActivateClient(s.CaptureDevice);

                s.CaptureClient.GetMixFormat(out s.Format);
                int tag = (ushort)Marshal.ReadInt16(s.Format, 0);
                int ch = (ushort)Marshal.ReadInt16(s.Format, 2);
                int rate = Marshal.ReadInt32(s.Format, 4);
                int bits = (ushort)Marshal.ReadInt16(s.Format, 14);
                Guid sub = Guid.Empty;
                if (tag == 0xFFFE && (ushort)Marshal.ReadInt16(s.Format, 16) >= 22)
                {
                    byte[] g = new byte[16];
                    Marshal.Copy(IntPtr.Add(s.Format, 24), g, 0, 16);
                    sub = new Guid(g);
                }
                bool isFloat = tag == 3 || (tag == 0xFFFE && sub == SubtypeIeeeFloat);
                s.FormatText = DescribeFormat(rate, ch, isFloat, bits);
                if (!IsFloat32(tag, bits, sub) || ch <= 0 || rate <= 0)
                    throw new FormatNotSupportedException("Format audio non pris en charge : " + s.FormatText);
                s.SampleRate = rate;
                s.Channels = ch;

                s.CaptureClient.Initialize(0, StreamFlagsLoopback, CaptureBufferHns, 0, s.Format, IntPtr.Zero);
                uint captureFrames;
                s.CaptureClient.GetBufferSize(out captureFrames);
                s.Capture = GetService(s.CaptureClient, IidAudioCaptureClient) as IAudioCaptureClient;
                if (s.Capture == null) throw new InvalidCastException("IAudioCaptureClient indisponible");

                s.Latency = new LatencyBuffer(rate, ch, TargetMs, CapMs, DropToMs);
                s.Ring = new SampleRing(SpectrumRingFrames);
                s.Chain = new ProcessingChain(rate, ch);
                s.Work = new float[Math.Max((int)captureFrames, 480) * ch];

                s.Out = new float[Math.Max(rate / 10, 2 * s.Latency.TargetFrames) * ch];

                s.CaptureClient.Start();
                if (s.RenderDevice != null) ActivateRender(s);
                return s;
            }
            catch (Exception)
            {
                Close(s);
                throw;
            }
        }

        /// <summary>Trouve la sortie voulue et vérifie le risque de larsen sur les ID réels, avant toute activation.</summary>
        private void ResolveRender(OpenStream s)
        {
            s.Enumerator.GetDevice(s.RenderTargetId, out s.RenderDevice);
            s.RenderDevice.GetId(out s.RenderId);
            if (IsLoopRisk(mode, s.CaptureId, s.RenderId)) throw new LoopRiskException();
            s.EndpointVolume = TryActivateEndpointVolume(s.RenderDevice);
        }

        /// <summary>Ouvre le client de rendu au format de la capture, pré-remplit 25 ms de silence et le démarre.</summary>
        private void ActivateRender(OpenStream s)
        {
            s.RenderClient = ActivateClient(s.RenderDevice);
            try
            {
                s.RenderClient.Initialize(0,
                    StreamFlagsEventCallback | StreamFlagsAutoConvertPcm | StreamFlagsSrcDefaultQuality,
                    RenderBufferHns, 0, s.Format, IntPtr.Zero);
            }
            catch (COMException ex)
            {
                if (ex.ErrorCode == UnsupportedFormat) throw new RenderFormatRefusedException(s.FormatText);
                throw;
            }
            s.RenderEvent = new AutoResetEvent(false);
            s.RenderClient.SetEventHandle(s.RenderEvent.SafeWaitHandle.DangerousGetHandle());
            uint renderFrames;
            s.RenderClient.GetBufferSize(out renderFrames);
            s.RenderBufferFrames = (int)renderFrames;
            s.Render = GetService(s.RenderClient, IidAudioRenderClient) as IAudioRenderClient;
            if (s.Render == null) throw new InvalidCastException("IAudioRenderClient indisponible");
            DeviceManager.OptOutOfDucking(s.RenderClient);

            if (mode == TestMode.None)
            {
                s.RenderName = NameOfOutput(s.RenderId);
                s.HandsFree = DeviceManager.IsHandsFreeName(s.RenderName);
            }

            // Pré-remplissage : 25 ms de silence avant Start.
            int pre = Math.Min(s.Latency.TargetFrames, s.RenderBufferFrames);
            if (pre > 0)
            {
                IntPtr p;
                s.Render.GetBuffer((uint)pre, out p);
                s.Render.ReleaseBuffer((uint)pre, BufferFlagsSilent);
            }
            s.RenderClient.Start();
        }

        private static IAudioClient ActivateClient(IMMDevice device)
        {
            Guid iid = IidAudioClient;
            object o = null;
            device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out o);
            IAudioClient client = o as IAudioClient;
            if (client == null)
            {
                Release(o);
                throw new InvalidCastException("IAudioClient indisponible");
            }
            return client;
        }

        // Un échec n'est pas une erreur : le volume Windows reste « inconnu » et le son continue.
        private static IAudioEndpointVolume TryActivateEndpointVolume(IMMDevice device)
        {
            object o = null;
            try
            {
                Guid iid = IidEndpointVolume;
                device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out o);
                IAudioEndpointVolume v = o as IAudioEndpointVolume;
                if (v == null) Release(o);
                return v;
            }
            catch (Exception)
            {
                Release(o);
                return null;
            }
        }

        /// <summary>Vrai si la lecture du volume Windows est possible ; muted et volume (0 à 1) ne valent que dans ce cas.</summary>
        private static bool TryReadEndpointVolume(IAudioEndpointVolume v, out bool muted, out double volume)
        {
            muted = false;
            volume = -1;
            if (v == null) return false;
            try
            {
                bool m;
                float level;
                v.GetMute(out m);
                v.GetMasterVolumeLevelScalar(out level);
                if (float.IsNaN(level)) return false;
                muted = m;
                volume = level < 0f ? 0.0 : (level > 1f ? 1.0 : level);
                return true;
            }
            catch (Exception)
            {
                return false;   // périphérique parti ou refus : « inconnu », le flux n'est pas touché
            }
        }

        // Fil audio, au rythme de la supervision (1 s) : jamais dans la boucle de pompage.
        private void PublishOutputVolume()
        {
            OpenStream s = stream;
            bool muted;
            double volume;
            bool known = TryReadEndpointVolume(s != null ? s.EndpointVolume : null, out muted, out volume);
            lock (sync)
            {
                outputVolumeKnown = known;
                outputMuted = muted;
                outputVolume = volume;
            }
        }

        private static object GetService(IAudioClient client, Guid iidValue)
        {
            Guid iid = iidValue;
            object o;
            client.GetService(ref iid, out o);
            return o;
        }

        private static string NameOfOutput(string id)
        {
            List<OutputDevice> outs = DeviceManager.ListOutputs();
            foreach (OutputDevice d in outs)
            {
                if (SameId(d.Id, id) && !string.IsNullOrEmpty(d.Name)) return d.Name;
            }
            return id;
        }

        /// <summary>
        /// Fil audio, à chaque supervision (1 s, ou tout de suite après un changement de réglage ou une réouverture) :
        /// ouvre la session « Sons système » de la sortie captée quand le réglage est « non » (elle peut ne pas exister
        /// encore : nouvel essai à la seconde suivante), la libère sur « oui », la rouvre si Windows l'a déconnectée, et
        /// relit son état (rappel manqué). Ne lève jamais : sans session, rien n'est coupé.
        /// </summary>
        private void MaintainSystemSession()
        {
            OpenStream s = stream;
            bool found = false, notified = false;
            try
            {
                if (s != null)
                {
                    if (!cutSystemSounds || (s.SystemSession != null && s.SystemSession.Disconnected))
                        CloseSystemSession(s);
                    if (cutSystemSounds)
                    {
                        if (s.SystemSession == null)
                        {
                            s.SystemSession = SystemSoundSession.TryOpen(s.CaptureDevice);
                            if (s.SystemSession != null) sysGate.Rebase(s.SystemSession.Activations);
                        }
                        else
                        {
                            s.SystemSession.Resync();
                        }
                    }
                    found = s.SystemSession != null;
                    notified = found && s.SystemSession.Notified;
                }
            }
            catch (Exception)
            {
                found = false;
            }
            lock (sync)
            {
                sysSessionFound = found;
                sysSessionNotified = notified;
            }
        }

        private static void CloseSystemSession(OpenStream s)
        {
            SystemSoundSession ss = s.SystemSession;
            s.SystemSession = null;
            if (ss != null) ss.Dispose();
        }

        /// <summary>
        /// Avant de traiter les paquets captés : la coupure des sons de Windows est décidée et posée sur la chaîne. La
        /// session devient active 30 à 45 ms avant que son son arrive dans la capture : la coupure (fondu de 5 ms, à l'entrée
        /// de la chaîne) est en place quand il arrive.
        /// </summary>
        private void UpdateSystemCut(OpenStream s)
        {
            SystemSoundSession ss = s.SystemSession;
            bool active = false;
            bool loud = false;
            int acts = sysGate.SeenActivations;
            if (ss != null)
            {
                active = ss.Active;
                acts = ss.Activations;
                if (active && cutSystemSounds) loud = ss.ReadLoud();
            }
            s.Chain.SystemSoundCut = sysGate.Update(nowMs, active, acts, loud);
        }

        private void Pump(OpenStream s)
        {
            int ch = s.Channels;
            int workFrames = s.Work.Length / ch;

            // 0. Coupure des sons de Windows, avant les paquets de ce tour.
            UpdateSystemCut(s);

            // 1. Vider la capture : chaîne → spectre → tampon de latence.
            uint packet;
            s.Capture.GetNextPacketSize(out packet);
            while (packet > 0)
            {
                IntPtr data;
                uint frames;
                uint flags;
                ulong devicePosition;
                ulong qpcPosition;
                s.Capture.GetBuffer(out data, out frames, out flags, out devicePosition, out qpcPosition);
                bool silent = (flags & BufferFlagsSilent) != 0;
                int total = (int)frames;
                Exception fault = null;
                int done = 0;
                while (done < total)
                {
                    int n = Math.Min(total - done, workFrames);
                    int count = n * ch;
                    if (silent) Array.Clear(s.Work, 0, count);
                    else Marshal.Copy(IntPtr.Add(data, done * ch * 4), s.Work, 0, count);

                    float pk = Peak(s.Work, count);
                    if (pk > localIn) localIn = pk;
                    sysGate.ObserveCapture(nowMs, pk);   // mesure de l'avance de la coupure sur le son
                    // Avant la chaîne ; paquet marqué silencieux : crête 0. Un son de Windows coupé ne réveille pas la veille.
                    if (SystemSoundGate.ShouldObserveForIdle(sysGate.Cut, gate.Decide(nowMs))) gate.Observe(nowMs, pk);

                    try
                    {
                        s.Chain.Process(s.Work, count);
                    }
                    catch (Exception ex)
                    {
                        fault = ex; // ce morceau n'ira nulle part
                        break;
                    }
                    float cin = s.Chain.CompressorInputPeak;   // même fil, juste après Process
                    if (cin > localCompIn) localCompIn = cin;
                    s.Ring.WriteInterleaved(s.Work, count, ch);
                    s.Latency.Write(s.Work, count);
                    done += n;
                }
                s.Capture.ReleaseBuffer(frames);
                localCaptured += total;
                if (fault != null) throw new ChainFaultException(fault);
                s.Capture.GetNextPacketSize(out packet);
            }

            // 2. Ouvrir ou fermer la sortie des prothèses selon la porte (pause, veille, réveil).
            UpdateRenderLink(s);

            // 3. Remplir la sortie.
            if (s.Render != null)
            {
                uint padding;
                s.RenderClient.GetCurrentPadding(out padding);
                int pad = (int)padding;
                int dataFrames;
                int silenceFrames;
                PlanRenderFill(s.RenderBufferFrames - pad, pad, s.Latency.AvailableFrames, s.Latency.TargetFrames,
                    out dataFrames, out silenceFrames);
                int written = 0;
                if (dataFrames > 0)
                {
                    int want = Math.Min(dataFrames, s.Out.Length / ch);
                    int got = s.Latency.Read(s.Out, want);
                    if (got > 0)
                    {
                        int count = got * ch;
                        if (mode == TestMode.SameDeviceMuted)
                        {
                            for (int i = 0; i < count; i++) s.Out[i] *= MutedGain;
                        }
                        float pk = Peak(s.Out, count);
                        if (pk > localOut) localOut = pk;
                        IntPtr p;
                        s.Render.GetBuffer((uint)got, out p);
                        Marshal.Copy(s.Out, 0, p, count);
                        s.Render.ReleaseBuffer((uint)got, 0);
                        written = got;
                    }
                }
                if (silenceFrames > 0)
                {
                    // Réserve sous cible/4 après les données (silence de Windows ou sous-remplissage) :
                    // on recentre jusqu'à la cible par du silence.
                    IntPtr p;
                    s.Render.GetBuffer((uint)silenceFrames, out p);
                    s.Render.ReleaseBuffer((uint)silenceFrames, BufferFlagsSilent);
                    written += silenceFrames;
                    localSilence++;
                }
                localLatencyMs = (s.Latency.AvailableFrames + pad + written) * 1000.0 / s.SampleRate;
            }
            else
            {
                // DiscardOutput, pause ou veille : on lit et on jette pour garder le tampon borné (sans saut compté).
                int got;
                while ((got = s.Latency.Read(s.Out, s.Out.Length / ch)) > 0)
                {
                    float pk = Peak(s.Out, got * ch);
                    if (pk > localOut) localOut = pk;
                }
                localLatencyMs = 0;
            }
        }

        private static float Peak(float[] buf, int count)
        {
            float pk = 0f;
            for (int i = 0; i < count; i++)
            {
                float a = Math.Abs(buf[i]);
                if (a > pk) pk = a;
            }
            return pk;
        }

        private void ResetLocals()
        {
            localIn = 0f;
            localOut = 0f;
            localCompIn = 0f;
            localCaptured = 0;
            localSilence = 0;
            localLatencyMs = 0;
        }

        private void PublishLocals()
        {
            OpenStream s = stream;
            long drops = s != null ? s.Latency.Drops : 0;
            lock (sync)
            {
                if (localIn > inPeakLin) inPeakLin = localIn;
                if (localOut > outPeakLin) outPeakLin = localOut;
                if (localCompIn > compInPeakLin) compInPeakLin = localCompIn;
                if (localIn > lifetimeInPeakLin) lifetimeInPeakLin = localIn;
                if (localOut > lifetimeOutPeakLin) lifetimeOutPeakLin = localOut;
                capturedFrames += localCaptured;
                silenceFills += localSilence;
                latencyMs = s != null ? localLatencyMs : 0;
                if (s != null) streamDrops = drops;
                sysCutPublished = s != null && sysGate.Cut;
                sysCuts = sysGate.Cuts;
                sysLastLeadMs = sysGate.LastLeadMs;
                sysMinLeadMs = sysGate.MinLeadMs;
                sysLeadMeasures = sysGate.LeadMeasures;
                sysLateCuts = sysGate.LateCuts;
            }
            ResetLocals();
        }

        // Renvoie vrai si l'on doit réessayer dans 2 s (périphérique perdu), faux si le moteur reste en erreur.
        private bool HandleFault(Exception ex)
        {
            CloseStream();
            FaultDecision d = ClassifyFault(ex, mode);
            if (d.Latch)
            {
                lock (sync) { errorLatched = true; }
            }
            SetState(d.State, d.Message);
            return d.Retry;
        }

        private static string Describe(Exception ex)
        {
            if (ex == null) return "inconnue";
            return string.Format(CultureInfo.InvariantCulture, "{0} (0x{1:X8})", ex.Message, ex.HResult);
        }

        private void CloseStream()
        {
            OpenStream s = stream;
            stream = null;
            if (s == null) return;
            lock (sync)
            {
                if (currentChain == s.Chain) currentChain = null;
                if (currentRing == s.Ring) currentRing = null;
                if (s.Latency != null) dropsBase += s.Latency.Drops;
                streamDrops = 0;
                latencyMs = 0;
                renderOpen = false;
                outputVolumeKnown = false;
                outputMuted = false;
                outputVolume = -1;
                sysSessionFound = false;
                sysSessionNotified = false;
                sysCutPublished = false;
            }
            Close(s);
        }

        private static void Close(OpenStream s)
        {
            if (s.CaptureClient != null)
            {
                try { s.CaptureClient.Stop(); } catch (Exception) { }
            }
            ReleaseRender(s);
            CloseSystemSession(s);   // avant le périphérique capté dont elle dépend
            Release(s.Capture); s.Capture = null;
            Release(s.CaptureClient); s.CaptureClient = null;
            Release(s.CaptureDevice); s.CaptureDevice = null;
            Release(s.Enumerator); s.Enumerator = null;
            if (s.Format != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(s.Format);
                s.Format = IntPtr.Zero;
            }
        }

        /// <summary>Libère tout le côté rendu (le lien Bluetooth vers les prothèses peut alors se fermer) ; la capture reste.</summary>
        private static void ReleaseRender(OpenStream s)
        {
            if (s.RenderClient != null)
            {
                try { s.RenderClient.Stop(); } catch (Exception) { }
            }
            Release(s.EndpointVolume); s.EndpointVolume = null;
            Release(s.Render); s.Render = null;
            Release(s.RenderClient); s.RenderClient = null;
            Release(s.RenderDevice); s.RenderDevice = null;
            // L'événement est fermé après le client de rendu, qui le signalait.
            if (s.RenderEvent != null)
            {
                try { s.RenderEvent.Close(); } catch (Exception) { }
                s.RenderEvent = null;
            }
            s.RenderId = null;
            s.RenderBufferFrames = 0;
        }

        private static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); } catch (Exception) { }
            }
        }

        private void SetState(EngineState newState, string message)
        {
            bool changed;
            lock (sync)
            {
                changed = state != newState;
                state = newState;
                statusMessage = message;
            }
            if (!changed) return;
            EventHandler handler = StateChanged;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((EventHandler)d)(this, EventArgs.Empty);
                }
                catch (Exception)
                {
                    // Un abonné défaillant ne doit pas arrêter le fil audio.
                }
            }
        }
    }
}
