using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using AudioProtheses.Audio;
using AudioProtheses.Interop;

namespace AudioProtheses.Tests
{
    public static class DeviceTests
    {
        public static void HandsFreeDetection()
        {
            Check.True(DeviceManager.IsHandsFreeName("Casque (Phonak Hands-Free AG Audio)"), "Hands-Free détecté");
            Check.True(!DeviceManager.IsHandsFreeName("Haut-parleurs (Realtek(R) Audio)"), "Realtek n'est pas mains libres");
            Check.True(DeviceManager.IsHandsFreeName("Casque MAINS LIBRES"), "mains libres, casse ignorée");
            Check.True(!DeviceManager.IsHandsFreeName(null), "nom null");
        }

        public static void OptOutOfDuckingNeverThrows()
        {
            Check.True(!DeviceManager.OptOutOfDucking(null), "null");
            Check.True(!DeviceManager.OptOutOfDucking(new object()), "objet non COM");
            object released = new AudioProtheses.Interop.MMDeviceEnumeratorCom();
            Marshal.FinalReleaseComObject(released);
            Check.True(!DeviceManager.OptOutOfDucking(released), "RCW déjà relâché");
        }

        [Device]
        public static void ListsAtLeastOneOutput()
        {
            List<OutputDevice> outs = DeviceManager.ListOutputs();
            Check.True(outs.Count >= 1, "au moins une sortie");
            int defaults = 0;
            string defId = null;
            foreach (OutputDevice d in outs)
            {
                if (d.IsDefault) { defaults++; defId = d.Id; }
            }
            Check.Equal(defaults, 1, "une seule sortie par défaut");
            Check.Equal(defId, DeviceManager.GetDefaultOutputId(), "ID de la sortie par défaut");
        }

        [Device]
        public static void SetDefaultToCurrentDefaultSucceeds()
        {
            string error;
            bool ok = DeviceManager.TrySetDefaultOutput(DeviceManager.GetDefaultOutputId(), out error);
            Check.True(ok, "TrySetDefaultOutput : " + error);
            Check.True(error == null, "error null en cas de succès");
        }

        [Device]
        public static void SetDefaultRefusesInactiveOutput()
        {
            // Refusé avant tout appel à IPolicyConfig : la sortie par défaut ne bouge pas.
            string before = DeviceManager.GetDefaultOutputId();
            string error;
            bool ok = DeviceManager.TrySetDefaultOutput("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}", out error);
            Check.True(!ok, "ID inconnu refusé");
            Check.True(error != null && error.IndexOf("pas active", StringComparison.Ordinal) >= 0, "message : " + error);
            Check.Equal(DeviceManager.GetDefaultOutputId(), before, "sortie par défaut inchangée");
        }

        // Lecture seule directe de IAudioEndpointVolume sur la sortie par défaut : la valeur n'est pas bornée ici,
        // donc une méthode décalée dans la table virtuelle (dB à la place du scalaire) est vue.
        [Device]
        public static void EndpointVolumeReadsCoherentValues()
        {
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            IAudioEndpointVolume v = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.GetDefaultAudioEndpoint(0, 0, out dev);
                v = ActivateVolume(dev);
                Check.True(v != null, "IAudioEndpointVolume activée sur la sortie par défaut");
                float scalar, db;
                bool muted;
                v.GetMasterVolumeLevelScalar(out scalar);
                v.GetMasterVolumeLevel(out db);
                v.GetMute(out muted);
                string vals = "scalaire " + scalar.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                    + ", " + db.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " dB";
                Check.True(scalar >= 0f && scalar <= 1f, "scalaire dans [0, 1] (" + vals + ")");
                Check.True(db <= 0.001f, "niveau en dB <= 0 (" + vals + ")");
                if (scalar >= 0.999f) Check.True(db > -0.5f, "volume à fond : proche de 0 dB (" + vals + ")");
                if (scalar < 0.5f) Check.True(db < -0.001f, "volume sous 50 % : strictement sous 0 dB (" + vals + ")");
                Console.WriteLine("    sortie par défaut : " + vals + ", coupée : " + muted);
            }
            finally
            {
                ReleaseCom(v); ReleaseCom(dev); ReleaseCom(en);
            }
        }

        // Le OutputMuted publié par le moteur doit être celui que Windows donne (lecture directe de GetMute).
        [Device]
        public static void EnginePublishesWindowsMuteState()
        {
            AudioEngine engine = new AudioEngine(TestMode.SameDeviceMuted);
            engine.SetIdleCut(false, 3);   // le rendu doit rester ouvert malgré le silence
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            IAudioEndpointVolume v = null;
            try
            {
                engine.Start();
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3000 && !engine.GetStats().OutputVolumeKnown) Thread.Sleep(20);
                EngineStats s = engine.GetStats();
                Check.True(s.OutputVolumeKnown, "volume connu en moins de 3 s");
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.GetDefaultAudioEndpoint(0, 0, out dev);
                v = ActivateVolume(dev);
                bool direct;
                v.GetMute(out direct);
                Check.Equal(s.OutputMuted, direct, "OutputMuted du moteur = GetMute lu directement");
            }
            finally
            {
                engine.Stop();
                ReleaseCom(v); ReleaseCom(dev); ReleaseCom(en);
            }
        }

        private static IAudioEndpointVolume ActivateVolume(IMMDevice dev)
        {
            Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            object o;
            dev.Activate(ref iid, 23, IntPtr.Zero, out o);
            return o as IAudioEndpointVolume;
        }

        private static void ReleaseCom(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }
    }
}
