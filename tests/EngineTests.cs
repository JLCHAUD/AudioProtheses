using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Media;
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
            List<EngineState> seen = new List<EngineState>();
            engine.StateChanged += delegate(object sender, EventArgs e)
            {
                lock (seen) seen.Add(((AudioEngine)sender).State);
            };
            EngineStats stats;
            try
            {
                engine.Start();
                Thread.Sleep(3000);
                stats = engine.GetStats();
                Check.Equal(engine.State, EngineState.Running, "état (" + engine.StatusMessage + ")");
            }
            finally
            {
                engine.Stop();
            }
            lock (seen)
            {
                Check.True(!seen.Contains(EngineState.Error), "aucune erreur pendant 3 s");
                Check.True(seen.Contains(EngineState.Running), "passage en Running signalé");
            }
            Check.True(stats.SampleRate > 0, "SampleRate > 0");
            Check.True(stats.Channels > 0, "Channels > 0");
            Check.True(stats.OutPeakDb < -60, "envoi inaudible (" + stats.OutPeakDb + " dB)");
            Console.WriteLine("    format " + stats.Format + ", trames " + stats.CapturedFrames
                + ", silences comblés " + stats.SilenceFills + ", sauts " + stats.Drops
                + ", latence " + stats.LatencyMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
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
