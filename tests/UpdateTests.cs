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
    /// Mettre-a-jour.ps1, Package.ps1 et Install.ps1, lancés dans un powershell.exe séparé.
    /// Aucun accès réseau (-SourceZip), aucun lancement de l'app (-SansAppli), aucun vrai Bureau (-DossierBureau) :
    /// TEMP et APPDATA du processus enfant pointent dans un dossier de test, pour prouver que rien n'est écrit ailleurs.
    /// </summary>
    public static class UpdateTests
    {
        private const int TimeoutMs = 180000;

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

        private static RunResult RunScript(string script, string args, string fakeTemp, string fakeAppData)
        {
            return RunScript(script, args, fakeTemp, fakeAppData, null);
        }

        /// <summary>
        /// Lance un script dans un powershell.exe neuf ; TEMP/TMP et APPDATA redirigés quand demandé.
        /// stdin : texte envoyé au script (sinon -NonInteractive : une invite fait échouer au lieu de bloquer).
        /// Au-delà de TimeoutMs, le processus est tué et le test échoue.
        /// </summary>
        private static RunResult RunScript(string script, string args, string fakeTemp, string fakeAppData, string stdin)
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile " + (stdin == null ? "-NonInteractive " : "") + "-File \"" + script + "\" " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = Encoding.Default;
            psi.StandardErrorEncoding = Encoding.Default;
            if (fakeTemp != null)
            {
                psi.EnvironmentVariables["TEMP"] = fakeTemp;
                psi.EnvironmentVariables["TMP"] = fakeTemp;
            }
            if (fakeAppData != null) psi.EnvironmentVariables["APPDATA"] = fakeAppData;

            StringBuilder all = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                DataReceivedEventHandler collect = delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) lock (all) { all.AppendLine(e.Data); }
                };
                p.OutputDataReceived += collect;
                p.ErrorDataReceived += collect;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (stdin != null) p.StandardInput.Write(stdin);
                p.StandardInput.Close();
                if (!p.WaitForExit(TimeoutMs))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    p.WaitForExit(5000);
                    lock (all) { throw new TestFailure("le script n'a pas fini en " + (TimeoutMs / 1000) + " s (tué) : " + script + "\n" + all); }
                }
                p.WaitForExit();   // vide les lectures asynchrones
                RunResult r = new RunResult();
                r.ExitCode = p.ExitCode;
                lock (all) { r.Output = all.ToString(); }
                return r;
            }
        }

        private static RunResult RunUpdate(string zip, string app, string fakeTemp, string fakeAppData)
        {
            return RunScript(Path.Combine(RepoRoot(), "Mettre-a-jour.ps1"),
                "-SourceZip \"" + zip + "\" -DossierApp \"" + app + "\" -SansAppli", fakeTemp, fakeAppData);
        }

        private static void CheckOutput(RunResult r, string expected, string what)
        {
            // La console de l'enfant peut abîmer les accents : on cherche des morceaux sans accent.
            Check.True(r.Output.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0,
                what + " : « " + expected + " » attendu dans la sortie :\n" + r.Output);
        }

        private static void WriteText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        /// <summary>Zip à la manière de GitHub : tout sous « AudioProtheses-main/ », SHA en commentaire de fin si donné.</summary>
        private static void MakeZip(string zipPath, Dictionary<string, string> files, string shaComment)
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
            if (shaComment != null)
            {
                // Fin de zip sans commentaire : les 22 octets de l'EOCD, longueur du commentaire aux 2 derniers.
                byte[] bytes = File.ReadAllBytes(zipPath);
                byte[] comment = Encoding.ASCII.GetBytes(shaComment);
                bytes[bytes.Length - 2] = (byte)(comment.Length & 0xFF);
                bytes[bytes.Length - 1] = (byte)(comment.Length >> 8);
                File.WriteAllBytes(zipPath, bytes.Concat(comment).ToArray());
            }
        }

        private static void MakeZip(string zipPath, Dictionary<string, string> files)
        {
            MakeZip(zipPath, files, null);
        }

        /// <summary>Une version factice mais complète, plus des fichiers hors liste blanche qui ne doivent jamais arriver.</summary>
        private static Dictionary<string, string> FakeRelease(string csSource)
        {
            string root = RepoRoot();
            Dictionary<string, string> f = new Dictionary<string, string>();
            f["AudioProtheses.ps1"] = "# nouvelle version du lanceur";
            f["Install.ps1"] = "# nouvel installeur";
            f["Mettre-a-jour.ps1"] = File.ReadAllText(Path.Combine(root, "Mettre-a-jour.ps1"));
            f["Mettre-a-jour.bat"] = File.ReadAllText(Path.Combine(root, "Mettre-a-jour.bat"));
            f["LISEZMOI.md"] = "nouveau mode d'emploi";
            f["scripts/Import-Sources.ps1"] = File.ReadAllText(Path.Combine(root, "scripts", "Import-Sources.ps1"));
            f["src/Fake/Fake.cs"] = csSource;
            // Hors liste blanche :
            f["src/Fake/notes.txt"] = "pas un .cs";
            f["src/.vscode/tasks.json"] = "{}";
            f["scripts/verify.ps1"] = "# outil de dev";
            f["tests/FakeTests.cs"] = "// test";
            f["spike/prototype.html"] = "<html></html>";
            f["docs/notes.md"] = "notes";
            f[".claude/settings.json"] = "{}";
            f[".mcp.json"] = "{}";
            f["CLAUDE.md"] = "consignes";
            f[".gitattributes"] = "* text=auto";
            return f;
        }

        private const string GoodCs = "namespace AudioProthesesFake { public static class Fake { public static int One() { return 1; } } }";
        private const string BadCs = "namespace AudioProthesesFake { public static class Fake { ceci ne compile pas } }";

        /// <summary>Dossier d'app « installée » : ancienne version + un fichier local hors liste blanche.</summary>
        private static string MakeInstalledApp(string parent)
        {
            string app = Path.Combine(parent, "app installée");
            WriteText(Path.Combine(app, "AudioProtheses.ps1"), "# ancienne version du lanceur");
            WriteText(Path.Combine(app, "src", "Old", "Old.cs"), "namespace AudioProthesesOld { public class Old { } }");
            WriteText(Path.Combine(app, "src", "Fake", "Fake.cs"), "namespace AudioProthesesFake { public static class Fake { } }");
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
            foreach (string k in after.Keys) Check.True(before.ContainsKey(k), what + " : fichier en plus " + k);
            foreach (KeyValuePair<string, string> kv in before)
            {
                Check.True(after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value, what + " : " + kv.Key + " inchangé");
            }
        }

        private static bool IsEmptyDir(string d)
        {
            return !Directory.Exists(d) || !Directory.EnumerateFileSystemEntries(d).Any();
        }

        /// <summary>Le dossier se compile-t-il comme au lancement de l'app (Import-Sources dans un powershell neuf) ?</summary>
        private static void CheckCompiles(string app, string what)
        {
            string tmp = NewDir();
            try
            {
                string script = Path.Combine(tmp, "compile.ps1");
                File.WriteAllText(script,
                    "param([string]$Root)\r\n. (Join-Path $Root 'scripts\\Import-Sources.ps1')\r\nImport-Sources -Root $Root\r\n",
                    new UTF8Encoding(true));
                RunResult r = RunScript(script, "-Root \"" + app + "\"", null, null);
                Check.Equal(r.ExitCode, 0, what + " (sortie : " + r.Output + ")");
            }
            finally { Cleanup(tmp); }
        }

        // ------------------------------------------------------------------ mise à jour réussie

        public static void UpdateFromLocalZipAppliesWhitelist()
        {
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(GoodCs));
                string app = MakeInstalledApp(tmp);
                string fakeTemp = Path.Combine(tmp, "temp");
                string fakeAppData = Path.Combine(tmp, "appdata");
                Directory.CreateDirectory(fakeTemp);
                Directory.CreateDirectory(fakeAppData);

                RunResult r = RunUpdate(zip, app, fakeTemp, fakeAppData);
                Check.Equal(r.ExitCode, 0, "code de sortie (sortie : " + r.Output + ")");

                Check.Equal(File.ReadAllText(Path.Combine(app, "AudioProtheses.ps1")), "# nouvelle version du lanceur", "lanceur remplacé");
                Check.Equal(File.ReadAllText(Path.Combine(app, "src", "Fake", "Fake.cs")), GoodCs, ".cs remplacé");
                Check.True(File.Exists(Path.Combine(app, "scripts", "Import-Sources.ps1")), "compilation commune copiée");
                Check.True(File.Exists(Path.Combine(app, "Mettre-a-jour.bat")), "le .bat est là");
                Check.True(File.Exists(Path.Combine(app, "perso.txt")), "fichier local hors liste blanche conservé");

                // Liste blanche : rien d'autre n'arrive.
                foreach (string absent in new[] { "src\\Fake\\notes.txt", "src\\.vscode\\tasks.json", "scripts\\verify.ps1",
                    "tests\\FakeTests.cs", "spike\\prototype.html", "docs\\notes.md", ".claude\\settings.json", ".mcp.json",
                    "CLAUDE.md", ".gitattributes" })
                {
                    Check.True(!File.Exists(Path.Combine(app, absent)), absent + " pas copié");
                }

                // src\ aligné : l'ancien .cs absent de la nouvelle version quitte src\, mais reste restaurable.
                Check.True(!File.Exists(Path.Combine(app, "src", "Old", "Old.cs")), "ancien .cs retiré de src\\");
                string[] saved = Directory.GetFiles(Path.Combine(app, "sauvegardes-maj"), "Old.cs", SearchOption.AllDirectories);
                Check.Equal(saved.Length, 1, "ancien .cs dans la sauvegarde");
                CheckCompiles(app, "l'app mise à jour se compile");

                Check.True(File.ReadAllText(Path.Combine(app, "version.txt")).Trim().Length > 0, "version.txt écrit");
                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé (rien laissé dans TEMP)");
                Check.True(IsEmptyDir(fakeAppData), "APPDATA (réglages) jamais touché");
                Check.Equal(Directory.GetFileSystemEntries(tmp).Length, 4, "rien d'écrit à côté du dossier de l'app");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateHandlesCsRenamedBetweenVersions()
        {
            // Même classe, fichier renommé : sans alignement de src\, l'ancien et le nouveau fichier
            // définiraient deux fois le type et l'app ne démarrerait plus.
            string tmp = NewDir();
            try
            {
                string type = "namespace AudioProthesesFake { public static class Renamed { public static int V() { return 2; } } }";
                Dictionary<string, string> release = FakeRelease(GoodCs);
                release["src/Ui/Bar.cs"] = type;
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, release);
                string app = MakeInstalledApp(tmp);
                WriteText(Path.Combine(app, "src", "Ui", "Foo.cs"), type);
                CheckCompiles(app, "l'ancienne version se compile");

                RunResult r = RunUpdate(zip, app, null, null);
                Check.Equal(r.ExitCode, 0, "code de sortie (sortie : " + r.Output + ")");
                Check.True(!File.Exists(Path.Combine(app, "src", "Ui", "Foo.cs")), "Foo.cs retiré de src\\");
                Check.True(File.Exists(Path.Combine(app, "src", "Ui", "Bar.cs")), "Bar.cs installé");
                CheckCompiles(app, "l'app se compile après le renommage");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateInstallsExactlyWhatPackageShips()
        {
            // Package.ps1 et la liste blanche de Mettre-a-jour.ps1 doivent livrer exactement les mêmes fichiers.
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                string outDir = Path.Combine(tmp, "dist");
                RunResult p = RunScript(Path.Combine(root, "scripts", "Package.ps1"), "-DossierSortie \"" + outDir + "\"", null, null);
                Check.Equal(p.ExitCode, 0, "Package (sortie : " + p.Output + ")");
                string zip = Directory.GetFiles(outDir, "*.zip").Single();
                HashSet<string> shipped;
                using (ZipArchive z = ZipFile.OpenRead(zip))
                {
                    shipped = new HashSet<string>(z.Entries.Select(e => e.FullName.Replace('/', '\\')), StringComparer.OrdinalIgnoreCase);
                }

                string app = Path.Combine(tmp, "app");
                WriteText(Path.Combine(app, "AudioProtheses.ps1"), "# ancienne");
                RunResult r = RunUpdate(zip, app, null, null);
                Check.Equal(r.ExitCode, 0, "mise à jour (sortie : " + r.Output + ")");

                HashSet<string> installed = new HashSet<string>(
                    Directory.GetFiles(app, "*", SearchOption.AllDirectories)
                        .Select(f => f.Substring(app.Length + 1))
                        .Where(f => !f.Equals("version.txt", StringComparison.OrdinalIgnoreCase)
                                 && !f.StartsWith("sauvegardes-maj\\", StringComparison.OrdinalIgnoreCase)),
                    StringComparer.OrdinalIgnoreCase);
                Check.True(shipped.Contains("Mettre-a-jour.bat") && shipped.Contains("Mettre-a-jour.ps1"), "le paquet livre la mise à jour");
                foreach (string s in shipped) Check.True(installed.Contains(s), "livré par le paquet mais pas installé : " + s);
                foreach (string s in installed) Check.True(shipped.Contains(s), "installé mais absent du paquet : " + s);
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateSaysUpToDateFromZipComment()
        {
            string tmp = NewDir();
            try
            {
                string sha = "0123456789abcdef0123456789abcdef01234567";
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(GoodCs), sha);
                string app = MakeInstalledApp(tmp);

                RunResult first = RunUpdate(zip, app, null, null);
                Check.Equal(first.ExitCode, 0, "première mise à jour (sortie : " + first.Output + ")");
                Check.Equal(File.ReadAllLines(Path.Combine(app, "version.txt"))[0], sha, "SHA lu dans le commentaire du zip");

                Dictionary<string, string> before = Snapshot(app);
                RunResult second = RunUpdate(zip, app, null, null);
                Check.Equal(second.ExitCode, 0, "seconde passe (sortie : " + second.Output + ")");
                CheckOutput(second, "Mettre-a-jour.ps1 -Force", "message « déjà à jour »");
                CheckSameSnapshot(before, Snapshot(app), "rien touché quand déjà à jour");
            }
            finally { Cleanup(tmp); }
        }

        // ------------------------------------------------------------------ échecs

        public static void UpdateFailsCleanlyWhenZipMissing()
        {
            string tmp = NewDir();
            try
            {
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);
                string fakeTemp = Path.Combine(tmp, "temp");
                Directory.CreateDirectory(fakeTemp);

                RunResult r = RunUpdate(Path.Combine(tmp, "absent.zip"), app, fakeTemp, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckOutput(r, "Archive introuvable", "cause");
                CheckOutput(r, "intacte", "rien touché");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateRefusesVersionThatDoesNotCompile()
        {
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(BadCs));
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);
                string fakeTemp = Path.Combine(tmp, "temp");
                Directory.CreateDirectory(fakeTemp);

                RunResult r = RunUpdate(zip, app, fakeTemp, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckOutput(r, "ne se compile pas", "cause");
                CheckOutput(r, "intacte", "rien touché");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
                Check.True(IsEmptyDir(fakeTemp), "dossier temporaire nettoyé");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateRefusesArchiveWithoutLauncher()
        {
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                Dictionary<string, string> f = new Dictionary<string, string>();
                f["autre-chose.txt"] = "pas AudioProtheses";
                MakeZip(zip, f);
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);

                RunResult r = RunUpdate(zip, app, null, null);
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckOutput(r, "ne contient pas AudioProtheses", "cause");
                CheckSameSnapshot(before, Snapshot(app), "app intacte");
            }
            finally { Cleanup(tmp); }
        }

        public static void UpdateRollsBackWhenCopyFails()
        {
            // Un fichier de src\ lisible mais non inscriptible (tenu ouvert par ce test) : la copie échoue au milieu,
            // après avoir retiré Old.cs, remplacé le lanceur et ajouté des fichiers. Tout doit revenir comme avant.
            string tmp = NewDir();
            try
            {
                string zip = Path.Combine(tmp, "source.zip");
                MakeZip(zip, FakeRelease(GoodCs));
                string app = MakeInstalledApp(tmp);
                Dictionary<string, string> before = Snapshot(app);

                RunResult r;
                using (new FileStream(Path.Combine(app, "src", "Fake", "Fake.cs"), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    r = RunUpdate(zip, app, null, null);
                }
                Check.True(r.ExitCode != 0, "code de sortie non nul");
                CheckOutput(r, "ancienne version a", "message de remise en place");
                Check.True(r.Output.IndexOf("intacte", StringComparison.OrdinalIgnoreCase) < 0, "ne prétend pas « intacte » après le début de la copie");
                CheckSameSnapshot(before, Snapshot(app), "ancienne version remise en place");
                Check.True(!Directory.Exists(Path.Combine(app, "sauvegardes-maj")), "sauvegarde retirée après une remise en place complète");
            }
            finally { Cleanup(tmp); }
        }

        // ------------------------------------------------------------------ .bat, paquet, installeur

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

        public static void InstallCreatesUpdaterShortcutOnlyWithBat()
        {
            string root = RepoRoot();
            string tmp = NewDir();
            try
            {
                // Une app installée complète (pour que la compilation de contrôle passe), sans le .bat : version mail non renommée.
                string app = Path.Combine(tmp, "app");
                Directory.CreateDirectory(Path.Combine(app, "scripts"));
                File.Copy(Path.Combine(root, "Install.ps1"), Path.Combine(app, "Install.ps1"));
                File.Copy(Path.Combine(root, "scripts", "Import-Sources.ps1"), Path.Combine(app, "scripts", "Import-Sources.ps1"));
                foreach (string cs in Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
                {
                    string dest = Path.Combine(app, cs.Substring(root.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(cs, dest);
                }
                File.Copy(Path.Combine(root, "Mettre-a-jour.bat"), Path.Combine(app, "Mettre-a-jour.bat.txt"));
                string desk = Path.Combine(tmp, "bureau");
                string startup = Path.Combine(tmp, "demarrage");
                string args = "-DossierBureau \"" + desk + "\" -DossierDemarrage \"" + startup + "\"";

                RunResult r = RunScript(Path.Combine(app, "Install.ps1"), args, null, null, "N\r\n");
                Check.Equal(r.ExitCode, 0, "installation sans .bat (sortie : " + r.Output + ")");
                Check.True(File.Exists(Path.Combine(desk, "AudioProtheses.lnk")), "raccourci de l'app créé");
                Check.True(!File.Exists(Path.Combine(desk, AudioProtheses.Ui.StartupShortcut.UpdaterFileName)), "pas de raccourci de mise à jour mort");
                CheckOutput(r, "Mettre-a-jour.bat est absent", "message clair");
                CheckOutput(r, ".bat.txt", "conseil de renommage");

                File.Move(Path.Combine(app, "Mettre-a-jour.bat.txt"), Path.Combine(app, "Mettre-a-jour.bat"));
                r = RunScript(Path.Combine(app, "Install.ps1"), args, null, null, "N\r\n");
                Check.Equal(r.ExitCode, 0, "installation avec .bat (sortie : " + r.Output + ")");
                Check.True(File.Exists(Path.Combine(desk, AudioProtheses.Ui.StartupShortcut.UpdaterFileName)), "raccourci de mise à jour créé");
            }
            finally { Cleanup(tmp); }
        }
    }
}
