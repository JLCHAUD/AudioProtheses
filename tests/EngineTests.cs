using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using AudioProtheses.Audio;
using AudioProtheses.Dsp;

namespace AudioProtheses.Tests
{
    public static class EngineTests
    {
        private const string DingPath = @"C:\Windows\Media\Windows Ding.wav";

        public static void StopWithoutStartIsSafe()
        {
            AudioEngine engine = new AudioEngine(TestMode.DiscardOutput);
            engine.Stop();
            engine.Stop();
            Check.Equal(engine.State, EngineState.Stopped, "état sans démarrage");
            Check.Equal(engine.ReadSpectrumSamples(new float[16]), 0, "spectre sans flux");
            EngineStats s = engine.GetStats();
            Check.True(s != null, "mesures disponibles sans démarrage");
            Check.Near(s.InPeakDb, -120, 1e-9, "crête d'entrée au plancher");
            Check.Near(s.CompressorInputDb, -120, 1e-9, "entrée du compresseur au plancher");
            Check.Near(new EngineStats().CompressorInputDb, -120, 0, "valeur par défaut : plancher");
            engine.Dispose();
        }

        public static void FakeEngineRecordsSettings()
        {
            FakeEngine fake = new FakeEngine();
            ChainSettings s = ChainSettings.Default();
            s.VolumeDb = -6;
            s.EqGainsDb[3] = 4.5;
            fake.ApplySettings(s);
            fake.SetOutputDevice("{prothèses}");
            s.VolumeDb = 0; // le moteur doit avoir gardé une copie
            Check.Equal(fake.ApplyCount, 1, "ApplyCount");
            Check.Equal(fake.OutputId, "{prothèses}", "OutputId");
            Check.True(fake.LastSettings != null, "LastSettings mémorisés");
            Check.Near(fake.LastSettings.VolumeDb, -6, 1e-12, "volume mémorisé");
            Check.Near(fake.LastSettings.EqGainsDb[3], 4.5, 1e-12, "bande 3 mémorisée");
            Check.Equal(fake.State, EngineState.Running, "état du moteur factice");
        }

        public static void FormatCheckAcceptsOnlyFloat32()
        {
            Guid floatSub = new Guid("00000003-0000-0010-8000-00aa00389b71");
            Guid pcmSub = new Guid("00000001-0000-0010-8000-00aa00389b71");
            Check.True(AudioEngine.IsFloat32(3, 32, Guid.Empty), "IEEE float 32");
            Check.True(AudioEngine.IsFloat32(0xFFFE, 32, floatSub), "extensible float 32");
            Check.True(!AudioEngine.IsFloat32(0xFFFE, 32, pcmSub), "extensible PCM 32 refusé");
            Check.True(!AudioEngine.IsFloat32(0xFFFE, 64, floatSub), "float 64 refusé");
            Check.True(!AudioEngine.IsFloat32(1, 16, Guid.Empty), "PCM 16 refusé");
            Check.True(!AudioEngine.IsFloat32(3, 64, Guid.Empty), "IEEE float 64 refusé");
            Check.Equal(AudioEngine.DescribeFormat(48000, 2, true, 32), "48000 Hz, 2 canaux, float 32", "description float");
            Check.Equal(AudioEngine.DescribeFormat(44100, 1, false, 16), "44100 Hz, 1 canal, entier 16", "description entier");
        }

        [Device]
        public static void CapturesSystemSound()
        {
            AudioEngine engine = new AudioEngine(TestMode.DiscardOutput);
            Thread player = null;
            try
            {
                engine.Start();
                WaitFor(delegate { return engine.State == EngineState.Running; }, 1500);

                player = new Thread(delegate()
                {
                    try
                    {
                        using (SoundPlayer p = new SoundPlayer(DingPath)) p.PlaySync();
                    }
                    catch (Exception) { }
                });
                player.IsBackground = true;
                player.Start();

                long frames = 0;
                double inPeak = -120;
                EngineState state = engine.State;
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3000)
                {
                    Thread.Sleep(50);
                    EngineStats s = engine.GetStats();
                    frames = s.CapturedFrames;
                    if (s.InPeakDb > inPeak) inPeak = s.InPeakDb;
                    state = engine.State;
                    if (frames > 0 && inPeak > -60 && state == EngineState.Running) break;
                }
                Check.True(frames > 0, "trames captées (" + frames + ")");
                Check.Equal(state, EngineState.Running, "état (" + engine.StatusMessage + ")");
                Check.True(inPeak > -60, "crête d'entrée > -60 dB (" + inPeak + ")");
            }
            finally
            {
                Stopwatch stopTime = Stopwatch.StartNew();
                engine.Stop();
                long ms = stopTime.ElapsedMilliseconds;
                if (player != null) player.Join(5000);
                Check.True(ms < 2000, "Stop en moins de 2 s (" + ms + " ms)");
            }
            Check.Equal(engine.State, EngineState.Stopped, "état après Stop");
        }

        [Device]
        public static void SameDeviceMutedRunsCleanly()
        {
            AudioEngine engine = new AudioEngine(TestMode.SameDeviceMuted);
            engine.SetIdleCut(false, 3);   // le rendu doit rester ouvert malgré le silence
            List<EngineState> seen = new List<EngineState>();
            engine.StateChanged += delegate(object sender, EventArgs e)
            {
                lock (seen) seen.Add(((AudioEngine)sender).State);
            };
            EngineStats stats = null;
            Thread player = null;
            try
            {
                engine.Start();
                WaitFor(delegate { return engine.State == EngineState.Running; }, 1500);

                // Un vrai son passe dans la chaîne : la crête envoyée doit rester 100 dB sous la crête captée.
                player = new Thread(delegate()
                {
                    try
                    {
                        using (SoundPlayer p = new SoundPlayer(DingPath)) p.PlaySync();
                    }
                    catch (Exception) { }
                });
                player.IsBackground = true;
                player.Start();

                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3000)
                {
                    Thread.Sleep(50);
                    stats = engine.GetStats();
                }
                Check.Equal(engine.State, EngineState.Running, "état (" + engine.StatusMessage + ")");
            }
            finally
            {
                engine.Stop();
                if (player != null) player.Join(5000);
            }
            lock (seen)
            {
                Check.True(!seen.Contains(EngineState.Error), "aucune erreur pendant 3 s");
                Check.True(seen.Contains(EngineState.Running), "passage en Running signalé");
            }
            Check.True(stats.SampleRate > 0, "SampleRate > 0");
            Check.True(stats.Channels > 0, "Channels > 0");
            // Crêtes sans plancher (EngineStats s'arrête à -120 dB, trop haut pour un Ding capté vers -40 dB).
            double inLin, outLin;
            engine.GetLifetimePeaks(out inLin, out outLin);
            double inPeak = inLin > 0 ? 20 * Math.Log10(inLin) : double.NegativeInfinity;
            double outPeak = outLin > 0 ? 20 * Math.Log10(outLin) : double.NegativeInfinity;
            string peaks = "entrée " + inPeak.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " dB, sortie " + outPeak.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " dB";
            Check.True(inPeak > -60, "crête captée > -60 dB (" + peaks + ")");
            Check.True(outLin > 0, "du son a bien été envoyé (" + peaks + ")");
            Check.True(outPeak < inPeak - 90, "envoi atténué d'au moins 90 dB (" + peaks + ")");
            Console.WriteLine("    crêtes : " + peaks);
            Console.WriteLine("    format " + stats.Format + ", trames " + stats.CapturedFrames
                + ", silences comblés " + stats.SilenceFills + ", sauts " + stats.Drops
                + ", latence " + stats.LatencyMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        }

        // Lecture seule : aucun réglage de Windows n'est modifié, aucun son n'est joué.
        [Device]
        public static void OutputVolumeBecomesKnown()
        {
            AudioEngine engine = new AudioEngine(TestMode.SameDeviceMuted);
            engine.SetIdleCut(false, 3);
            try
            {
                Check.True(!engine.GetStats().OutputVolumeKnown, "inconnu avant le démarrage");
                engine.Start();
                bool known = WaitFor(delegate { return engine.GetStats().OutputVolumeKnown; }, 3000);
                EngineStats s = engine.GetStats();
                Check.True(known && s.OutputVolumeKnown, "volume Windows connu en moins de 3 s (" + engine.StatusMessage + ")");
                Check.True(s.OutputVolume >= 0 && s.OutputVolume <= 1, "volume entre 0 et 1 (" + s.OutputVolume + ")");
            }
            finally
            {
                engine.Stop();
            }
            Check.True(!engine.GetStats().OutputVolumeKnown, "inconnu après l'arrêt");
        }

        [Device]
        public static void StartStopTwiceIsSafe()
        {
            AudioEngine engine = new AudioEngine(TestMode.DiscardOutput);
            try
            {
                engine.Start();
                engine.Start(); // idempotent
                Thread.Sleep(300);
                engine.Stop();
                Check.Equal(engine.State, EngineState.Stopped, "état après le premier Stop");
                engine.Start();
                Thread.Sleep(300);
                engine.Stop();
                engine.Stop();
                Check.Equal(engine.State, EngineState.Stopped, "état après le second Stop");
            }
            finally
            {
                engine.Dispose();
            }
        }

        // Mode normal sans risque de larsen : la sortie demandée est la sortie par défaut, donc le
        // superviseur refuse d'ouvrir quoi que ce soit (aucun son n'est envoyé).
        [Device]
        public static void NormalModeRefusesDefaultOutputAsTarget()
        {
            string defaultId = DeviceManager.GetDefaultOutputId();
            Check.True(!string.IsNullOrEmpty(defaultId), "sortie par défaut présente");
            AudioEngine engine = new AudioEngine(TestMode.None);
            try
            {
                engine.SetAutoRestore(false, null);
                engine.SetOutputDevice(defaultId);
                engine.Start();
                WaitFor(delegate { return engine.State == EngineState.LoopPrevented; }, 1500);
                Check.Equal(engine.State, EngineState.LoopPrevented, "sortie = défaut (" + engine.StatusMessage + ")");
                Check.Equal(engine.ReadSpectrumSamples(new float[16]), 0, "aucun flux ouvert");

                engine.SetOutputDevice("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}");
                WaitFor(delegate { return engine.State == EngineState.WaitingForDevice; }, 1500);
                Check.Equal(engine.State, EngineState.WaitingForDevice, "sortie absente (" + engine.StatusMessage + ")");
                Check.Equal(engine.StatusMessage, "Prothèses absentes : en attente", "message d'attente");
            }
            finally
            {
                engine.Stop();
            }
            Check.Equal(engine.State, EngineState.Stopped, "état après Stop");
        }

        // Garde anti-larsen dans Open : capture et rendu sur le même périphérique en mode normal → refus,
        // avant toute activation (aucun flux démarré, aucun son). Le mode SameDeviceMuted en est exempté.
        [Device]
        public static void OpenRefusesCaptureEqualToRender()
        {
            string defaultId = DeviceManager.GetDefaultOutputId();
            Check.True(!string.IsNullOrEmpty(defaultId), "sortie par défaut présente");
            AudioEngine normal = new AudioEngine(TestMode.None);
            Check.True(normal.ProbeOpenRefusedAsLoop(defaultId, defaultId), "mode normal : capture = rendu refusé");
            Check.True(normal.ProbeOpenRefusedAsLoop(defaultId, defaultId.ToUpperInvariant()), "comparaison sans casse");
            AudioEngine muted = new AudioEngine(TestMode.SameDeviceMuted);
            Check.True(!muted.ProbeOpenRefusedAsLoop(defaultId, defaultId), "SameDeviceMuted : même sortie permise");
        }

        // Veille et pause sur le matériel : rendu à -100 dB vers la sortie par défaut (mode test), aucun son audible
        // n'est envoyé par l'app ; seul le « Ding » de Windows, joué par le test comme source, s'entend.
        // Il faut un PC silencieux (aucune autre lecture) pendant le test.
        [Device]
        public static void IdleCutReleasesAndReopensRender()
        {
            AudioEngine engine = new AudioEngine(TestMode.SameDeviceMuted);
            engine.SetIdleCut(true, 1);
            try
            {
                engine.Start();
                Check.True(WaitFor(delegate { return engine.State == EngineState.Running && engine.GetStats().RenderOpen; }, 1500),
                    "actif au lancement (" + engine.StatusMessage + ")");

                Check.True(WaitFor(delegate { return engine.State == EngineState.Idle; }, 4000),
                    "veille après 1 s de silence (" + engine.StatusMessage + ")");
                Check.Equal(engine.StatusMessage, AudioEngine.MsgIdle, "message de veille");
                EngineStats a = engine.GetStats();
                Check.True(!a.RenderOpen, "rendu libéré en veille");
                Check.True(!a.OutputVolumeKnown, "volume Windows inconnu en veille (rendu fermé)");
                Thread.Sleep(600);
                EngineStats b = engine.GetStats();
                Check.Equal(b.Drops, a.Drops, "aucun saut de dérive compté pendant la veille");
                Check.Equal(b.SilenceFills, a.SilenceFills, "aucun silence comblé compté pendant la veille");
                Check.True(b.CapturedFrames >= a.CapturedFrames, "la capture continue");

                Stopwatch wake = Stopwatch.StartNew();
                PlayDing();
                Check.True(WaitFor(delegate { return engine.State == EngineState.Running && engine.GetStats().RenderOpen; }, 2000),
                    "réveil par le son (" + engine.StatusMessage + ")");
                Console.WriteLine("    réveil en " + wake.ElapsedMilliseconds + " ms (Ding compris)");
                Thread.Sleep(300);
                EngineStats c = engine.GetStats();
                Check.Equal(c.Drops, b.Drops, "aucun saut de dérive compté à la reprise");

                engine.OutputPaused = true;
                Check.True(WaitFor(delegate { return engine.State == EngineState.Paused && !engine.GetStats().RenderOpen; }, 1500),
                    "pause manuelle (" + engine.StatusMessage + ")");
                Check.Equal(engine.StatusMessage, AudioEngine.MsgPaused, "message de pause");
                PlayDing();
                Thread.Sleep(500);
                Check.Equal(engine.State, EngineState.Paused, "un son ne réveille pas une pause manuelle");
                Check.True(!engine.GetStats().RenderOpen, "rendu toujours libéré en pause");

                engine.OutputPaused = false;
                Check.True(WaitFor(delegate { return engine.State == EngineState.Running || engine.State == EngineState.Idle; }, 1500),
                    "fin de pause (" + engine.StatusMessage + ")");
            }
            finally
            {
                engine.Stop();
            }
            Check.Equal(engine.State, EngineState.Stopped, "état après Stop");
        }

        // Sons de Windows sur le matériel : SystemSounds passe par la session « Sons système » (contrairement au Ding de
        // SoundPlayer, qui passe par la session du processus de test). Rendu à -100 dB, seul le bip s'entend.
        [Device]
        public static void SystemSoundSessionIsFoundAndNotified()
        {
            AudioProtheses.Interop.IMMDeviceEnumerator en = null;
            AudioProtheses.Interop.IMMDevice dev = null;
            SystemSoundSession ss = null;
            try
            {
                en = (AudioProtheses.Interop.IMMDeviceEnumerator)new AudioProtheses.Interop.MMDeviceEnumeratorCom();
                en.GetDefaultAudioEndpoint(0, 0, out dev);
                ss = SystemSoundSession.TryOpen(dev);
                Check.True(ss != null, "session « Sons système » trouvée sur la sortie par défaut");
                Check.True(ss.Notified, "rappel OnStateChanged enregistré");
                Check.True(WaitFor(delegate { return !ss.Active; }, 5000), "session inactive avant le bip (PC silencieux)");
                int before = ss.Activations;
                PlaySystemSound();
                Check.True(WaitFor(delegate { return ss.Activations > before && ss.Active; }, 2000), "activation vue par le rappel");
                Check.True(WaitFor(delegate { return ss.ReadLoud(); }, 1000), "compteur de crête de la session non nul pendant le bip");
                Check.True(WaitFor(delegate { return !ss.Active; }, 5000), "session de nouveau inactive après le bip");
            }
            finally
            {
                if (ss != null) ss.Dispose();
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        [Device]
        public static void SystemSoundIsCutBeforeItIsCaptured()
        {
            AudioEngine engine = new AudioEngine(TestMode.SameDeviceMuted);
            engine.SetIdleCut(false, 3);   // rendu ouvert : on mesure la coupure pendant l'envoi
            engine.SystemSoundsToAids = false;
            try
            {
                engine.Start();
                Check.True(WaitFor(delegate { return engine.State == EngineState.Running && engine.GetStats().SystemSoundSessionFound; }, 3000),
                    "session « Sons système » trouvée par le moteur (" + engine.StatusMessage + ")");
                Thread.Sleep(300);
                EngineStats a = engine.GetStats();
                Check.True(!a.SystemSoundCut, "pas de coupure au repos");
                PlaySystemSound();
                Check.True(WaitFor(delegate { return engine.GetStats().SystemSoundCut; }, 2000), "coupure pendant le bip");
                Check.True(WaitFor(delegate { return engine.GetStats().SystemSoundLeadMeasures > a.SystemSoundLeadMeasures; }, 2000),
                    "avance mesurée (PC silencieux avant le bip)");
                Check.True(WaitFor(delegate { return !engine.GetStats().SystemSoundCut; }, 5000), "reprise après le bip");
                EngineStats b = engine.GetStats();
                Console.WriteLine("    avance de la coupure sur le son capté : " + b.SystemSoundLastLeadMs + " ms (minimum "
                    + b.SystemSoundMinLeadMs + " ms), coupures " + b.SystemSoundCuts + ", en retard " + b.SystemSoundLateCuts);
                Check.Equal(b.SystemSoundCuts, a.SystemSoundCuts + 1, "une seule coupure pour un bip");
                Check.True(b.SystemSoundLastLeadMs > 0, "la coupure précède le son capté");
                Check.Equal(b.SystemSoundLateCuts, a.SystemSoundLateCuts, "aucune coupure en retard");
                Check.Equal(engine.State, EngineState.Running, "le rendu reste ouvert (ni pause ni veille)");
                Check.True(b.RenderOpen, "rendu ouvert");

                // Veille : un bip seul ne réveille pas l'envoi.
                engine.SetIdleCut(true, 1);
                Check.True(WaitFor(delegate { return engine.State == EngineState.Idle; }, 4000), "veille après 1 s de silence");
                PlaySystemSound();
                Check.True(WaitFor(delegate { return engine.GetStats().SystemSoundCut; }, 2000), "coupure pendant le bip en veille");
                Thread.Sleep(1500);
                Check.Equal(engine.State, EngineState.Idle, "un son de Windows coupé ne réveille pas la veille");

                engine.SystemSoundsToAids = true;
                Check.True(WaitFor(delegate { return !engine.GetStats().SystemSoundSessionFound; }, 2000), "réglage « oui » : session libérée");
            }
            finally
            {
                engine.Stop();
            }
        }

        private static void PlaySystemSound()
        {
            SystemSounds.Asterisk.Play();
        }

        private static void PlayDing()
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (SoundPlayer p = new SoundPlayer(DingPath)) p.PlaySync();
                }
                catch (Exception) { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static void LoopRiskRule()
        {
            Check.True(AudioEngine.IsLoopRisk(TestMode.None, "{a}", "{A}"), "même ID, casse différente");
            Check.True(AudioEngine.IsLoopRisk(TestMode.None, "{a}", null), "rendu inconnu");
            Check.True(AudioEngine.IsLoopRisk(TestMode.None, null, "{b}"), "capture inconnue");
            Check.True(!AudioEngine.IsLoopRisk(TestMode.None, "{a}", "{b}"), "périphériques distincts");
            Check.True(!AudioEngine.IsLoopRisk(TestMode.SameDeviceMuted, "{a}", "{a}"), "mode muet exempté");
            Check.True(!AudioEngine.IsLoopRisk(TestMode.DiscardOutput, "{a}", null), "pas de rendu");
        }

        public static void FaultClassification()
        {
            AudioEngine.FaultDecision d;

            d = AudioEngine.ClassifyFault(new AudioEngine.RenderFormatRefusedException("48000 Hz, 2 canaux, float 32"), TestMode.None);
            Check.Equal(d.State, EngineState.WaitingForDevice, "format refusé : état");
            Check.True(d.Retry && !d.Latch, "format refusé : réessai dans 2 s");
            Check.Equal(d.Message, "Les prothèses refusent le format audio (48000 Hz, 2 canaux, float 32) : nouvel essai dans 2 s", "format refusé : message");

            d = AudioEngine.ClassifyFault(new COMException("x", unchecked((int)0x88890004)), TestMode.None);
            Check.Equal(d.State, EngineState.WaitingForDevice, "périphérique invalidé : état");
            Check.True(d.Retry && !d.Latch, "périphérique invalidé : réessai");

            d = AudioEngine.ClassifyFault(new AudioEngine.LoopRiskException(), TestMode.None);
            Check.Equal(d.State, EngineState.LoopPrevented, "larsen : état");
            Check.True(!d.Retry && !d.Latch, "larsen : ni réessai rapide ni verrou");
            Check.True(d.Message.IndexOf("éviter l'écho", StringComparison.Ordinal) >= 0, "larsen : message anti-écho");

            d = AudioEngine.ClassifyFault(new AudioEngine.FormatNotSupportedException("Format audio non pris en charge : x"), TestMode.None);
            Check.Equal(d.State, EngineState.Error, "format de capture : état");
            Check.True(d.Latch && !d.Retry, "format de capture : verrouillé");

            d = AudioEngine.ClassifyFault(new AudioEngine.ChainFaultException(new InvalidOperationException("boum")), TestMode.None);
            Check.Equal(d.State, EngineState.Error, "chaîne : état");
            Check.True(d.Latch, "chaîne : verrouillé");

            d = AudioEngine.ClassifyFault(new InvalidOperationException("autre"), TestMode.None);
            Check.Equal(d.State, EngineState.Error, "autre : état");
            Check.True(d.Latch, "autre : verrouillé");
        }

        public static void RenderFillPlan()
        {
            int data, silence;
            const int target = 1200; // 25 ms à 48 kHz ; cible/4 = 300

            // Nominal : réserve correcte, on écrit ce qui est disponible.
            AudioEngine.PlanRenderFill(3600, 1200, 480, target, out data, out silence);
            Check.Equal(data, 480, "nominal : données");
            Check.Equal(silence, 0, "nominal : silence");

            // Tampon vide et rendu vide : silence jusqu'à la cible.
            AudioEngine.PlanRenderFill(4800, 0, 0, target, out data, out silence);
            Check.Equal(data, 0, "vide : données");
            Check.Equal(silence, target, "vide : silence jusqu'à la cible");

            // Sous-remplissage avec un peu de données : données puis recentrage à la cible.
            AudioEngine.PlanRenderFill(4700, 100, 50, target, out data, out silence);
            Check.Equal(data, 50, "recentrage : données");
            Check.Equal(silence, target - 150, "recentrage : silence");

            // Juste au-dessus de cible/4 après les données : pas de silence.
            AudioEngine.PlanRenderFill(4700, 100, 200, target, out data, out silence);
            Check.Equal(data, 200, "seuil : données");
            Check.Equal(silence, 0, "seuil : silence");

            // Plafond 2·cible.
            AudioEngine.PlanRenderFill(2800, 2000, 5000, target, out data, out silence);
            Check.Equal(data, 2 * target - 2000, "plafond : données");
            Check.Equal(silence, 0, "plafond : silence");

            // Remplissage déjà au-delà de 2·cible : rien.
            AudioEngine.PlanRenderFill(2200, 2600, 5000, target, out data, out silence);
            Check.Equal(data, 0, "au-delà du plafond : données");
            Check.Equal(silence, 0, "au-delà du plafond : silence");

            // Place libre limitante.
            AudioEngine.PlanRenderFill(100, 100, 5000, target, out data, out silence);
            Check.Equal(data, 100, "place libre : données");
            Check.Equal(silence, 0, "place libre : silence");
        }

        private delegate bool Condition();

        private static bool WaitFor(Condition cond, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (cond()) return true;
                Thread.Sleep(20);
            }
            return cond();
        }
    }
}
