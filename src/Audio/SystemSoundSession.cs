using System;
using System.Runtime.InteropServices;
using System.Threading;
using AudioProtheses.Interop;

namespace AudioProtheses.Audio
{
    /// <summary>
    /// La session audio « Sons système » d'une sortie (bips de Windows, sons des notifications) : son état, suivi par le
    /// rappel IAudioSessionEvents.OnStateChanged, et son compteur de crête. Son processus n'est pas stable (taskhostw, puis
    /// 0) : on suit la session, pas un processus.
    /// Fils : créée, interrogée et libérée sur le fil audio (MTA). Windows appelle les rappels sur un fil de travail MTA à
    /// lui ; ils n'écrivent que des champs volatils ou par Interlocked (ni appel COM, ni allocation, ni verrou).
    /// Aucune méthode ne lève : un échec rend « pas de session » ou « session perdue ».
    /// </summary>
    internal sealed class SystemSoundSession : IDisposable
    {
        private const int StateActive = 1;   // AudioSessionStateActive
        private static readonly Guid IidSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        private readonly float thresholdLinear = (float)Math.Pow(10.0, SilenceGate.ThresholdDb / 20.0);
        private object manager;                    // gardé avec la session, relâché à la fin
        private IAudioSessionControl2 control;
        private IAudioMeterInformation meter;      // même RCW que control (QueryInterface) : jamais relâché à part
        private Events events;
        private volatile bool active;
        private volatile bool disconnected;
        private int activations;

        private SystemSoundSession(object manager, IAudioSessionControl2 control)
        {
            this.manager = manager;
            this.control = control;
            try { meter = control as IAudioMeterInformation; }
            catch (Exception) { meter = null; }
            events = new Events(this);
            try
            {
                control.RegisterAudioSessionNotification(events);
            }
            catch (Exception)
            {
                events = null;   // sans rappel : l'état est relu à chaque supervision (1 s), c'est tout
            }
            Resync();
        }

        /// <summary>Session active (un son de Windows joue ou vient de jouer).</summary>
        public bool Active { get { return active; } }

        /// <summary>Nombre de passages à l'état actif vus depuis l'ouverture (rien n'est perdu entre deux lectures).</summary>
        public int Activations { get { return Volatile.Read(ref activations); } }

        /// <summary>Windows a déconnecté la session (périphérique retiré, format changé…) : à rouvrir.</summary>
        public bool Disconnected { get { return disconnected; } }

        /// <summary>Le rappel est en place (sinon, seul le relevé de chaque seconde suit l'état).</summary>
        public bool Notified { get { return events != null; } }

        /// <summary>Cherche la session « Sons système » de ce périphérique ; null s'il n'y en a pas (encore) ou en cas d'échec.</summary>
        public static SystemSoundSession TryOpen(IMMDevice device)
        {
            if (device == null) return null;
            object o = null;
            IAudioSessionEnumerator en = null;
            IAudioSessionControl2 found = null;
            try
            {
                Guid iid = IidSessionManager2;
                device.Activate(ref iid, 23, IntPtr.Zero, out o);
                IAudioSessionManager2 mgr = o as IAudioSessionManager2;
                if (mgr == null) return null;
                mgr.GetSessionEnumerator(out en);
                int n;
                en.GetCount(out n);
                for (int i = 0; i < n && found == null; i++)
                {
                    IAudioSessionControl2 c = null;
                    try
                    {
                        en.GetSession(i, out c);
                        if (c != null && c.IsSystemSoundsSession() == 0)
                        {
                            found = c;
                            c = null;
                        }
                    }
                    catch (Exception)
                    {
                        // session partie entre-temps : on passe à la suivante
                    }
                    finally
                    {
                        Release(c);
                    }
                }
                if (found == null) return null;
                SystemSoundSession s = new SystemSoundSession(o, found);
                o = null;
                found = null;
                return s;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Release(found);
                Release(en);
                Release(o);
            }
        }

        /// <summary>Relit l'état (rappel manqué, ou pas de rappel) ; une activation vue ici est comptée.</summary>
        public void Resync()
        {
            IAudioSessionControl2 c = control;
            if (c == null) return;
            try
            {
                int st;
                c.GetState(out st);
                bool a = st == StateActive;
                if (a && !active) Interlocked.Increment(ref activations);
                active = a;
            }
            catch (Exception)
            {
                active = false;
                disconnected = true;
            }
        }

        /// <summary>Vrai si la session joue un son au-dessus de −60 dBFS ; en cas de doute (pas de compteur), vrai.</summary>
        public bool ReadLoud()
        {
            IAudioMeterInformation m = meter;
            if (m == null) return true;
            try
            {
                float p;
                if (m.GetPeakValue(out p) != 0) return true;
                return p > thresholdLinear || float.IsNaN(p);
            }
            catch (Exception)
            {
                return true;
            }
        }

        public void Dispose()
        {
            IAudioSessionControl2 c = control;
            control = null;
            meter = null;
            active = false;
            if (c != null && events != null)
            {
                try { c.UnregisterAudioSessionNotification(events); }
                catch (Exception) { }
            }
            events = null;
            Release(c);
            Release(manager);
            manager = null;
        }

        private static void Release(object com)
        {
            if (com != null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); } catch (Exception) { }
            }
        }

        // Appelée par Windows sur ses propres fils : champs seulement.
        private sealed class Events : IAudioSessionEvents
        {
            private readonly SystemSoundSession owner;

            public Events(SystemSoundSession owner)
            {
                this.owner = owner;
            }

            public int OnDisplayNameChanged(IntPtr newDisplayName, IntPtr eventContext) { return 0; }
            public int OnIconPathChanged(IntPtr newIconPath, IntPtr eventContext) { return 0; }
            public int OnSimpleVolumeChanged(float newVolume, int newMute, IntPtr eventContext) { return 0; }
            public int OnChannelVolumeChanged(uint channelCount, IntPtr newChannelVolumes, uint changedChannel, IntPtr eventContext) { return 0; }
            public int OnGroupingParamChanged(IntPtr newGroupingParam, IntPtr eventContext) { return 0; }

            public int OnStateChanged(int newState)
            {
                if (newState == StateActive)
                {
                    Interlocked.Increment(ref owner.activations);
                    owner.active = true;
                }
                else
                {
                    owner.active = false;
                }
                return 0;
            }

            public int OnSessionDisconnected(int disconnectReason)
            {
                owner.active = false;
                owner.disconnected = true;
                return 0;
            }
        }
    }
}
