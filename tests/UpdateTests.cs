using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AudioProtheses.Tests
{
    /// <summary>
    /// Mettre-a-jour.ps1 et Package.ps1, lancés dans un powershell.exe séparé.
    /// Aucun accès réseau (-SourceZip), aucun lancement de l'app (-SansAppli) :
    /// TEMP et APPDATA du processus enfant pointent dans un dossier de test, pour prouver que rien n'est écrit ailleurs.
    /// </summary>
    public static class UpdateTests
    {
        // ------------------------------------------------------------------ outils

        private static string RepoRoot()
        {
            string fromEnv = Environment.GetEnvironmentVariable("AUDIOPROTHESES_ROOT");
            if (!string.IsNullOrEmpty(fromEnv) && File.Exists(Path.Combine(fromEnv, "AudioProtheses.ps1"))) return fromEnv;
            string d = Environment.CurrentDirectory;
            while (!string.IsNullOrEmpty(d))
            {
                if (File.Exists(Path.Combine(d, "AudioProtheses.ps1")) && Directory.Exists(Path.Combine(d, "scripts"))) return d;
                d = Path.GetDirectoryName(d);
            }
            throw new TestFailure("racine du dépôt introuvable (AUDIOPROTHESES_ROOT absent)");
        }

        private static string NewDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "AudioProthesesTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        private static void Cleanup(string d)
        {
            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private sealed class RunResult
        {
            public int ExitCode;
            public string Output;
        }

        /// <summary>Lance un script dans un powershell.exe neuf ; TEMP/TMP et APPDATA redirigés quand demandé.</summary>
        private static RunResult RunScript(string script, string args, string fakeTemp, string fakeAppData)
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -File \"" + script + "\" " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.Default;
            psi.StandardErrorEncoding = Encoding.Default;
            if (fakeTemp != null)
            {
                psi.EnvironmentVariables["TEMP"] = fakeTemp;
                psi.EnvironmentVariables["TMP"] = fakeTemp;
            }
            if (fakeAppData != null) psi.EnvironmentVariables["APPDATA"] = fakeAppData;

            using (Process p = Process.Start(psi))
            {
                StringBuilder err = new StringBuilder();
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (err) { err.AppendLine(e.Data); } };
                p.BeginErrorReadLine();
                string output = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(180000))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    throw new TestFailure("le script n'a pas fini en 3 minutes : " + script);
                }
                p.WaitForExit();
                RunResult r = new RunResult();
                r.ExitCode = p.ExitCode;
                lock (err) { r.Output = output + err.ToString(); }
                return r;
            }
        }

        private static void WriteText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        /// <summary>Zip à la manière de GitHub : tout sous un dossier racine « AudioProtheses-main/ ».</summary>
        private static void MakeZip(string zipPath, Dictionary<string, string> files)
        {
            using (FileStream fs = new FileStream(zipPath, FileMode.Create))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (KeyValuePair<string, string> kv in files)
                {
                    ZipArchiveEntry e = zip.CreateEntry("AudioProtheses-main/" + kv.Key);
                    using (Stream s = e.Open())
                    {
                        byte[] b = new UTF8Encoding(false).GetBytes(kv.Value);
                        s.Write(b, 0, b.Length);
                    }
                }
            }
        }

        /// <summary>Une version factice mais complète : lanceur, compilation commune (la vraie), un .cs qui compile.</summary>
        private static Dictionary<string, string> FakeRelease(string root, string csSource)
        {
            Dictionary<string, string> f = new Dictionary<string, string>();
            f["AudioProtheses.ps1"] = "# nouvelle version du lanceur";
            f["Install.ps1"] = "# nouvel installeur";
            f["Mettre-a-jour.ps1"] = File.ReadAllText(Path.Combine(root, "Mettre-a-jour.ps1"));
            f["Mettre-a-jour.bat"] = File.ReadAllText(Path.Combine(root, "Mettre-a-jour.bat"));
            f["LISEZMOI.md"] = "nouveau mode d'emploi";
            f["scripts/Import-Sources.ps1"] = File.ReadAllText(Path.Combine(root, "scripts", "Import-Sources.ps1"));
            f["src/Fake/Fake.cs"] = csSource;
            f["tests/FakeTests.cs"] = "// test";
            f["spike/prototype.html"] = "<html></html>";
            f["docs/notes.md"] = "notes";
            f[".claude/settings.json"] = "{}";
            f[".gitattributes"] = "* text=auto";
            return f;
        }

        private const string GoodCs = "namespace AudioProthesesFake { public static class Fake { public static int One() { return 1; } } }";
        private const string BadCs = "namespace AudioProthesesFake { public static class Fake { ceci ne compile pas } }";

        /// <summary>Dossier d'app « installée » : ancienne version + un fichier local à garder.</summary>
        private static string MakeInstalledApp(string parent)
        {
            string app = Path.Combine(parent, "app installée");
            WriteText(Path.Combine(app, "AudioProtheses.ps1"), "# ancienne version du lanceur");
            WriteText(Path.Combine(app, "src", "Old", "Old.cs"), "// ancien fichier local");
            WriteText(Path.Combine(app, "perso.txt"), "à moi");
            return app;
        }

        private static Dictionary<string, string> Snapshot(string dir)
        {
            Dictionary<string, string> snap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                snap[f.Substring(dir.Length)] = Convert.ToBase64String(File.ReadAllBytes(f));
            }
            return snap;
        }

        private static void CheckSameSnapshot(Dictionary<string, string> before, Dictionary<string, string> after, string what)
        {
            Check.Equal(after.Count, before.Count, what + " : nombre de fichiers");
            foreach (KeyValuePair<string, string> kv in before)
            {
                Check.True(after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value, what + " : " + kv.Key + " inchangé");
            }
        }

        private static bool IsEmptyDir(string d)
        {
            return !Directory.Exists(d) || !Directory.EnumerateFileSystemEntries(d).Any();
        }

        // ------------------------------------------------------------------ tests

        public static void UpdateFromLocalZipCopiesAndKeepsLocalFiles()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(root, GoodCs));
                string app = MakeInstalledApp(tmp);
                string fakeTemp = Path.Combine(tmp, "temp");
                string fakeAppData = Path.Combine(tmp, "appdata");
                Directory.CreateDirectory(fakeTemp);
                Directory.CreateDirectory(fakeAppData);

                RunResult r = RunScript(Path.Combine(root, "Mettre-a-jour.ps1"),
                    "-SourceZip \"" + zip + "\" -DossierApp \"" + app + "\" -SansAppli", fakeTemp, fakeAppData);
                Check.Equal(r.ExitCode, 0, "code de sortie (sortie : " + r.Output + ")");

                Check.Equal(File.ReadAllText(Path.Combine(app, "AudioProtheses.ps1")), "# nouvelle version du lanceur", "lanceur remplacé");
                Check.True(File.Exists(Path.Combine(app, "src", "Fake", "Fake.cs")), "nouveau .cs copié");
                Check.True(File.Exists(Path.Combine(app, "scripts", "Import-Sources.ps1")), "scripts copiés");
                Check.True(File.Exists(Path.Combine(app, "tests", "FakeTests.cs")), "tests copiés");
                Check.True(File.Exists(Path.Combine(app, "Mettre-a-jour.bat")), "le .bat est là");
                Check.True(File.Exists(Path.Combine(app, "perso.txt")), "fichier local en trop conservé");
                Check.True(File.Exists(Path.Combine(app, "src", "Old", "Old.cs")), "ancien .cs local conservé");
                Check.True(!Directory.Exists(Path.Combine(app, "spike")), "spike\\ pas copié");
                Check.True(!Directory.Exists(Path.Combine(app, "docs")), "docs\\ pas copié");
                Check.True(!Directory.Exists(Path.Combine(app, ".claude")), ".claude\\ pas copié");
                Check.True(!File.Exists(Path.Combine(app, ".gitattributes")), ".gitattributes pas copié");
                Check.True(File.Exists(Path.Combine(app, "version.txt")), "version.txt écrit");
                Check.True(File.ReadAllText(Path.Combine(app, "version.txt")).Trim().Length > 0, "version.txt non vide");

                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé (rien laissé dans TEMP)");
                Check.True(IsEmptyDir(fakeAppData), "APPDATA (réglages) jamais touché");
                Check.Equal(Directory.GetFileSystemEntries(tmp).Length, 4, "rien d'écrit à côté du dossier de l'app");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateFailsCleanlyWhenZipMissing()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);
                string fakeTemp = Path.Combine(tmp, "temp");
                Directory.CreateDirectory(fakeTemp);

                RunResult r = RunScript(Path.Combine(root, "Mettre-a-jour.ps1"),
                    "-SourceZip \"" + Path.Combine(tmp, "absent.zip") + "\" -DossierApp \"" + app + "\" -SansAppli", fakeTemp, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                Check.True(r.Output.IndexOf("intacte", StringComparison.OrdinalIgnoreCase) >= 0, "message clair (sortie : " + r.Output + ")");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateRefusesVersionThatDoesNotCompile()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(root, BadCs));
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);
                string fakeTemp = Path.Combine(tmp, "temp");
                Directory.CreateDirectory(fakeTemp);

                RunResult r = RunScript(Path.Combine(root, "Mettre-a-jour.ps1"),
                    "-SourceZip \"" + zip + "\" -DossierApp \"" + app + "\" -SansAppli", fakeTemp, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateRefusesArchiveWithoutLauncher()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                Dictionary<string, string> f = new Dictionary<string, string>();
                f["autre-chose.txt"] = "pas AudioProtheses";
                MakeZip(zip, f);
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);

                RunResult r = RunScript(Path.Combine(root, "Mettre-a-jour.ps1"),
                    "-SourceZip \"" + zip + "\" -DossierApp \"" + app + "\" -SansAppli", null, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
            }
            finally { Cleanup(tmp); }
        }

        public static void BatOnlyLaunchesScriptOnOneLine()
        {
            // cmd relit le .bat au fil de l'eau : une seule ligne de commandes, entièrement lue avant de lancer PowerShell,
            // garantit qu'un .bat réécrit pendant la mise à jour ne peut pas être exécuté à moitié.
            string bat = File.ReadAllText(Path.Combine(RepoRoot(), "Mettre-a-jour.bat"));
            string[] lines = bat.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Where(l => !l.TrimStart().StartsWith("@rem", StringComparison.OrdinalIgnoreCase)
                         && !l.TrimStart().StartsWith("rem", StringComparison.OrdinalIgnoreCase)).ToArray();
            Check.Equal(lines.Length, 1, "une seule ligne de commandes");
            Check.True(lines[0].Contains("powershell.exe -NoProfile -File \"%~dp0Mettre-a-jour.ps1\""), "lance le .ps1 : " + lines[0]);
            Check.True(lines[0].Contains("pause"), "pause à la fin");
            Check.True(lines[0].TrimEnd().EndsWith("exit /b", StringComparison.OrdinalIgnoreCase), "se termine par exit /b");
            Check.True(bat.All(c => c < 128), "ASCII seulement (pas d'accent dans un .bat)");
        }

        public static void PackageForMailRenamesBatAndPs1()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string outDir = Path.Combine(tmp, "dist");
                RunResult r = RunScript(Path.Combine(root, "scripts", "Package.ps1"), "-PourMail -DossierSortie \"" + outDir + "\"", null, null);
                Check.Equal(r.ExitCode, 0, "code de sortie (sortie : " + r.Output + ")");
                string[] zips = Directory.GetFiles(outDir, "*-mail.zip");
                Check.Equal(zips.Length, 1, "un zip -mail produit");
                List<string> names;
                using (ZipArchive z = ZipFile.OpenRead(zips[0]))
                {
                    names = z.Entries.Select(e => e.FullName).ToList();
                }
                Check.True(names.Contains("Mettre-a-jour.bat.txt"), "Mettre-a-jour.bat renommé en .bat.txt");
                Check.True(names.Contains("Mettre-a-jour.ps1.txt"), "Mettre-a-jour.ps1 renommé en .ps1.txt");
                Check.True(names.Contains("Install.ps1.txt"), "Install.ps1 renommé");
                Check.True(!names.Any(n => n.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)), "aucun .bat");
                Check.True(!names.Any(n => n.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)), "aucun .ps1");
            }
            finally { Cleanup(tmp); }
        }

        public static void PackageIncludesUpdater()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string outDir = Path.Combine(tmp, "dist");
                RunResult r = RunScript(Path.Combine(root, "scripts", "Package.ps1"), "-DossierSortie \"" + outDir + "\"", null, null);
                Check.Equal(r.ExitCode, 0, "code de sortie (sortie : " + r.Output + ")");
                string[] zips = Directory.GetFiles(outDir, "*.zip");
                Check.Equal(zips.Length, 1, "un zip produit");
                using (ZipArchive z = ZipFile.OpenRead(zips[0]))
                {
                    List<string> names = z.Entries.Select(e => e.FullName).ToList();
                    Check.True(names.Contains("Mettre-a-jour.bat"), "Mettre-a-jour.bat dans le paquet");
                    Check.True(names.Contains("Mettre-a-jour.ps1"), "Mettre-a-jour.ps1 dans le paquet");
                }
            }
            finally { Cleanup(tmp); }
        }
    }
}
