using System;
using System.Globalization;
using System.IO;
using System.Threading;
using AudioProtheses.Dsp;
using AudioProtheses.Settings;

namespace AudioProtheses.Tests
{
    public static class SettingsTests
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

        private static AppSettings NonDefault()
        {
            AppSettings s = new AppSettings();
            s.OutputDeviceId = "{0.0.0.00000000}.{abc-123}";
            s.OutputDeviceName = "Prothèses de Jean-Luc";
            s.CurrentPreset = "Réunion";
            s.PresetModified = true;
            s.Chain.EqGainsDb[0] = 1.5;
            s.Chain.EqGainsDb[5] = -7.25;
            s.Chain.EqGainsDb[30] = 12.125;
            s.Chain.PreGainDb = -3.5;
            s.Chain.VolumeDb = 4.75;
            s.Chain.Compressor.Enabled = false;
            s.Chain.Compressor.ThresholdDb = -30.5;
            s.Chain.Compressor.Ratio = 4.5;
            s.Chain.Compressor.AttackMs = 7.25;
            s.Chain.Compressor.ReleaseMs = 321.5;
            s.Chain.Compressor.KneeDb = 3.5;
            s.Chain.Compressor.MakeupDb = 2.25;
            s.TenBandView = true;
            s.WindowX = 10; s.WindowY = 20; s.WindowW = 1100; s.WindowH = 680;
            s.AutoStart = true;
            s.AutoRestoreDefault = false;
            s.RestoreCandidateId = "{id-candidat}";
            s.IdleCut = false;
            s.IdleCutSeconds = 7;
            s.SystemSoundsToAids = false;
            return s;
        }

        private static void AssertEqual(AppSettings a, AppSettings b)
        {
            Check.Equal<string>(b.OutputDeviceId, a.OutputDeviceId, "output.id");
            Check.Equal<string>(b.OutputDeviceName, a.OutputDeviceName, "output.name");
            Check.Equal<string>(b.CurrentPreset, a.CurrentPreset, "preset");
            Check.Equal<bool>(b.PresetModified, a.PresetModified, "preset.modified");
            Check.Equal<int>(b.Chain.EqGainsDb.Length, 31, "31 gains");
            for (int i = 0; i < 31; i++) Check.Near(b.Chain.EqGainsDb[i], a.Chain.EqGainsDb[i], 0, "gain " + i);
            Check.Near(b.Chain.PreGainDb, a.Chain.PreGainDb, 0, "pregain");
            Check.Near(b.Chain.VolumeDb, a.Chain.VolumeDb, 0, "volume");
            Check.Equal<bool>(b.Chain.Compressor.Enabled, a.Chain.Compressor.Enabled, "comp.enabled");
            Check.Near(b.Chain.Compressor.ThresholdDb, a.Chain.Compressor.ThresholdDb, 0, "comp.threshold");
            Check.Near(b.Chain.Compressor.Ratio, a.Chain.Compressor.Ratio, 0, "comp.ratio");
            Check.Near(b.Chain.Compressor.AttackMs, a.Chain.Compressor.AttackMs, 0, "comp.attack");
            Check.Near(b.Chain.Compressor.ReleaseMs, a.Chain.Compressor.ReleaseMs, 0, "comp.release");
            Check.Near(b.Chain.Compressor.KneeDb, a.Chain.Compressor.KneeDb, 0, "comp.knee");
            Check.Near(b.Chain.Compressor.MakeupDb, a.Chain.Compressor.MakeupDb, 0, "comp.makeup");
            Check.Equal<bool>(b.TenBandView, a.TenBandView, "view.tenband");
            Check.Equal<int>(b.WindowX, a.WindowX, "window x");
            Check.Equal<int>(b.WindowY, a.WindowY, "window y");
            Check.Equal<int>(b.WindowW, a.WindowW, "window w");
            Check.Equal<int>(b.WindowH, a.WindowH, "window h");
            Check.Equal<bool>(b.AutoStart, a.AutoStart, "autostart");
            Check.Equal<bool>(b.AutoRestoreDefault, a.AutoRestoreDefault, "autorestore");
            Check.Equal<string>(b.RestoreCandidateId, a.RestoreCandidateId, "restore.candidate");
            Check.Equal<bool>(b.IdleCut, a.IdleCut, "idlecut");
            Check.Equal<int>(b.IdleCutSeconds, a.IdleCutSeconds, "idlecut.seconds");
            Check.Equal<bool>(b.SystemSoundsToAids, a.SystemSoundsToAids, "systemsounds");
        }

        public static void RoundTrip()
        {
            string dir = NewDir();
            try
            {
                AppSettings s = NonDefault();
                s.Save(dir);
                AssertEqual(AppSettings.Load(dir), s);
            }
            finally { Cleanup(dir); }
        }

        public static void RoundTripUnderFrenchCulture()
        {
            string dir = NewDir();
            CultureInfo saved = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
                AppSettings s = NonDefault();
                s.Save(dir);
                string text = File.ReadAllText(Path.Combine(dir, "settings.ini"));
                Check.True(text.Contains("1.5"), "contient 1.5");
                Check.True(!text.Contains("1,5"), "ne contient pas 1,5");
                AssertEqual(AppSettings.Load(dir), s);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = saved;
                Cleanup(dir);
            }
        }

        public static void CorruptFileGivesDefaults()
        {
            string dir = NewDir();
            try
            {
                File.WriteAllText(Path.Combine(dir, "settings.ini"),
                    "eq.gains=abc;;\nvolume=xyz\npreset=Teams\nwindow=1;2;3\nautostart=true\npregain=NaN\n");
                AppSettings s = AppSettings.Load(dir);
                Check.Equal<int>(s.Chain.EqGainsDb.Length, 31, "31 gains");
                for (int i = 0; i < 31; i++) Check.Near(s.Chain.EqGainsDb[i], 0, 0, "gain " + i);
                Check.Near(s.Chain.VolumeDb, 0, 0, "volume");
                Check.Near(s.Chain.PreGainDb, 0, 0, "pregain NaN");
                Check.Equal<string>(s.CurrentPreset, "Teams", "preset gardé");
                Check.Equal<bool>(s.AutoStart, true, "autostart gardé");
                Check.Equal<int>(s.WindowX, -1, "window x");
                Check.Equal<int>(s.WindowY, -1, "window y");
                Check.Equal<int>(s.WindowW, -1, "window w");
                Check.Equal<int>(s.WindowH, -1, "window h");
            }
            finally { Cleanup(dir); }
        }

        public static void MissingFileGivesDefaults()
        {
            string dir = NewDir();
            try
            {
                AppSettings s = AppSettings.Load(dir);
                Check.Equal<string>(s.CurrentPreset, "Plat", "preset");
                Check.Equal<bool>(s.AutoRestoreDefault, true, "autorestore");
                Check.Equal<int>(s.WindowW, -1, "window");
                Check.Equal<bool>(s.IdleCut, true, "coupure sans son activée par défaut");
                Check.Equal<int>(s.IdleCutSeconds, 3, "3 s par défaut");
                Check.Equal<bool>(s.SystemSoundsToAids, true, "sons de Windows envoyés par défaut (comportement inchangé)");
            }
            finally { Cleanup(dir); }
        }

        public static void LockedFileGivesDefaults()
        {
            string dir = NewDir();
            try
            {
                string path = Path.Combine(dir, "settings.ini");
                File.WriteAllText(path, "preset=Teams\nautostart=true\n");
                AppSettings s;
                FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                try
                {
                    s = AppSettings.Load(dir);
                }
                finally { fs.Dispose(); }
                Check.Equal<string>(s.CurrentPreset, "Plat", "preset par défaut");
                Check.Equal<bool>(s.AutoStart, false, "autostart par défaut");
                Check.Equal<bool>(s.AutoRestoreDefault, true, "autorestore par défaut");
            }
            finally { Cleanup(dir); }
        }

        public static void NonFiniteGainsGiveZeroGains()
        {
            string dir = NewDir();
            try
            {
                string g = "1";
                for (int i = 1; i < 31; i++) g += ";" + (i == 4 ? "Infinity" : "2");
                File.WriteAllText(Path.Combine(dir, "settings.ini"), "eq.gains=" + g + "\n");
                AppSettings s = AppSettings.Load(dir);
                for (int i = 0; i < 31; i++) Check.Near(s.Chain.EqGainsDb[i], 0, 0, "gain " + i);
            }
            finally { Cleanup(dir); }
        }

        public static void ValuesAreClampedOnLoad()
        {
            string dir = NewDir();
            try
            {
                File.WriteAllText(Path.Combine(dir, "settings.ini"), "volume=99\npregain=-99\n");
                AppSettings s = AppSettings.Load(dir);
                Check.Near(s.Chain.VolumeDb, ChainSettings.MaxVolumeDb, 0, "volume borné");
                Check.Near(s.Chain.PreGainDb, ChainSettings.MinPreGainDb, 0, "pré-gain borné");
            }
            finally { Cleanup(dir); }
        }

        public static void IdleCutSecondsBoundedOnLoad()
        {
            string dir = NewDir();
            try
            {
                File.WriteAllText(Path.Combine(dir, "settings.ini"), "idlecut=false\nidlecut.seconds=0\n");
                AppSettings s = AppSettings.Load(dir);
                Check.Equal<bool>(s.IdleCut, false, "désactivée relue");
                Check.Equal<int>(s.IdleCutSeconds, 1, "minimum 1 s");
                File.WriteAllText(Path.Combine(dir, "settings.ini"), "idlecut.seconds=999\n");
                Check.Equal<int>(AppSettings.Load(dir).IdleCutSeconds, 60, "maximum 60 s");
                File.WriteAllText(Path.Combine(dir, "settings.ini"), "idlecut.seconds=abc\n");
                Check.Equal<int>(AppSettings.Load(dir).IdleCutSeconds, 3, "illisible : 3 s");
                new AppSettings().Save(dir);
                string text = File.ReadAllText(Path.Combine(dir, "settings.ini"));
                Check.True(!text.Contains("pause"), "la pause manuelle n'est pas mémorisée");
            }
            finally { Cleanup(dir); }
        }

        public static void Utf8WithoutBom()
        {
            string dir = NewDir();
            try
            {
                new AppSettings().Save(dir);
                byte[] b = File.ReadAllBytes(Path.Combine(dir, "settings.ini"));
                Check.True(b.Length > 3 && !(b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF), "pas de BOM");
            }
            finally { Cleanup(dir); }
        }
    }
}
