using System;
using System.Threading;

namespace AudioProtheses.Ui
{
    /// <summary>Instance unique : mutex nommé + événement « afficher la fenêtre » pour le second lancement.</summary>
    public sealed class SingleInstance : IDisposable
    {
        private const string MutexName = "Local\\AudioProtheses.SingleInstance";
        private const string ShowName = "Local\\AudioProtheses.Show";

        private static readonly object gate = new object();
        private static bool heldInProcess;

        private readonly Mutex mutex;
        private readonly EventWaitHandle showEvent;
        private readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        private Thread listener;
        private bool disposed;

        private SingleInstance(Mutex m, EventWaitHandle e)
        {
            mutex = m;
            showEvent = e;
        }

        /// <summary>Renvoie l'instance si personne d'autre ne tourne, sinon null.</summary>
        public static SingleInstance TryAcquire()
        {
            lock (gate)
            {
                if (heldInProcess) return null;
                bool createdNew;
                Mutex m = new Mutex(true, MutexName, out createdNew);
                bool owned = createdNew;
                if (!createdNew)
                {
                    // Un propriétaire disparu sans libérer le mutex (« abandonné ») vaut acquisition réussie.
                    try { owned = m.WaitOne(0); }
                    catch (AbandonedMutexException) { owned = true; }
                }
                if (!owned)
                {
                    m.Close();
                    return null;
                }
                bool newEvent;
                EventWaitHandle ev = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName, out newEvent);
                heldInProcess = true;
                return new SingleInstance(m, ev);
            }
        }

        /// <summary>Demande à l'instance qui tourne d'afficher sa fenêtre. Sans effet si elle n'écoute pas.</summary>
        public static void SignalExisting()
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowName))
                {
                    ev.Set();
                }
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }

        /// <summary>Un fil d'arrière-plan appelle show (sur son propre fil) à chaque signal reçu.</summary>
        public void ListenForShow(Action show)
        {
            if (show == null) throw new ArgumentNullException("show");
            lock (gate)
            {
                if (disposed || listener != null) return;
                Thread t = new Thread(delegate()
                {
                    WaitHandle[] handles = new WaitHandle[] { showEvent, stopEvent };
                    while (true)
                    {
                        int i;
                        try { i = WaitHandle.WaitAny(handles); }
                        catch (ObjectDisposedException) { return; }
                        if (i != 0) return;
                        try { show(); }
                        catch (Exception) { }   // un échec d'affichage ne doit pas tuer l'écoute
                    }
                });
                t.IsBackground = true;
                t.Name = "AudioProtheses show";
                listener = t;
                t.Start();
            }
        }

        public void Dispose()
        {
            Thread t;
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                t = listener;
            }
            stopEvent.Set();
            if (t != null && t != Thread.CurrentThread) t.Join(1000);
            try { mutex.ReleaseMutex(); }
            catch (ApplicationException) { }   // libéré depuis un autre fil que le propriétaire : le noyau le fera à la fermeture
            mutex.Close();
            showEvent.Close();
            stopEvent.Close();
            lock (gate) { heldInProcess = false; }
        }
    }
}
