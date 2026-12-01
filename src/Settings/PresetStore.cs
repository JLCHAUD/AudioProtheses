using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AudioProtheses.Dsp;

namespace AudioProtheses.Settings
{
    public sealed class Preset
    {
        public string Name;
        public bool BuiltIn;
        public ChainSettings Chain;
    }

    /// <summary>Préréglages fournis + préréglages personnels (dir\presets\*.ini, clé name = nom affiché).</summary>
    public sealed class PresetStore
    {
        private static readonly string[] Reserved = BuildReserved();

        private sealed class Entry
        {
            public string Path;
            public Preset Preset;
        }

        private readonly string presetsDir;

        public PresetStore(string dir)
        {
            presetsDir = Path.Combine(dir, "presets");
        }

        public List<Preset> All()
        {
            List<Preset> all = BuiltIns();
            List<Entry> personal = ListPersonal();
            personal.Sort(delegate(Entry a, Entry b)
            {
                int c = string.Compare(a.Preset.Name, b.Preset.Name, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(a.Preset.Name, b.Preset.Name);
            });
            foreach (Entry e in personal) all.Add(e.Preset);
            return all;
        }

        public Preset Find(string name)
        {
            if (name == null) return null;
            string n = name.Trim();
            foreach (Preset p in All())
                if (string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public bool TrySave(Preset p, out string error)
        {
            error = null;
            if (p == null) { error = "Aucun préréglage à enregistrer."; return false; }
            string name = (p.Name ?? "").Trim();
            if (name.Length == 0) { error = "Le nom du préréglage ne peut pas être vide."; return false; }
            if (p.BuiltIn || IsBuiltInName(name))
            {
                error = "« " + name + " » est un préréglage fourni : choisissez un autre nom.";
                return false;
            }
            try
            {
                string path = Path.Combine(presetsDir, FileNameFor(name));
                if (File.Exists(path))
                {
                    string existing = ReadName(path);
                    if (existing == null || !string.Equals(existing, name, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "Le nom « " + name + " » donne le même fichier que le préréglage « " + (existing ?? "(illisible)") + " » : choisissez un autre nom.";
                        return false;
                    }
                }
                WriteFile(path, name, p.Chain);
                return true;
            }
            catch (Exception ex)
            {
                error = "Impossible d'enregistrer le préréglage : " + ex.Message;
                return false;
            }
        }

        public bool TryRename(string oldName, string newName, out string error)
        {
            error = null;
            string o = (oldName ?? "").Trim();
            string n = (newName ?? "").Trim();
            if (IsBuiltInName(o)) { error = "Un préréglage fourni ne peut pas être renommé."; return false; }
            if (n.Length == 0) { error = "Le nouveau nom ne peut pas être vide."; return false; }
            if (IsBuiltInName(n)) { error = "« " + n + " » est un nom de préréglage fourni : choisissez un autre nom."; return false; }
            try
            {
                Entry old = FindEntry(o);
                if (old == null) { error = "Le préréglage « " + o + " » est introuvable."; return false; }
                Entry clash = FindEntry(n);
                if (clash != null && !SamePath(clash.Path, old.Path))
                {
                    error = "Un préréglage nommé « " + n + " » existe déjà.";
                    return false;
                }
                string newPath = Path.Combine(presetsDir, FileNameFor(n));
                bool samePath = SamePath(newPath, old.Path);
                if (!samePath && File.Exists(newPath))
                {
                    error = "Le nom « " + n + " » donne le même fichier qu'un autre préréglage : choisissez un autre nom.";
                    return false;
                }
                WriteFile(newPath, n, old.Preset.Chain);
                if (!samePath) File.Delete(old.Path);
                return true;
            }
            catch (Exception ex)
            {
                error = "Impossible de renommer le préréglage : " + ex.Message;
                return false;
            }
        }

        public bool TryDelete(string name, out string error)
        {
            error = null;
            string n = (name ?? "").Trim();
            if (IsBuiltInName(n)) { error = "Un préréglage fourni ne peut pas être supprimé."; return false; }
            try
            {
                Entry e = FindEntry(n);
                if (e == null) { error = "Le préréglage « " + n + " » est introuvable."; return false; }
                File.Delete(e.Path);
                return true;
            }
            catch (Exception ex)
            {
                error = "Impossible de supprimer le préréglage : " + ex.Message;
                return false;
            }
        }

        public static string FileNameFor(string name)
        {
            string stem = name ?? "";
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(stem.Length);
            foreach (char c in stem) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            stem = sb.ToString();
            if (stem.Length == 0) stem = "_";
            int dot = stem.IndexOf('.');
            string head = (dot >= 0 ? stem.Substring(0, dot) : stem).TrimEnd(' ');
            foreach (string r in Reserved)
            {
                if (string.Equals(head, r, StringComparison.OrdinalIgnoreCase))
                {
                    stem = "_" + stem;
                    break;
                }
            }
            return stem + ".ini";
        }

        public static List<Preset> BuiltIns()
        {
            List<Preset> list = new List<Preset>();

            Preset plat = New("Plat");
            list.Add(plat);

            Preset graves = New("Graves +");
            Fill(graves, 0, 6, 6);
            Fill(graves, 7, 8, 8);
            Fill(graves, 9, 9, 6);
            Fill(graves, 10, 10, 4);
            Fill(graves, 11, 11, 2);
            list.Add(graves);

            Preset voix = New("Voix claire");
            Fill(voix, 8, 10, 2);
            Fill(voix, 17, 19, 3);
            Fill(voix, 20, 23, 5);
            Fill(voix, 24, 24, 3);
            list.Add(voix);

            Preset teams = New("Teams");
            Fill(teams, 0, 5, -15);
            Fill(teams, 6, 6, -8);
            Fill(teams, 7, 7, -3);
            Fill(teams, 17, 23, 3);
            CompressorSettings c = teams.Chain.Compressor;
            c.ThresholdDb = -30;
            c.Ratio = 3;
            c.AttackMs = 5;
            c.ReleaseMs = 200;
            c.KneeDb = 6;
            c.MakeupDb = 6;
            list.Add(teams);

            return list;
        }

        private static Preset New(string name)
        {
            Preset p = new Preset();
            p.Name = name;
            p.BuiltIn = true;
            p.Chain = ChainSettings.Default();
            return p;
        }

        private static void Fill(Preset p, int from, int to, double db)
        {
            for (int i = from; i <= to; i++) p.Chain.EqGainsDb[i] = db;
        }

        private static string[] BuildReserved()
        {
            List<string> r = new List<string>(new string[] { "CON", "PRN", "AUX", "NUL" });
            for (int i = 1; i <= 9; i++)
            {
                r.Add("COM" + i);
                r.Add("LPT" + i);
            }
            return r.ToArray();
        }

        private static bool IsBuiltInName(string name)
        {
            foreach (Preset b in BuiltIns())
                if (string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }

        private static string ReadName(string path)
        {
            try
            {
                Dictionary<string, string> d = IniFile.Parse(File.ReadAllText(path, Encoding.UTF8));
                return NameOf(d, path);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string NameOf(Dictionary<string, string> d, string path)
        {
            string n = ChainIni.Get(d, "name");
            if (n != null && n.Trim().Length > 0) return n.Trim();
            return Path.GetFileNameWithoutExtension(path);
        }

        private static void WriteFile(string path, string name, ChainSettings chain)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            d["name"] = name;
            ChainIni.Write(chain, d);
            IniFile.SaveAtomic(path, d);
        }

        private Entry FindEntry(string name)
        {
            foreach (Entry e in ListPersonal())
                if (string.Equals(e.Preset.Name, name, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        /// <summary>Préréglages personnels lisibles. Fichier illisible ignoré ; nom déjà pris (fourni ou autre fichier) ignoré.</summary>
        private List<Entry> ListPersonal()
        {
            List<Entry> list = new List<Entry>();
            if (!Directory.Exists(presetsDir)) return list;
            string[] files;
            try { files = Directory.GetFiles(presetsDir, "*.ini"); }
            catch (Exception) { return list; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                if (!f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    Dictionary<string, string> d = IniFile.Parse(File.ReadAllText(f, Encoding.UTF8));
                    string name = NameOf(d, f);
                    if (IsBuiltInName(name)) continue;
                    bool dup = false;
                    foreach (Entry e in list)
                        if (string.Equals(e.Preset.Name, name, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (dup) continue;
                    Preset p = new Preset();
                    p.Name = name;
                    p.BuiltIn = false;
                    p.Chain = ChainIni.Read(d);
                    Entry entry = new Entry();
                    entry.Path = f;
                    entry.Preset = p;
                    list.Add(entry);
                }
                catch (Exception)
                {
                }
            }
            return list;
        }
    }
}
