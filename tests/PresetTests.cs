using System;
using System.Collections.Generic;
using System.IO;
using AudioProtheses.Dsp;
using AudioProtheses.Settings;

namespace AudioProtheses.Tests
{
    public static class PresetTests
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

        private static Preset Make(string name, double gain0)
        {
            Preset p = new Preset();
            p.Name = name;
            p.Chain = ChainSettings.Default();
            p.Chain.EqGainsDb[0] = gain0;
            p.Chain.VolumeDb = 2.5;
            return p;
        }

        private static int CountPersonal(PresetStore st)
        {
            int n = 0;
            foreach (Preset p in st.All()) if (!p.BuiltIn) n++;
            return n;
        }

        public static void BuiltInsInOrder()
        {
            string dir = NewDir();
            try
            {
                List<Preset> all = new PresetStore(dir).All();
                Check.Equal<int>(all.Count, 4, "4 préréglages");
                Check.Equal<string>(all[0].Name, "Plat", "1");
                Check.Equal<string>(all[1].Name, "Graves +", "2");
                Check.Equal<string>(all[2].Name, "Voix claire", "3");
                Check.Equal<string>(all[3].Name, "Teams", "4");
                for (int i = 0; i < 4; i++) Check.True(all[i].BuiltIn, "BuiltIn " + i);
            }
            finally { Cleanup(dir); }
        }

        public static void BuiltInValues()
        {
            List<Preset> b = PresetStore.BuiltIns();
            double[] g = b[1].Chain.EqGainsDb;
            Check.Near(g[0], 6, 0, "graves 0");
            Check.Near(g[6], 6, 0, "graves 6");
            Check.Near(g[7], 8, 0, "graves 7");
            Check.Near(g[8], 8, 0, "graves 8");
            Check.Near(g[9], 6, 0, "graves 9");
            Check.Near(g[10], 4, 0, "graves 10");
            Check.Near(g[11], 2, 0, "graves 11");
            Check.Near(g[12], 0, 0, "graves 12");
            g = b[2].Chain.EqGainsDb;
            Check.Near(g[7], 0, 0, "voix 7");
            Check.Near(g[8], 2, 0, "voix 8");
            Check.Near(g[10], 2, 0, "voix 10");
            Check.Near(g[17], 3, 0, "voix 17");
            Check.Near(g[19], 3, 0, "voix 19");
            Check.Near(g[20], 5, 0, "voix 20");
            Check.Near(g[23], 5, 0, "voix 23");
            Check.Near(g[24], 3, 0, "voix 24");
            Check.Near(g[25], 0, 0, "voix 25");
            g = b[3].Chain.EqGainsDb;
            Check.Near(g[0], -15, 0, "teams 0");
            Check.Near(g[5], -15, 0, "teams 5");
            Check.Near(g[6], -8, 0, "teams 6");
            Check.Near(g[7], -3, 0, "teams 7");
            Check.Near(g[8], 0, 0, "teams 8");
            Check.Near(g[17], 3, 0, "teams 17");
            Check.Near(g[23], 3, 0, "teams 23");
            Check.Near(g[24], 0, 0, "teams 24");
            CompressorSettings c = b[3].Chain.Compressor;
            Check.Near(c.ThresholdDb, -30, 0, "seuil");
            Check.Near(c.Ratio, 3, 0, "taux");
            Check.Near(c.AttackMs, 5, 0, "attaque");
            Check.Near(c.ReleaseMs, 200, 0, "relâchement");
            Check.Near(c.KneeDb, 6, 0, "genou");
            Check.Near(c.MakeupDb, 6, 0, "compensation");
            for (int i = 0; i < 31; i++) Check.Near(b[0].Chain.EqGainsDb[i], 0, 0, "plat " + i);
            PresetStore.BuiltIns()[0].Chain.EqGainsDb[0] = 9;
            Check.Near(PresetStore.BuiltIns()[0].Chain.EqGainsDb[0], 0, 0, "instances neuves");
        }

        public static void SaveRenameDelete()
        {
            string dir = NewDir();
            try
            {
                PresetStore st = new PresetStore(dir);
                string err;
                Check.True(st.TrySave(Make("Réunion", 3.5), out err), "save : " + err);
                Check.True(err == null, "error null");
                Preset p = st.Find("Réunion");
                Check.True(p != null, "retrouvé");
                Check.True(!p.BuiltIn, "personnel");
                Check.Near(p.Chain.EqGainsDb[0], 3.5, 0, "gain relu");
                Check.Near(p.Chain.VolumeDb, 2.5, 0, "volume relu");
                Check.Equal<int>(st.All().Count, 5, "5");

                Check.True(st.TryRename("Réunion", "Réunion 2", out err), "rename : " + err);
                Check.True(st.Find("Réunion") == null, "ancien absent");
                Check.True(st.Find("Réunion 2") != null, "nouveau présent");
                Check.Near(st.Find("Réunion 2").Chain.EqGainsDb[0], 3.5, 0, "gain conservé");
                Check.Equal<int>(CountPersonal(st), 1, "un seul personnel");

                Check.True(st.TryDelete("Réunion 2", out err), "delete : " + err);
                Check.Equal<int>(st.All().Count, 4, "4 fournis");
            }
            finally { Cleanup(dir); }
        }

        public static void InvalidAndReservedNames()
        {
            string dir = NewDir();
            try
            {
                PresetStore st = new PresetStore(dir);
                string err;
                Check.True(!st.TrySave(Make("Teams", 1), out err), "Teams refusé");
                Check.True(!string.IsNullOrEmpty(err), "message");
                Check.True(!st.TrySave(Make("teams", 1), out err), "teams refusé (casse)");
                Check.True(!st.TrySave(Make("   ", 1), out err), "vide refusé");
                Preset b = Make("Perso", 1); b.BuiltIn = true;
                Check.True(!st.TrySave(b, out err), "BuiltIn refusé");

                Check.Equal<string>(PresetStore.FileNameFor("A/B"), "A_B.ini", "A/B");
                Check.Equal<string>(PresetStore.FileNameFor("con"), "_con.ini", "con");
                Check.Equal<string>(PresetStore.FileNameFor("LPT3"), "_LPT3.ini", "LPT3");

                Check.True(st.TrySave(Make("A/B", 2), out err), "A/B : " + err);
                Check.True(st.Find("A/B") != null, "A/B relu sous son nom");

                Check.True(st.TrySave(Make("Doublon", 1), out err), "1re");
                Check.True(st.TrySave(Make("Doublon", 4), out err), "2e");
                Check.True(st.TrySave(Make("doublon", 5), out err), "casse différente remplace");
                int n = 0;
                foreach (Preset p in st.All()) if (string.Equals(p.Name, "Doublon", StringComparison.OrdinalIgnoreCase)) n++;
                Check.Equal<int>(n, 1, "pas de doublon");
                Check.Near(st.Find("DOUBLON").Chain.EqGainsDb[0], 5, 0, "remplacé");
            }
            finally { Cleanup(dir); }
        }

        public static void SanitizedNameCollisionRefused()
        {
            string dir = NewDir();
            try
            {
                PresetStore st = new PresetStore(dir);
                string err;
                Check.True(st.TrySave(Make("A/B", 1), out err), "A/B");
                Check.True(!st.TrySave(Make("A_B", 2), out err), "A_B refusé");
                Check.True(!string.IsNullOrEmpty(err), "message");
                Check.Near(st.Find("A/B").Chain.EqGainsDb[0], 1, 0, "A/B intact");
            }
            finally { Cleanup(dir); }
        }

        public static void RenameRules()
        {
            string dir = NewDir();
            try
            {
                PresetStore st = new PresetStore(dir);
                string err;
                st.TrySave(Make("Un", 1), out err);
                st.TrySave(Make("Deux", 2), out err);
                Check.True(!st.TryRename("Inconnu", "X", out err), "ancien introuvable");
                Check.True(!string.IsNullOrEmpty(err), "message 1");
                Check.True(!st.TryRename("Teams", "X", out err), "ancien fourni");
                Check.True(!st.TryRename("Un", "", out err), "nouveau vide");
                Check.True(!st.TryRename("Un", "plat", out err), "nouveau fourni");
                Check.True(!st.TryRename("Un", "deux", out err), "nouveau pris");
                Check.True(st.TryRename("Un", "UN", out err), "changement de casse : " + err);
                Check.True(st.Find("UN") != null && st.Find("UN").Name == "UN", "casse changée");
                Check.Equal<int>(CountPersonal(st), 2, "deux personnels");
                Check.True(!st.TryDelete("Teams", out err), "suppression fourni refusée");
                Check.True(!st.TryDelete("Absent", out err), "suppression absent refusée");
            }
            finally { Cleanup(dir); }
        }

        public static void UnreadableAndNamelessFiles()
        {
            string dir = NewDir();
            try
            {
                PresetStore st = new PresetStore(dir);
                string pdir = Path.Combine(dir, "presets");
                Directory.CreateDirectory(pdir);
                File.WriteAllText(Path.Combine(pdir, "Sans nom.ini"), "volume=3\n");
                string locked = Path.Combine(pdir, "Verrou.ini");
                File.WriteAllText(locked, "name=Verrou\n");
                List<Preset> all;
                FileStream fs = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
                try
                {
                    all = st.All();
                }
                finally { fs.Dispose(); }
                Check.Equal<int>(all.Count, 5, "4 + 1 (le fichier verrouillé est ignoré)");
                Check.Equal<string>(all[4].Name, "Sans nom", "nom du fichier");
                Check.Near(all[4].Chain.VolumeDb, 3, 0, "volume");
            }
            finally { Cleanup(dir); }
        }
    }
}
