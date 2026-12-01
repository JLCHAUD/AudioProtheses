using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AudioProtheses.Dsp;

namespace AudioProtheses.Settings
{
    /// <summary>Fichiers texte « clé=valeur », UTF-8 sans BOM, une ligne par réglage.</summary>
    public static class IniFile
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static Dictionary<string, string> Parse(string text)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (text == null) return d;
            string[] lines = text.Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.Trim().Length == 0) continue;
                if (line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                if (key.Length == 0) continue;
                d[key] = line.Substring(eq + 1);
            }
            return d;
        }

        public static string Format(IDictionary<string, string> d)
        {
            List<string> keys = new List<string>(d.Keys);
            keys.Sort(StringComparer.Ordinal);
            StringBuilder sb = new StringBuilder();
            foreach (string k in keys)
            {
                string v = d[k] ?? "";
                v = v.Replace("\r", " ").Replace("\n", " ");
                sb.Append(k).Append('=').Append(v).Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>Fichier absent ou illisible : dictionnaire vide.</summary>
        public static Dictionary<string, string> Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return Parse(null);
                return Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception)
            {
                return Parse(null);
            }
        }

        /// <summary>Écrit path.tmp puis remplace le fichier. Une IOException de remplacement remonte à l'appelant.</summary>
        public static void SaveAtomic(string path, IDictionary<string, string> d)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Format(d), Utf8NoBom);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }

    /// <summary>Lecture et écriture d'un ChainSettings sous les clés eq.gains, pregain, volume, comp.* (partagé par AppSettings et les préréglages).</summary>
    internal static class ChainIni
    {
        public static string Num(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        public static string Bool(bool v)
        {
            return v ? "true" : "false";
        }

        public static void Write(ChainSettings chain, IDictionary<string, string> d)
        {
            ChainSettings c = chain != null ? chain.Clone() : ChainSettings.Default();
            c.Clamp();
            string[] g = new string[c.EqGainsDb.Length];
            for (int i = 0; i < g.Length; i++) g[i] = Num(c.EqGainsDb[i]);
            d["eq.gains"] = string.Join(";", g);
            d["pregain"] = Num(c.PreGainDb);
            d["volume"] = Num(c.VolumeDb);
            d["comp.enabled"] = Bool(c.Compressor.Enabled);
            d["comp.threshold"] = Num(c.Compressor.ThresholdDb);
            d["comp.ratio"] = Num(c.Compressor.Ratio);
            d["comp.attack"] = Num(c.Compressor.AttackMs);
            d["comp.release"] = Num(c.Compressor.ReleaseMs);
            d["comp.knee"] = Num(c.Compressor.KneeDb);
            d["comp.makeup"] = Num(c.Compressor.MakeupDb);
        }

        public static ChainSettings Read(IDictionary<string, string> d)
        {
            ChainSettings c = ChainSettings.Default();
            c.EqGainsDb = ReadGains(Get(d, "eq.gains"));
            c.PreGainDb = ReadDouble(Get(d, "pregain"), c.PreGainDb);
            c.VolumeDb = ReadDouble(Get(d, "volume"), c.VolumeDb);
            CompressorSettings k = c.Compressor;
            k.Enabled = ReadBool(Get(d, "comp.enabled"), k.Enabled);
            k.ThresholdDb = ReadDouble(Get(d, "comp.threshold"), k.ThresholdDb);
            k.Ratio = ReadDouble(Get(d, "comp.ratio"), k.Ratio);
            k.AttackMs = ReadDouble(Get(d, "comp.attack"), k.AttackMs);
            k.ReleaseMs = ReadDouble(Get(d, "comp.release"), k.ReleaseMs);
            k.KneeDb = ReadDouble(Get(d, "comp.knee"), k.KneeDb);
            k.MakeupDb = ReadDouble(Get(d, "comp.makeup"), k.MakeupDb);
            c.Clamp();
            return c;
        }

        public static string Get(IDictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        public static bool TryDouble(string s, out double v)
        {
            v = 0;
            if (s == null) return false;
            if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static double ReadDouble(string s, double def)
        {
            double v;
            return TryDouble(s, out v) ? v : def;
        }

        public static bool ReadBool(string s, bool def)
        {
            if (s == null) return def;
            string t = s.Trim();
            if (t == "true") return true;
            if (t == "false") return false;
            return def;
        }

        public static double[] ReadGains(string s)
        {
            double[] g = new double[GraphicEq.BandCount];
            if (s == null) return g;
            string[] parts = s.Split(';');
            if (parts.Length != GraphicEq.BandCount) return g;
            double[] tmp = new double[GraphicEq.BandCount];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!TryDouble(parts[i], out tmp[i])) return g;
            }
            return tmp;
        }
    }
}
