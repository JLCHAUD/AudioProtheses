using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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

        public static void SingleInstanceIsExclusive()
        {
            SingleInstance first = SingleInstance.TryAcquire();
            Check.True(first != null, "premier TryAcquire (aucune app AudioProtheses ne doit tourner)");
            try
            {
                SingleInstance second = SingleInstance.TryAcquire();
                Check.True(second == null, "second TryAcquire refusé");
                if (second != null) second.Dispose();
            }
            finally { first.Dispose(); }
            SingleInstance third = SingleInstance.TryAcquire();
            Check.True(third != null, "TryAcquire après Dispose");
            if (third != null) third.Dispose();
        }
    }
}
