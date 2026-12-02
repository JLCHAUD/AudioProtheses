using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using AudioProtheses.Audio;
using AudioProtheses.Dsp;
using AudioProtheses.Settings;

namespace AudioProtheses.Ui
{
    /// <summary>Moteur factice sans aucun accès audio : bruit rose, état Running, mesures qui bougent un peu.</summary>
    internal sealed class PreviewEngine : IEngine
    {
        private readonly Random rnd = new Random(12345);
        private long calls;
        private double b0, b1, b2, lp;
        private bool bypass;
        private bool paused;

        // Pour la vérification visuelle : simuler une sortie coupée dans Windows.
        internal bool SimulateMuted;

        public void Start() { }
        public void Stop() { }
        public void SetOutputDevice(string id) { }
        public void SetAutoRestore(bool on, string restoreCandidateId) { }
        public void ApplySettings(ChainSettings s) { }

        public bool Bypass
        {
            get { return bypass; }
            set { bypass = value; }
        }

        public bool OutputPaused
        {
            get { return paused; }
            set { paused = value; }
        }

        public void SetIdleCut(bool on, int holdSeconds) { }

        public bool SystemSoundsToAids { get; set; }

        public EngineState State { get { return paused ? EngineState.Paused : EngineState.Running; } }
        public string StatusMessage { get { return paused ? AudioEngine.MsgPaused : "Actif"; } }

        public event EventHandler StateChanged
        {
            add { }
            remove { }
        }

        public string RestoreCandidateId { get { return ""; } }

        public EngineStats GetStats()
        {
            // Temps simulé : un appel par tour de minuterie (40 ms), pour que l'aperçu PNG ait un historique qui bouge.
            double t = ++calls * 0.04;
            EngineStats s = new EngineStats();
            s.InPeakDb = -22 + 8 * Math.Sin(t * 2.1) + rnd.NextDouble() * 2;
            s.OutPeakDb = s.InPeakDb + 3;
            s.CompressorInputDb = s.InPeakDb + 4;   // égaliseur et pré-gain avant le compresseur
            s.CompressorReductionDb = -Math.Max(0, 4 + 3 * Math.Sin(t * 1.3));
            s.LimiterReductionDb = 0;
            s.LimiterWorkingHard = false;
            s.SampleRate = 48000;
            s.Channels = 2;
            s.Format = "48000 Hz, 2 canaux, float 32";
            s.CapturedFrames = (long)(t * 48000);
            s.SilenceFills = 0;
            s.Drops = 0;
            s.LatencyMs = 31.5;
            s.OutputIsHandsFree = false;
            s.OutputVolumeKnown = true;
            s.OutputMuted = SimulateMuted;
            s.OutputVolume = 1;
            s.RenderOpen = !paused;
            return s;
        }

        public int ReadSpectrumSamples(float[] dest)
        {
            // Bruit rose (filtre de Paul Kellet à 3 pôles), adouci pour ressembler à de la musique.
            for (int i = 0; i < dest.Length; i++)
            {
                double white = rnd.NextDouble() * 2 - 1;
                b0 = 0.99765 * b0 + white * 0.0990460;
                b1 = 0.96300 * b1 + white * 0.2965164;
                b2 = 0.57000 * b2 + white * 1.0526913;
                double pink = (b0 + b1 + b2 + white * 0.1848) * 0.11;
                lp = lp * 0.55 + pink * 0.45;
                dest[i] = (float)lp;
            }
            return dest.Length;
        }
    }

    /// <summary>Ouvre la vraie fenêtre principale avec un moteur factice, pour la vérification visuelle.</summary>
    public static class Preview
    {
        private static List<OutputDevice> FakeOutputs()
        {
            List<OutputDevice> l = new List<OutputDevice>();
            OutputDevice pc = new OutputDevice();
            pc.Id = "preview-pc"; pc.Name = "Haut-parleurs (Realtek Audio)"; pc.IsDefault = true;
            OutputDevice aids = new OutputDevice();
            aids.Id = "preview-aids"; aids.Name = "Prothèses (Phonak Audéo)";
            OutputDevice usb = new OutputDevice();
            usb.Id = "preview-usb"; usb.Name = "Casque (USB)";
            l.Add(pc); l.Add(aids); l.Add(usb);
            return l;
        }

        private static string NewTempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "AudioProtheses-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        private static void DeleteQuietly(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static MainForm Build(string dir, bool tenBands, bool muted)
        {
            AppSettings s = new AppSettings();
            s.OutputDeviceId = "preview-aids";
            s.OutputDeviceName = "Prothèses (Phonak Audéo)";
            s.TenBandView = tenBands;
            s.CurrentPreset = "Graves +";
            s.Chain = new PresetStore(dir).Find("Graves +").Chain.Clone();
            s.PresetModified = true;
            PreviewEngine engine = new PreviewEngine();
            engine.SimulateMuted = muted;
            return new MainForm(engine, s, new PresetStore(dir), dir, FakeOutputs);
        }

        /// <summary>Appelle exit dès que la fenêtre devient invisible (testable sans boucle de messages).</summary>
        internal static void ExitWhenHidden(Form f, Action exit)
        {
            f.VisibleChanged += delegate(object s, EventArgs e) { if (!f.Visible) exit(); };
        }

        public static void Show()
        {
            string dir = NewTempDir();
            try
            {
                Application.EnableVisualStyles();
                using (MainForm f = Build(dir, false, false))
                {
                    f.StartPosition = FormStartPosition.CenterScreen;
                    // La croix cache la fenêtre au lieu de la fermer : on quitte la boucle quand elle se cache.
                    ExitWhenHidden(f, delegate { Application.ExitThread(); });
                    Application.Run(f);
                }
            }
            finally
            {
                DeleteQuietly(dir);
            }
        }

        /// <summary>Construit la même fenêtre sans l'afficher, la dimensionne et l'enregistre en PNG.</summary>
        internal static void RenderToPng(string path, int w, int h, bool tenBands)
        {
            RenderToPng(path, w, h, tenBands, false);
        }

        /// <summary>Idem, avec la sortie des prothèses simulée coupée dans Windows (bandeau d'avertissement).</summary>
        internal static void RenderToPng(string path, int w, int h, bool tenBands, bool muted)
        {
            string dir = NewTempDir();
            try
            {
                try { Application.EnableVisualStyles(); }
                catch (InvalidOperationException) { }
                using (MainForm f = Build(dir, tenBands, muted))
                {
                    // Une fenêtre jamais affichée ne dessine pas ses enfants (WM_PRINT) : on l'affiche
                    // totalement transparente, hors de la barre des tâches, le temps de la capture.
                    f.ShowInTaskbar = false;
                    f.Opacity = 0;
                    f.Size = new Size(w, h);
                    f.Show();
                    f.PerformLayout();
                    Application.DoEvents();
                    for (int i = 0; i < 130; i++) f.Tick40();   // 5 s d'historique du compresseur
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        string folder = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                        bmp.Save(path, ImageFormat.Png);
                    }
                    f.Hide();
                }
            }
            finally
            {
                DeleteQuietly(dir);
            }
        }
    }
}
