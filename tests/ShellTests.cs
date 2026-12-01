using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using AudioProtheses.Ui;

namespace AudioProtheses.Tests
{
    public static class ShellTests
    {
        private static string NewDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "AudioProthesesTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        private static void Cleanup(string d)
        {
            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { }
        }

        private sealed class LinkInfo
        {
            public string Target, Arguments, WorkingDirectory;
        }

        private static LinkInfo ReadLink(string path)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object link = null;
            try
            {
                link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                Type lt = link.GetType();
                LinkInfo info = new LinkInfo();
                info.Target = (string)lt.InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
                info.Arguments = (string)lt.InvokeMember("Arguments", BindingFlags.GetProperty, null, link, null);
                info.WorkingDirectory = (string)lt.InvokeMember("WorkingDirectory", BindingFlags.GetProperty, null, link, null);
                return info;
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
                Marshal.ReleaseComObject(shell);
            }
        }

        public static void StartupShortcutCreateAndRemove()
        {
            string tmp = NewDir();
            try
            {
                string appDir = Path.Combine(tmp, "app dir");
                StartupShortcut.Set(true, appDir, tmp);
                string lnk = Path.Combine(tmp, "AudioProtheses.lnk");
                Check.True(File.Exists(lnk), "le raccourci existe");
                LinkInfo info = ReadLink(lnk);
                Check.True(info.Target.EndsWith("conhost.exe", StringComparison.OrdinalIgnoreCase), "cible conhost.exe : " + info.Target);
                Check.True(info.Arguments.Contains("-Minimized"), "arguments avec -Minimized : " + info.Arguments);
                Check.True(info.Arguments.Contains(Path.Combine(appDir, "AudioProtheses.ps1")), "arguments avec le chemin du lanceur");
                StartupShortcut.Set(false, appDir, tmp);
                Check.True(!File.Exists(lnk), "le raccourci est supprimé");
                StartupShortcut.Set(false, appDir, tmp);   // supprimer l'absent ne lève rien
            }
            finally { Cleanup(tmp); }
        }

        public static void DesktopShortcutHasNoMinimized()
        {
            string tmp = NewDir();
            try
            {
                string appDir = Path.Combine(tmp, "app");
                StartupShortcut.CreateDesktop(appDir, tmp);
                LinkInfo info = ReadLink(Path.Combine(tmp, "AudioProtheses.lnk"));
                Check.True(info.Target.EndsWith("conhost.exe", StringComparison.OrdinalIgnoreCase), "cible conhost.exe");
                Check.True(!info.Arguments.Contains("-Minimized"), "pas de -Minimized : " + info.Arguments);
                Check.True(info.Arguments.Contains("AudioProtheses.ps1"), "arguments avec le lanceur");
                Check.Equal(info.WorkingDirectory, appDir, "dossier de travail");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdaterShortcutPointsToBat()
        {
            string tmp = NewDir();
            try
            {
                string appDir = Path.Combine(tmp, "app dir");
                StartupShortcut.CreateUpdater(appDir, tmp);
                string lnk = Path.Combine(tmp, StartupShortcut.UpdaterFileName);
                Check.True(File.Exists(lnk), "le raccourci de mise à jour existe");
                Check.Equal(StartupShortcut.UpdaterFileName, "Mettre à jour AudioProtheses.lnk", "nom du raccourci");
                LinkInfo info = ReadLink(lnk);
                Check.Equal(info.Target, Path.Combine(appDir, "Mettre-a-jour.bat"), "cible : le .bat");
                Check.Equal(info.WorkingDirectory, appDir, "dossier de travail");
                Check.True(!File.Exists(Path.Combine(tmp, "AudioProtheses.lnk")), "le raccourci de l'app n'est pas touché");
            }
            finally { Cleanup(tmp); }
        }

        public static void SingleInstanceQuitSignalCallsQuit()
        {
            string id = Guid.NewGuid().ToString("N");
            string mutexName = "Local\\AudioProthesesTest.Single." + id;
            string showName = "Local\\AudioProthesesTest.Show." + id;
            string quitName = "Local\\AudioProthesesTest.Quit." + id;

            Check.True(!SingleInstance.SignalQuit(quitName), "sans instance : SignalQuit renvoie faux");
            using (ManualResetEvent quitCalled = new ManualResetEvent(false))
            using (ManualResetEvent showCalled = new ManualResetEvent(false))
            {
                SingleInstance inst = SingleInstance.TryAcquire(mutexName, showName, quitName);
                Check.True(inst != null, "TryAcquire");
                try
                {
                    inst.Listen(delegate() { showCalled.Set(); }, delegate() { quitCalled.Set(); });
                    Check.True(SingleInstance.SignalQuit(quitName), "SignalQuit trouve l'instance");
                    Check.True(quitCalled.WaitOne(5000), "l'action quitter est appelée");
                    Check.True(!showCalled.WaitOne(200), "quitter n'affiche pas la fenêtre");
                }
                finally { inst.Dispose(); }
            }
        }

        public static void SingleInstanceIsExclusive()
        {
            // Noms uniques : le test ne dépend pas de l'application qui tourne peut-être sur ce PC.
            string id = Guid.NewGuid().ToString("N");
            string mutexName = "Local\\AudioProthesesTest.Single." + id;
            string showName = "Local\\AudioProthesesTest.Show." + id;

            // 1. Dans le processus : le second refuse (garde statique), puis réussit après Dispose.
            SingleInstance first = SingleInstance.TryAcquire(mutexName, showName);
            Check.True(first != null, "premier TryAcquire");
            try
            {
                SingleInstance second = SingleInstance.TryAcquire(mutexName, showName);
                Check.True(second == null, "second TryAcquire refusé");
                if (second != null) second.Dispose();
            }
            finally { first.Dispose(); }
            SingleInstance again = SingleInstance.TryAcquire(mutexName, showName);
            Check.True(again != null, "TryAcquire après Dispose");
            if (again != null) again.Dispose();

            // 2. Le mutex lui-même : tenu par un autre fil, il doit faire refuser TryAcquire.
            string otherName = "Local\\AudioProthesesTest.Other." + id;
            ManualResetEvent held = new ManualResetEvent(false);
            ManualResetEvent release = new ManualResetEvent(false);
            Thread holder = new Thread(delegate()
            {
                bool createdNew;
                using (Mutex m = new Mutex(true, otherName, out createdNew))
                {
                    held.Set();
                    release.WaitOne();
                    m.ReleaseMutex();
                }
            });
            holder.Start();
            try
            {
                Check.True(held.WaitOne(5000), "l'autre fil tient le mutex");
                SingleInstance blocked = SingleInstance.TryAcquire(otherName, showName);
                bool refused = blocked == null;
                if (blocked != null) blocked.Dispose();
                Check.True(refused, "TryAcquire refusé quand un autre fil tient le mutex");
            }
            finally
            {
                release.Set();
                holder.Join(5000);
            }
            SingleInstance afterRelease = SingleInstance.TryAcquire(otherName, showName);
            Check.True(afterRelease != null, "TryAcquire réussit quand l'autre fil a libéré");
            if (afterRelease != null) afterRelease.Dispose();
        }
    }
}
