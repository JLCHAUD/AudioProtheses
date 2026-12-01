using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace AudioProtheses.Ui
{
    /// <summary>Raccourcis .lnk (Démarrage et Bureau), créés par liaison tardive sur WScript.Shell.</summary>
    public static class StartupShortcut
    {
        public const string FileName = "AudioProtheses.lnk";

        public static string PathIn(string folder)
        {
            return Path.Combine(folder, FileName);
        }

        public static bool Exists(string folder)
        {
            return File.Exists(PathIn(folder));
        }

        /// <summary>Crée (enabled) ou supprime (sinon) folder\AudioProtheses.lnk, lancé réduit.</summary>
        public static void Set(bool enabled, string appDir, string folder)
        {
            string lnk = PathIn(folder);
            if (enabled)
            {
                Directory.CreateDirectory(folder);
                Create(lnk, appDir, true);
            }
            else if (File.Exists(lnk))
            {
                File.Delete(lnk);
            }
        }

        /// <summary>Raccourci du Bureau : même lancement, mais fenêtre ouverte (sans -Minimized).</summary>
        public static void CreateDesktop(string appDir, string folder)
        {
            Directory.CreateDirectory(folder);
            Create(PathIn(folder), appDir, false);
        }

        private static void Create(string lnkPath, string appDir, bool minimized)
        {
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot");
            if (string.IsNullOrEmpty(systemRoot)) systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string target = Path.Combine(Path.Combine(systemRoot, "System32"), "conhost.exe");
            string args = "powershell.exe -NoProfile -WindowStyle Hidden -File \""
                + Path.Combine(appDir, "AudioProtheses.ps1") + "\"" + (minimized ? " -Minimized" : "");

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("WScript.Shell est introuvable sur ce PC.");
            object shell = Activator.CreateInstance(shellType);
            object link = null;
            try
            {
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = link.GetType();
                Put(lt, link, "TargetPath", target);
                Put(lt, link, "Arguments", args);
                Put(lt, link, "WorkingDirectory", appDir);
                Put(lt, link, "WindowStyle", 7);   // réduit : la console est de toute façon cachée par -WindowStyle Hidden
                Put(lt, link, "Description", "AudioProtheses : égaliseur du son du PC vers les prothèses");
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (TargetInvocationException ex)
            {
                throw new IOException("Impossible d'écrire le raccourci « " + lnkPath + " » : "
                    + (ex.InnerException != null ? ex.InnerException.Message : ex.Message));
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
                Marshal.ReleaseComObject(shell);
            }
        }

        private static void Put(Type t, object o, string prop, object value)
        {
            t.InvokeMember(prop, BindingFlags.SetProperty, null, o, new object[] { value });
        }
    }
}
