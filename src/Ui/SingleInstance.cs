using System;
using System.Collections.Generic;
using System.Threading;

namespace AudioProtheses.Ui
{
    /// <summary>
    /// Instance unique : mutex nommé + événement « afficher la fenêtre » pour le second lancement,
    /// + événement « quitter » (Local\AudioProtheses.Quit) que Mettre-a-jour.ps1 lève pour fermer l'app proprement.
    /// </summary>
    public sealed class SingleInstance : IDisposable
    {
        private const string MutexName = "Local\\AudioProtheses.SingleInstance";
        private const string ShowName = "Local\\AudioProtheses.Show";
        /// <summary>Nom repris tel quel par Mettre-a-jour.ps1 : ne pas le changer sans changer le script.</summary>
        public const string QuitName = "Local\\AudioProtheses.Quit";

        private static readonly object gate = new object();
        // Noms de mutex tenus par ce processus : un Mutex est récursif sur un même fil, donc un second
        // TryAcquire du même fil réussirait à tort sans cette garde. Les autres processus et fils passent par le mutex.
        private static readonly HashSet<string> heldInProcess = new HashSet<string>();

        private readonly string mutexName;
        private readonly Mutex mutex;
        private readonly EventWaitHandle showEvent;
        private readonly EventWaitHandle quitEvent;
        private readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        private Thread listener;
        private bool disposed;

        private SingleInstance(string name, Mutex m, EventWaitHandle show, EventWaitHandle quit)
        {
            mutexName = name;
            mutex = m;
            showEvent = show;
            quitEvent = quit;
        }

        /// <summary>Renvoie l'instance si personne d'autre ne tourne, sinon null.</summary>
        public static SingleInstance TryAcquire()
        {
            return TryAcquire(MutexName, ShowName, QuitName);
        }

        /// <summary>Variante à noms libres (tests : noms uniques, sans toucher à l'application qui tourne).</summary>
        internal static SingleInstance TryAcquire(string mutexName, string showName)
        {
            return TryAcquire(mutexName, showName, showName + ".Quit");
        }

        internal static SingleInstance TryAcquire(string mutexName, string showName, string quitName)
        {
            lock (gate)
            {
                if (heldInProcess.Contains(mutexName)) return null;
                bool createdNew;
                Mutex m = new Mutex(true, mutexName, out createdNew);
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
                EventWaitHandle ev = new EventWaitHandle(false, EventResetMode.AutoReset, showName, out newEvent);
                // Un signal « quitter » resté levé avant notre démarrage ne doit pas nous fermer aussitôt.
                EventWaitHandle qv = new EventWaitHandle(false, EventResetMode.AutoReset, quitName, out newEvent);
                qv.Reset();
                heldInProcess.Add(mutexName);
                return new SingleInstance(mutexName, m, ev, qv);
            }
        }

        /// <summary>Demande à l'instance qui tourne d'afficher sa fenêtre. Sans effet si elle n'écoute pas.</summary>
        public static void SignalExisting()
        {
            Signal(ShowName);
        }

        /// <summary>Demande à l'instance qui écoute quitName de quitter. Faux si personne n'écoute ce nom.</summary>
        internal static bool SignalQuit(string quitName)
        {
            return Signal(quitName);
        }

        private static bool Signal(string name)
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(name))
                {
                    ev.Set();
                    return true;
                }
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            return false;
        }

        /// <summary>Un fil d'arrière-plan appelle show (sur son propre fil) à chaque signal reçu.</summary>
        public void ListenForShow(Action show)
        {
            Listen(show, null);
        }

        /// <summary>
        /// Un fil d'arrière-plan appelle show à chaque signal « afficher », et quit (s'il n'est pas null)
        /// au signal « quitter » ; tous deux sur ce fil-là : à l'appelant de repasser sur le fil de l'interface.
        /// </summary>
        public void Listen(Action show, Action quit)
        {
            if (show == null) throw new ArgumentNullException("show");
            lock (gate)
            {
                if (disposed || listener != null) return;
                Thread t = new Thread(delegate()
                {
                    WaitHandle[] handles = new WaitHandle[] { showEvent, quitEvent, stopEvent };
                    while (true)
                    {
                        int i;
                        try { i = WaitHandle.WaitAny(handles); }
                        catch (ObjectDisposedException) { return; }
                        if (i == 2) return;
                        if (i == 1 && quit == null) continue;   // personne ne sait quitter : signal ignoré
                        try
                        {
                            if (i == 0) show();
                            else quit();
                        }
                        catch (Exception) { }   // un échec ne doit pas tuer l'écoute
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
            quitEvent.Close();
            stopEvent.Close();
            lock (gate) { heldInProcess.Remove(mutexName); }
        }
    }
}
