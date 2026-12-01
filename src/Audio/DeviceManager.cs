using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using AudioProtheses.Interop;

namespace AudioProtheses.Audio
{
    public sealed class OutputDevice
    {
        public string Id;
        public string Name;
        public bool IsDefault;
        public bool IsHandsFree;
    }

    public static class DeviceManager
    {
        private const int ERender = 0;
        private const int EConsole = 0;
        private const int StateActive = 1;

        // Chaque objet COM obtenu est relâché dans un finally : la supervision appelle ces
        // fonctions environ une fois par seconde pendant des heures.
        private static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); } catch (Exception) { }
            }
        }

        public static bool IsHandsFreeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("mains libres", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string NameOf(IMMDevice device, string fallback)
        {
            IPropertyStore store = null;
            try
            {
                device.OpenPropertyStore(0, out store);
                PropertyKey key = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14); // PKEY_Device_FriendlyName
                PropVariant value;
                store.GetValue(ref key, out value);
                string name = null;
                try
                {
                    if (value.vt == 31) name = Marshal.PtrToStringUni(value.p);
                }
                finally
                {
                    Native.PropVariantClear(ref value);
                }
                return string.IsNullOrEmpty(name) ? fallback : name;
            }
            catch (Exception)
            {
                return fallback;
            }
            finally
            {
                Release(store);
            }
        }

        public static string GetDefaultOutputId()
        {
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.GetDefaultAudioEndpoint(ERender, EConsole, out dev);
                string id;
                dev.GetId(out id);
                return id;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Release(dev);
                Release(en);
            }
        }

        // Nom d'une sortie, ou null s'il ne se lit pas.
        public static string GetOutputName(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.GetDevice(id, out dev);
                return NameOf(dev, null);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Release(dev);
                Release(en);
            }
        }

        public static List<OutputDevice> ListOutputs()
        {
            List<OutputDevice> list = new List<OutputDevice>();
            string defId = GetDefaultOutputId();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.EnumAudioEndpoints(ERender, StateActive, out col);
                uint n;
                col.GetCount(out n);
                for (uint i = 0; i < n; i++)
                {
                    IMMDevice dev = null;
                    try
                    {
                        col.Item(i, out dev);
                        string id;
                        dev.GetId(out id);
                        OutputDevice o = new OutputDevice();
                        o.Id = id;
                        o.Name = NameOf(dev, id);
                        o.IsDefault = defId != null && string.Equals(id, defId, StringComparison.OrdinalIgnoreCase);
                        o.IsHandsFree = IsHandsFreeName(o.Name);
                        list.Add(o);
                    }
                    catch (Exception)
                    {
                        // Un périphérique illisible est ignoré ; les autres restent listés.
                    }
                    finally
                    {
                        Release(dev);
                    }
                }
            }
            catch (Exception)
            {
                // Énumération impossible : liste telle qu'obtenue (éventuellement vide).
            }
            finally
            {
                Release(col);
                Release(en);
            }
            return list;
        }

        public static bool IsActive(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                en.GetDevice(id, out dev);
                int state;
                dev.GetState(out state);
                return state == StateActive;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                Release(dev);
                Release(en);
            }
        }

        public static bool TrySetDefaultOutput(string id, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(id))
            {
                error = "Aucune sortie audio n'est indiquée.";
                return false;
            }
            bool active = false;
            foreach (OutputDevice d in ListOutputs())
            {
                if (string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) { active = true; break; }
            }
            if (!active)
            {
                error = "Cette sortie audio n'est pas active (débranchée ou désactivée) : elle ne peut pas devenir la sortie par défaut.";
                return false;
            }
            IPolicyConfig policy = null;
            try
            {
                policy = (IPolicyConfig)new PolicyConfigClient();
                for (int role = 0; role <= 2; role++)
                {
                    policy.SetDefaultEndpoint(id, role);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = string.Format(CultureInfo.InvariantCulture,
                    "Impossible de changer la sortie audio par défaut (code 0x{0:X8}).", Marshal.GetHRForException(ex));
                return false;
            }
            finally
            {
                Release(policy);
            }
        }

        // Empêche Windows de baisser le volume de ce flux quand une communication démarre.
        // audioClient appartient à l'appelant : il n'est jamais relâché ici.
        public static bool OptOutOfDucking(object audioClient)
        {
            if (audioClient == null) return false;
            object service = null;
            try
            {
                // Le cast fait un QueryInterface : il peut lever sur un RCW déjà relâché, d'où le try.
                IAudioClient client = audioClient as IAudioClient;
                if (client == null) return false;
                Guid iid = new Guid("F4B1A599-7266-4319-A8C1-E70ACB11E8CD"); // IAudioSessionControl
                client.GetService(ref iid, out service);
                IAudioSessionControl2 control2 = (IAudioSessionControl2)service;
                control2.SetDuckingPreference(true);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                // Le cast vers IAudioSessionControl2 réutilise le même RCW : un seul relâchement.
                Release(service);
            }
        }

        public static void KeepTimerResolution()
        {
            try
            {
                PROCESS_POWER_THROTTLING_STATE state = new PROCESS_POWER_THROTTLING_STATE();
                state.Version = 1;
                state.ControlMask = 0x4; // PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION
                state.StateMask = 0;
                Native.SetProcessInformation(Native.GetCurrentProcess(), 4, ref state, Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
            }
            catch (Exception)
            {
                // Windows plus ancien (EntryPointNotFoundException) ou refus : sans importance.
            }
        }
    }
}
