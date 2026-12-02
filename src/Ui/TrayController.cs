using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AudioProtheses.Audio;
using AudioProtheses.Settings;

namespace AudioProtheses.Ui
{
    /// <summary>Icône près de l'horloge : couleur selon l'état, menu, bulles d'information.</summary>
    public sealed class TrayController : IDisposable
    {
        private const int MaxTipLength = 63;      // limite de NotifyIcon.Text
        private const int MaxBalloonLength = 200;
        private const int VolumeCheckMs = 1000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr handle);

        private readonly MainForm form;
        private readonly IEngine engine;
        private readonly PresetStore presets;
        private readonly Action quit;
        private readonly NotifyIcon icon = new NotifyIcon();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolStripMenuItem itemOpen;
        private readonly ToolStripMenuItem itemPause;
        private readonly ToolStripMenuItem itemBypass;
        private readonly ToolStripMenuItem itemSystemSounds;
        private readonly ToolStripMenuItem itemPresets;
        private readonly ToolStripMenuItem itemQuit;
        private readonly Dictionary<EngineState, Icon> icons = new Dictionary<EngineState, Icon>();
        private readonly List<IntPtr> handles = new List<IntPtr>();
        private readonly EventHandler stateHandler;
        private EngineState lastState;
        private bool hadProblem;
        private bool volumeWarned;               // la sortie est coupée ou à 0 dans Windows (dernière vérification)
        private readonly Timer volumeTimer = new Timer();   // actif même fenêtre cachée
        private bool disposed;

        public TrayController(MainForm form, IEngine engine, PresetStore presets, Action quit)
        {
            if (form == null) throw new ArgumentNullException("form");
            if (engine == null) throw new ArgumentNullException("engine");
            if (presets == null) throw new ArgumentNullException("presets");
            if (quit == null) throw new ArgumentNullException("quit");
            this.form = form;
            this.engine = engine;
            this.presets = presets;
            this.quit = quit;

            itemOpen = new ToolStripMenuItem("Ouvrir");
            itemOpen.Click += delegate(object s, EventArgs e) { ShowMainWindow(); };
            itemPause = new ToolStripMenuItem(PauseMenuText(false));
            itemPause.Click += delegate(object s, EventArgs e) { form.ToggleOutputPause(); };
            itemBypass = new ToolStripMenuItem("Son brut (sans traitement)");
            itemBypass.CheckOnClick = false;
            itemBypass.Click += delegate(object s, EventArgs e) { form.ToggleBypass(); };
            itemSystemSounds = MakeSystemSoundsItem(form);
            itemPresets = new ToolStripMenuItem("Préréglages");
            itemQuit = new ToolStripMenuItem("Quitter");
            // Différé : « Quitter » dispose le menu, ce qui ne doit pas se faire pendant le clic de l'un de ses éléments.
            itemQuit.Click += delegate(object s, EventArgs e) { form.BeginInvoke(new MethodInvoker(this.quit)); };
            menu.Items.Add(itemOpen);
            menu.Items.Add(itemPause);
            menu.Items.Add(itemBypass);
            menu.Items.Add(itemSystemSounds);
            menu.Items.Add(itemPresets);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(itemQuit);
            menu.Opening += OnMenuOpening;

            lastState = engine.State;
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate(object s, EventArgs e) { ShowMainWindow(); };
            icon.BalloonTipClicked += delegate(object s, EventArgs e) { ShowMainWindow(); };
            ApplyState();
            icon.Visible = true;

            stateHandler = new EventHandler(OnEngineStateChanged);
            engine.StateChanged += stateHandler;

            volumeTimer.Interval = VolumeCheckMs;
            volumeTimer.Tick += delegate(object s, EventArgs e) { CheckOutputVolume(); };
            volumeTimer.Start();
        }

        /// <summary>
        /// Une coupure de la sortie n'est pas un changement d'état et le minuteur de la fenêtre dort quand elle est cachée :
        /// l'icône surveille elle-même. Renvoie le texte de la bulle quand l'avertissement APPARAÎT (une fois par passage), sinon null.
        /// « warned » mémorise l'état précédent (fonction pure, testable).
        /// </summary>
        /// L'alerte ne se réarme que si la sortie a été VUE non coupée : ni la veille, ni la pause, ni un volume
        /// inconnu (rendu fermé ou pas encore lu) ne la réarment. L'attente des prothèses, l'arrêt et l'erreur, si.
        internal static string VolumeAlertStep(EngineState state, EngineStats st, ref bool warned)
        {
            if (state == EngineState.Running)
            {
                if (st == null || !st.OutputVolumeKnown) return null;
                string warning = MainForm.OutputVolumeWarning(true, st.OutputMuted, st.OutputVolume);
                bool fire = warning != null && !warned;
                warned = warning != null;
                return fire ? warning : null;
            }
            if (state == EngineState.WaitingForDevice || state == EngineState.Stopped || state == EngineState.Error)
                warned = false;
            return null;
        }

        internal static string PauseMenuText(bool paused)
        {
            return paused ? "Réactiver les prothèses" : "Mettre les prothèses en pause";
        }

        /// <summary>Case du menu « Sons de Windows dans les prothèses » : cochée = entendus ; un clic bascule le réglage persistant.</summary>
        internal static ToolStripMenuItem MakeSystemSoundsItem(MainForm form)
        {
            ToolStripMenuItem it = new ToolStripMenuItem("Sons de Windows dans les prothèses");
            it.CheckOnClick = false;
            it.ToolTipText = "Bips et notifications de Windows. Décoché : rien n'est envoyé aux prothèses pendant ces sons (ils restent sur les haut-parleurs).";
            it.Click += delegate(object s, EventArgs e) { form.ToggleSystemSounds(); };
            return it;
        }

        internal static void RefreshSystemSoundsItem(ToolStripMenuItem it, MainForm form)
        {
            it.Checked = form.SystemSoundsToAids;
        }

        /// <summary>États qui méritent une bulle ; la pause et la veille sont voulues, pas des alertes.</summary>
        internal static bool IsProblem(EngineState s)
        {
            return s == EngineState.WaitingForDevice || s == EngineState.LoopPrevented || s == EngineState.Error;
        }

        internal void CheckOutputVolume()
        {
            if (disposed || form.IsDisposed) return;
            EngineStats st = null;
            try { st = engine.GetStats(); }
            catch (Exception) { st = null; }
            bool before = volumeWarned;
            string text = VolumeAlertStep(engine.State, st, ref volumeWarned);
            if (volumeWarned != before) ApplyState();
            if (text != null) Balloon(text, ToolTipIcon.Warning);
        }

        /// <summary>Affiche la fenêtre et la met au premier plan (à appeler sur le fil de l'interface).</summary>
        public void ShowMainWindow()
        {
            if (form.IsDisposed) return;
            if (!form.Visible) form.Show();
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            // Windows refuse parfois le premier plan à un processus en arrière-plan : le passage par TopMost le force.
            form.TopMost = true;
            form.TopMost = false;
            form.Activate();
            form.BringToFront();
        }

        // ------------------------------------------------------------------ état

        private void OnEngineStateChanged(object sender, EventArgs e)
        {
            // Levé sur le fil audio : jamais Invoke, jamais de contrôle touché ici.
            if (disposed || form.IsDisposed || !form.IsHandleCreated) return;
            try { form.BeginInvoke(new MethodInvoker(OnStateOnUiThread)); }
            catch (InvalidOperationException) { }   // inclut ObjectDisposedException
        }

        private void OnStateOnUiThread()
        {
            if (disposed || form.IsDisposed) return;
            EngineState now = engine.State;
            string msg = engine.StatusMessage ?? "";
            EngineState before = lastState;
            lastState = now;
            ApplyState();

            bool problem = IsProblem(now);
            if (problem && now != before)
            {
                hadProblem = true;
                Balloon(msg, now == EngineState.Error ? ToolTipIcon.Error : ToolTipIcon.Warning);
            }
            else if (now == EngineState.Running && hadProblem)
            {
                hadProblem = false;
                Balloon(msg.Length > 0 ? msg : "Le son est de nouveau envoyé aux prothèses.", ToolTipIcon.Info);
            }
            else if (now == EngineState.Running || now == EngineState.Stopped || now == EngineState.Paused)
            {
                hadProblem = false;
            }
        }

        private void Balloon(string text, ToolTipIcon kind)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length > MaxBalloonLength) text = text.Substring(0, MaxBalloonLength - 1) + "…";
            try { icon.ShowBalloonTip(5000, "AudioProtheses", text, kind); }
            catch (Exception) { }   // une bulle manquée ne doit rien casser
        }

        private void ApplyState()
        {
            EngineState s = engine.State;
            icon.Icon = IconFor(s);
            icon.Text = TipFor(s, engine.StatusMessage, volumeWarned);
        }

        /// <summary>L'infobulle ne parle de « sortie coupée » que pendant l'envoi : en veille ou en pause, elle dit l'état.</summary>
        internal static string TipFor(EngineState state, string message, bool volumeWarned)
        {
            return TipText(state, message, volumeWarned && state == EngineState.Running);
        }

        internal static string TipText(EngineState state, string message)
        {
            return TipText(state, message, false);
        }

        internal static string TipText(EngineState state, string message, bool outputMuted)
        {
            if (outputMuted) message = "Sortie coupée dans Windows";
            string t = "AudioProtheses — " + (string.IsNullOrEmpty(message) ? state.ToString() : message);
            return t.Length > MaxTipLength ? t.Substring(0, MaxTipLength) : t;
        }

        // ------------------------------------------------------------------ icônes

        private Icon IconFor(EngineState s)
        {
            Icon ic;
            if (icons.TryGetValue(s, out ic)) return ic;
            using (Bitmap bmp = new Bitmap(16, 16))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush b = new SolidBrush(Theme.ForState(s))) g.FillEllipse(b, 1, 1, 13, 13);
                    using (Pen p = new Pen(Color.FromArgb(0x1E, 0x1F, 0x24), 1f)) g.DrawEllipse(p, 1, 1, 13, 13);
                }
                IntPtr h = bmp.GetHicon();
                handles.Add(h);
                ic = Icon.FromHandle(h);
            }
            icons[s] = ic;
            return ic;
        }

        // ------------------------------------------------------------------ menu

        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            itemPause.Text = PauseMenuText(engine.OutputPaused);
            itemBypass.Checked = engine.Bypass;
            RefreshSystemSoundsItem(itemSystemSounds, form);
            itemPresets.DropDownItems.Clear();
            string current = form.CurrentPresetName;
            foreach (Preset p in presets.All())
            {
                string name = p.Name;
                ToolStripMenuItem it = new ToolStripMenuItem(name);
                it.Checked = string.Equals(name, current, StringComparison.OrdinalIgnoreCase);
                it.Click += delegate(object s, EventArgs ev) { form.SelectPreset(name); };
                itemPresets.DropDownItems.Add(it);
            }
        }

        // ------------------------------------------------------------------ fin

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { engine.StateChanged -= stateHandler; }
            catch (Exception) { }
            volumeTimer.Stop();
            volumeTimer.Dispose();
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
            icons.Clear();
            foreach (IntPtr h in handles) DestroyIcon(h);
            handles.Clear();
        }
    }
}
