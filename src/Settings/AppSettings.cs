using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AudioProtheses.Dsp;

namespace AudioProtheses.Settings
{
    /// <summary>Réglages de l'application, dans settings.ini.</summary>
    public sealed class AppSettings
    {
        public string OutputDeviceId = "";
        public string OutputDeviceName = "";
        public string CurrentPreset = "Plat";
        public bool PresetModified;
        public ChainSettings Chain = ChainSettings.Default();
        public bool TenBandView;
        public int WindowX = -1, WindowY = -1, WindowW = -1, WindowH = -1;
        public bool AutoStart;
        public bool AutoRestoreDefault = true;
        public string RestoreCandidateId = "";
        // Veille : libérer la sortie des prothèses après IdleCutSeconds sans son (la pause manuelle, elle, n'est pas mémorisée).
        public bool IdleCut = true;
        public int IdleCutSeconds = AudioProtheses.Audio.SilenceGate.DefaultHoldSeconds;
        // « Sons de Windows dans les prothèses » : faux = l'envoi est coupé pendant les bips et notifications de Windows.
        public bool SystemSoundsToAids = true;

        public static string DefaultDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioProtheses");
        }

        private static string FilePath(string dir)
        {
            return Path.Combine(dir, "settings.ini");
        }

        public static AppSettings Load(string dir)
        {
            Dictionary<string, string> d = IniFile.Load(FilePath(dir));
            AppSettings s = new AppSettings();
            s.OutputDeviceId = Str(d, "output.id", s.OutputDeviceId);
            s.OutputDeviceName = Str(d, "output.name", s.OutputDeviceName);
            s.CurrentPreset = Str(d, "preset", s.CurrentPreset);
            s.PresetModified = ChainIni.ReadBool(ChainIni.Get(d, "preset.modified"), s.PresetModified);
            s.Chain = ChainIni.Read(d);
            s.TenBandView = ChainIni.ReadBool(ChainIni.Get(d, "view.tenband"), s.TenBandView);
            s.AutoStart = ChainIni.ReadBool(ChainIni.Get(d, "autostart"), s.AutoStart);
            s.AutoRestoreDefault = ChainIni.ReadBool(ChainIni.Get(d, "autorestore"), s.AutoRestoreDefault);
            s.RestoreCandidateId = Str(d, "restore.candidate", s.RestoreCandidateId);
            s.IdleCut = ChainIni.ReadBool(ChainIni.Get(d, "idlecut"), s.IdleCut);
            int secs;
            string sv = ChainIni.Get(d, "idlecut.seconds");
            if (sv != null && int.TryParse(sv.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out secs))
                s.IdleCutSeconds = AudioProtheses.Audio.SilenceGate.ClampHoldSeconds(secs);
            s.SystemSoundsToAids = ChainIni.ReadBool(ChainIni.Get(d, "systemsounds"), s.SystemSoundsToAids);
            ReadWindow(ChainIni.Get(d, "window"), s);
            return s;
        }

        public void Save(string dir)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            d["output.id"] = OutputDeviceId ?? "";
            d["output.name"] = OutputDeviceName ?? "";
            d["preset"] = CurrentPreset ?? "Plat";
            d["preset.modified"] = ChainIni.Bool(PresetModified);
            ChainIni.Write(Chain, d);
            d["view.tenband"] = ChainIni.Bool(TenBandView);
            d["window"] = string.Join(";", new string[] {
                WindowX.ToString(CultureInfo.InvariantCulture), WindowY.ToString(CultureInfo.InvariantCulture),
                WindowW.ToString(CultureInfo.InvariantCulture), WindowH.ToString(CultureInfo.InvariantCulture) });
            d["autostart"] = ChainIni.Bool(AutoStart);
            d["autorestore"] = ChainIni.Bool(AutoRestoreDefault);
            d["restore.candidate"] = RestoreCandidateId ?? "";
            d["idlecut"] = ChainIni.Bool(IdleCut);
            d["idlecut.seconds"] = AudioProtheses.Audio.SilenceGate.ClampHoldSeconds(IdleCutSeconds).ToString(CultureInfo.InvariantCulture);
            d["systemsounds"] = ChainIni.Bool(SystemSoundsToAids);
            IniFile.SaveAtomic(FilePath(dir), d);
        }

        private static string Str(Dictionary<string, string> d, string key, string def)
        {
            string v = ChainIni.Get(d, key);
            return v == null ? def : v;
        }

        private static void ReadWindow(string text, AppSettings s)
        {
            s.WindowX = s.WindowY = s.WindowW = s.WindowH = -1;
            if (text == null) return;
            string[] parts = text.Split(';');
            if (parts.Length != 4) return;
            int[] v = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return;
            }
            s.WindowX = v[0]; s.WindowY = v[1]; s.WindowW = v[2]; s.WindowH = v[3];
        }
    }
}
