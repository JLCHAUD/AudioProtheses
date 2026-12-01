using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AudioProtheses.Audio;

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
    }
}
