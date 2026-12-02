using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using AudioProtheses.Audio;
using AudioProtheses.Dsp;
using AudioProtheses.Settings;

namespace AudioProtheses.Ui
{
    /// <summary>Bouton dessiné à la main (thème sombre, texte grisé lisible quand il est désactivé).</summary>
    internal sealed class DarkButton : Button
    {
        public static readonly Color Face = Color.FromArgb(0x34, 0x37, 0x3F);
        public static readonly Color FaceHot = Color.FromArgb(0x45, 0x49, 0x53);
        public static readonly Color FaceDisabled = Color.FromArgb(0x2A, 0x2C, 0x32);
        public static readonly Color TextDisabled = Color.FromArgb(0x84, 0x89, 0x90);
        public static readonly Color TextOn = Color.FromArgb(0x0B, 0x1F, 0x2A);

        private bool hot;
        private bool down;
        private bool on;

        public DarkButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Font;
            ForeColor = Theme.Text;
            BackColor = Face;
            UseMnemonic = false;
            Size = new Size(100, 32);
        }

        /// <summary>État « enfoncé » d'une bascule (fond d'accent).</summary>
        public bool On
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        public static DarkButton Make(string text, int width, EventHandler click)
        {
            DarkButton b = new DarkButton();
            b.Text = text;
            b.Size = new Size(width, 32);
            if (click != null) b.Click += click;
            return b;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = !Enabled ? FaceDisabled : on ? Theme.Accent : down ? Theme.Grid : hot ? FaceHot : Face;
            Color text = !Enabled ? TextDisabled : on ? TextOn : Theme.Text;
            Color border = (Focused && Enabled) ? Theme.Accent : Theme.Grid;
            using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
            using (Pen p = new Pen(border, 1f)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            UiUtil.DrawText(g, Text, Font, text, new Rectangle(4, 0, Math.Max(0, ClientSize.Width - 8), ClientSize.Height),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Ligne d'état : point coloré, message du moteur, nom de la sortie.</summary>
    internal sealed class StatusLine : Control
    {
        private Color dot = Theme.Muted;
        private string message = "";
        private string output = "";

        public StatusLine()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Theme.Font;
        }

        public void SetStatus(Color dotColor, string msg, string outputName)
        {
            msg = msg ?? "";
            outputName = outputName ?? "";
            if (dot == dotColor && message == msg && output == outputName) return;
            dot = dotColor; message = msg; output = outputName;
            Invalidate();
        }

        public string Message { get { return message; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Background);
            int w = ClientSize.Width, h = ClientSize.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, 2, (h - 14) / 2, 14, 14);
            int x = 26;
            int right = w;
            if (output.Length > 0)
            {
                string t = "→ " + output;
                int tw = TextRenderer.MeasureText(t, Theme.Font, new Size(int.MaxValue, h),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 2;
                tw = Math.Min(tw, Math.Max(0, (w - x) * 2 / 5));
                UiUtil.DrawText(g, t, Theme.Font, Theme.Muted, new Rectangle(w - tw, 0, tw, h),
                    TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
                right = w - tw - 14;
            }
            UiUtil.DrawText(g, message, Theme.Font, Theme.Text, new Rectangle(x, 0, Math.Max(0, right - x), h),
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Petite boîte modale pour saisir un nom (thème sombre).</summary>
    internal sealed class NameDialog : Form
    {
        private readonly TextBox box;

        private NameDialog(string title, string prompt, string initial)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            Font = Theme.Font;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(420, 148);

            Label l = new Label();
            l.Text = prompt;
            l.AutoSize = false;
            l.SetBounds(16, 14, 388, 24);
            l.ForeColor = Theme.Text;
            l.BackColor = Theme.Background;
            l.UseMnemonic = false;
            Controls.Add(l);

            box = new TextBox();
            box.SetBounds(16, 44, 388, 30);
            box.Font = Theme.Font;
            box.BackColor = DarkButton.Face;
            box.ForeColor = Theme.Text;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.MaxLength = 60;
            box.Text = initial ?? "";
            Controls.Add(box);

            DarkButton ok = DarkButton.Make("OK", 110, delegate(object s, EventArgs e)
            {
                if (box.Text.Trim().Length == 0) return;
                DialogResult = DialogResult.OK;
            });
            ok.Location = new Point(420 - 16 - 110 - 8 - 110, 96);
            Controls.Add(ok);

            DarkButton cancel = DarkButton.Make("Annuler", 110, null);
            cancel.Location = new Point(420 - 16 - 110, 96);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.Focus();
            box.SelectAll();
        }

        /// <summary>Renvoie le nom saisi (nettoyé), ou null si l'utilisateur annule.</summary>
        public static string Ask(IWin32Window owner, string title, string prompt, string initial)
        {
            using (NameDialog d = new NameDialog(title, prompt, initial))
            {
                return d.ShowDialog(owner) == DialogResult.OK ? d.box.Text.Trim() : null;
            }
        }
    }

    /// <summary>Fenêtre principale : état, égaliseur, compresseur, niveaux, préréglages.</summary>
    public sealed class MainForm : Form
    {
        private const int Pad = 12;
        private const int PanelHeight = 250;
        private const double SaveDelayMs = 1000;
        private static readonly Size BaseMinimumSize = new Size(960, 640);
        private static readonly Size DefaultSize1 = new Size(1100, 760);

        private static readonly Font TitleFont = new Font("Segoe UI Semibold", 10f, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Color ComboSelected = Color.FromArgb(0x2F, 0x4B, 0x5A);

        private static readonly string[] TenLabels = new string[]
        {
            "31 Hz", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"
        };

        private static readonly string[] ThirtyOneLabels = new string[]
        {
            "20", "25", "31", "40", "50", "63", "80", "100", "125", "160", "200", "250", "315", "400", "500", "630",
            "800", "1k", "1,2k", "1,6k", "2k", "2,5k", "3,1k", "4k", "5k", "6,3k", "8k", "10k", "12k", "16k", "20k"
        };

        private readonly IEngine engine;
        private readonly AppSettings settings;
        private readonly PresetStore presets;
        private readonly string settingsDir;
        private readonly Func<List<OutputDevice>> listOutputs;
        // Courbe affichée : calculée à la fréquence réelle du moteur (48 kHz tant qu'elle est inconnue),
        // car la correction et la compensation près de Nyquist en dépendent au-dessus de ~12 kHz.
        private GraphicEq curveEq = new GraphicEq(48000, 2);
        private double curveRate = 48000;
        private readonly float[] spectrumBuf = new float[SpectrumAnalyzer.Size];
        private readonly Timer uiTimer = new Timer();
        private readonly Timer saveTimer = new Timer();
        private readonly EventHandler stateHandler;
        private readonly ToolTip tips = new ToolTip();

        private SpectrumAnalyzer analyzer;
        private int analyzerRate;
        private List<OutputDevice> outputItems = new List<OutputDevice>();
        private bool built;
        private bool currentPresetIsCustom;   // le préréglage courant est personnel (renommable, supprimable)
        private bool updating;
        private bool saveDirty;
        private string saveError;
        private bool bannerShown;
        private bool lastHandsFree;
        private string lastVolumeWarning;
        private bool allowClose;
        private double inHold = -120, outHold = -120, compInHold = -120;
        private bool holdIsRaw;
        private bool lastSystemCut;   // un son de Windows est coupé en ce moment (dernière mesure)

        // Contrôles
        private StatusLine statusLine;
        private ComboBox outputCombo, presetCombo;
        private DarkButton btnSave, btnSaveAs, btnRename, btnDelete, btnRaw, btnTreated, btnSettings, btnPause, btnSystemSounds;
        private Label banner;
        private EqGraph eqGraph;
        private DarkButton btnView31, btnView10, btnFlat;
        private Label hint;
        private BandSliders bands;
        private Panel panelComp, panelLevels;
        private Label compTitle, levelsTitle, limiterLabel;
        private DarkButton btnCompOn;
        private LevelMeter meterIn, meterOut;
        private CompressorGraph compGraph;
        private ReductionHistoryGraph compHistory;
        private ParamSlider pThreshold, pRatio, pAttack, pRelease, pKnee, pMakeup, pPre, pVolume;

        public MainForm(IEngine engine, AppSettings settings, PresetStore presets, string settingsDir, Func<List<OutputDevice>> listOutputs)
        {
            if (engine == null) throw new ArgumentNullException("engine");
            if (settings == null) throw new ArgumentNullException("settings");
            if (presets == null) throw new ArgumentNullException("presets");
            if (settingsDir == null) throw new ArgumentNullException("settingsDir");
            this.engine = engine;
            this.settings = settings;
            this.presets = presets;
            this.settingsDir = settingsDir;
            this.listOutputs = listOutputs;
            settings.Chain.Clamp();

            AutoScaleMode = AutoScaleMode.None;
            Text = "AudioProtheses";
            Font = Theme.Font;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;
            Rectangle startBounds = InitialBounds();
            MinimumSize = FitMinimumSize(BaseMinimumSize, WorkingAreaOf(startBounds));
            Bounds = startBounds;

            BuildControls();
            built = true;
            LayoutAll();

            curveEq.SetGains(settings.Chain.EqGainsDb);
            eqGraph.Response = delegate(double f) { return curveEq.ResponseDb(f); };
            PopulateOutputs();
            PopulatePresets();
            LoadControlsFromSettings();

            uiTimer.Interval = 40;
            uiTimer.Tick += delegate(object s, EventArgs e) { Tick40(); };
            saveTimer.Interval = (int)SaveDelayMs;
            saveTimer.Tick += delegate(object s, EventArgs e) { FlushSave(); };

            stateHandler = new EventHandler(OnEngineStateChanged);
            engine.StateChanged += stateHandler;

            // Le moteur reçoit les réglages mémorisés dès l'ouverture.
            engine.ApplySettings(settings.Chain.Clone());
            engine.SetIdleCut(settings.IdleCut, settings.IdleCutSeconds);
            engine.SystemSoundsToAids = settings.SystemSoundsToAids;
            RefreshStatus(null);
        }

        // ------------------------------------------------------------------ API publique

        /// <summary>Le nom du préréglage, suivi de « (modifié) » quand les réglages ont bougé depuis.</summary>
        public string PresetDisplayName
        {
            get { return settings.CurrentPreset + (settings.PresetModified ? " (modifié)" : ""); }
        }

        /// <summary>Le nom du préréglage courant, sans mention « (modifié) ».</summary>
        public string CurrentPresetName
        {
            get { return settings.CurrentPreset; }
        }

        /// <summary>« Quitter » : la croix ne cache plus la fenêtre, elle la ferme vraiment.</summary>
        public void AllowClose()
        {
            allowClose = true;
        }

        /// <summary>Vrai si le préréglage courant est personnel (donc renommable et supprimable).</summary>
        public bool CanRenameOrDelete
        {
            get { return currentPresetIsCustom; }   // mémorisé : aucune lecture disque pendant un glisser
        }

        public void SelectPreset(string name)
        {
            Preset p = presets.Find(name);
            if (p == null) return;
            settings.Chain = p.Chain.Clone();
            settings.Chain.Clamp();
            settings.CurrentPreset = p.Name;
            settings.PresetModified = false;
            currentPresetIsCustom = !p.BuiltIn;
            engine.ApplySettings(settings.Chain.Clone());
            ScheduleSave();
            LoadControlsFromSettings();
        }

        public void SetBandGain(int index, double db)
        {
            if (index < 0 || index >= GraphicEq.BandCount || double.IsNaN(db)) return;
            settings.Chain.EqGainsDb[index] = UiUtil.Clamp(db, GraphicEq.MinGainDb, GraphicEq.MaxGainDb);
            AfterEqEdit();
        }

        public void SetOctaveGain(int octave, double db)
        {
            if (octave < 0 || octave >= GraphicEq.OctaveCenters.Length || double.IsNaN(db)) return;
            double[] g = (double[])settings.Chain.EqGainsDb.Clone();
            GraphicEq.ApplyOctave(g, octave, UiUtil.Clamp(db, GraphicEq.MinGainDb, GraphicEq.MaxGainDb));
            settings.Chain.EqGainsDb = g;
            AfterEqEdit();
        }

        public void SetTenBandView(bool on)
        {
            settings.TenBandView = on;
            RefreshBands();
            RefreshViewButtons();
            ScheduleSave();
        }

        public void ToggleBypass()
        {
            engine.Bypass = !engine.Bypass;
            RefreshBypassButtons();
            RefreshCompressorGraph();
        }

        /// <summary>Active ou désactive le compresseur (bouton « Activé / Désactivé »).</summary>
        public void ToggleCompressor()
        {
            settings.Chain.Compressor.Enabled = !settings.Chain.Compressor.Enabled;
            RefreshCompressorButton();
            MarkModified();
        }

        internal CompressorGraph CompressorGraphControl { get { return compGraph; } }
        internal ReductionHistoryGraph ReductionHistoryControl { get { return compHistory; } }
        internal ParamSlider ThresholdSlider { get { return pThreshold; } }
        internal ParamSlider RatioSlider { get { return pRatio; } }

        /// <summary>Met les prothèses en pause (plus aucun flux, le lien Bluetooth peut se fermer) ou les réactive.</summary>
        public void ToggleOutputPause()
        {
            engine.OutputPaused = !engine.OutputPaused;
            RefreshStatus(null);
        }

        public bool OutputPaused
        {
            get { return engine.OutputPaused; }
        }

        internal static string PauseButtonLabel(bool paused)
        {
            return paused ? "Prothèses : en pause" : "Prothèses : actives";
        }

        internal string PauseButtonText { get { return btnPause.Text; } }

        internal string PauseButtonAccessibleName { get { return btnPause.AccessibleName; } }

        internal string StatusText { get { return statusLine.Message; } }

        private void RefreshPauseButton()
        {
            bool paused = engine.OutputPaused;
            string text = PauseButtonLabel(paused);
            if (btnPause.Text != text)
            {
                btnPause.Text = text;
                btnPause.AccessibleName = text;
                btnPause.AccessibleDescription = paused
                    ? "Rien n'est envoyé aux prothèses. Appuie pour les réactiver."
                    : "Le son est envoyé aux prothèses. Appuie pour les mettre en pause.";
            }
            btnPause.On = paused;
        }

        // ------------------------------------------------------------------ sons de Windows

        internal const int SystemSoundsButtonWidth = 180;

        /// <summary>Ligne d'état pendant qu'un son de Windows est coupé (réglage « non »).</summary>
        public const string SystemSoundCutStatus = "Son Windows coupé";

        /// <summary>« Sons de Windows dans les prothèses » : oui (défaut) ou non.</summary>
        public bool SystemSoundsToAids
        {
            get { return settings.SystemSoundsToAids; }
        }

        /// <summary>Réglage persistant : le moteur, le bouton et settings.ini suivent.</summary>
        public void SetSystemSoundsToAids(bool toAids)
        {
            settings.SystemSoundsToAids = toAids;
            engine.SystemSoundsToAids = toAids;
            if (toAids) lastSystemCut = false;
            RefreshStatus(null);
            ScheduleSave();
        }

        public void ToggleSystemSounds()
        {
            SetSystemSoundsToAids(!settings.SystemSoundsToAids);
        }

        internal static string SystemSoundsButtonLabel(bool toAids)
        {
            return toAids ? "Sons Windows : entendus" : "Sons Windows : coupés";
        }

        internal string SystemSoundsButtonText { get { return btnSystemSounds.Text; } }
        internal string SystemSoundsButtonAccessibleName { get { return btnSystemSounds.AccessibleName; } }
        internal string SystemSoundsButtonAccessibleDescription { get { return btnSystemSounds.AccessibleDescription; } }

        private void RefreshSystemSoundsButton()
        {
            bool toAids = settings.SystemSoundsToAids;
            string text = SystemSoundsButtonLabel(toAids);
            if (btnSystemSounds.Text != text || btnSystemSounds.AccessibleName == null)
            {
                btnSystemSounds.Text = text;
                btnSystemSounds.AccessibleName = text;
                btnSystemSounds.AccessibleDescription = toAids
                    ? "Les bips et notifications de Windows sont envoyés aux prothèses. Appuie pour ne plus les y entendre : "
                        + "ils resteront sur les haut-parleurs du PC."
                    : "Les bips et notifications de Windows restent sur les haut-parleurs du PC : pendant ces sons, rien n'est "
                        + "envoyé aux prothèses, voix comprise. Appuie pour les entendre de nouveau dans les prothèses.";
            }
            btnSystemSounds.On = !toAids;
        }

        public void SelectOutput(string id)
        {
            if (id == null) return;
            string name = null;
            foreach (OutputDevice d in SafeListOutputs())
            {
                if (string.Equals(d.Id, id, StringComparison.Ordinal)) { name = d.Name; break; }
            }
            if (name == null) name = string.Equals(settings.OutputDeviceId, id, StringComparison.Ordinal) ? settings.OutputDeviceName : "";
            settings.OutputDeviceId = id;
            settings.OutputDeviceName = name;
            engine.SetOutputDevice(id);
            RefreshStatus(null);
            ScheduleSave();
        }

        /// <summary>Enregistre les réglages courants sous ce nom (nouveau préréglage personnel ou remplacement).</summary>
        public bool SavePresetAs(string name, out string error)
        {
            Preset p = new Preset();
            p.Name = (name ?? "").Trim();
            p.BuiltIn = false;
            p.Chain = settings.Chain.Clone();
            if (!presets.TrySave(p, out error)) return false;
            settings.CurrentPreset = p.Name;
            settings.PresetModified = false;
            currentPresetIsCustom = true;
            PopulatePresets();
            UpdatePresetUi();
            ScheduleSave();
            return true;
        }

        public bool RenameCurrentPreset(string newName, out string error)
        {
            string n = (newName ?? "").Trim();
            if (!presets.TryRename(settings.CurrentPreset, n, out error)) return false;
            settings.CurrentPreset = n;
            currentPresetIsCustom = true;
            PopulatePresets();
            UpdatePresetUi();
            ScheduleSave();
            return true;
        }

        public bool DeleteCurrentPreset(out string error)
        {
            if (!presets.TryDelete(settings.CurrentPreset, out error)) return false;
            PopulatePresets();
            SelectPreset("Plat");
            return true;
        }

        /// <summary>Enregistre tout de suite si un enregistrement est en attente.</summary>
        public void FlushSave()
        {
            saveTimer.Stop();
            string cand = engine.RestoreCandidateId;
            if (!string.IsNullOrEmpty(cand) && cand != settings.RestoreCandidateId) saveDirty = true;
            if (!saveDirty) return;
            if (!string.IsNullOrEmpty(cand)) settings.RestoreCandidateId = cand;
            try
            {
                settings.Save(settingsDir);
                saveDirty = false;
                saveError = null;
            }
            catch (IOException ex)
            {
                saveError = "Impossible d'enregistrer les réglages : " + ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                saveError = "Impossible d'enregistrer les réglages : " + ex.Message;
            }
            if (!IsDisposed && built) RefreshStatus(null);
        }

        // ------------------------------------------------------------------ minuteurs

        internal bool UiTimerRunning { get { return uiTimer.Enabled; } }

        /// <summary>Le texte du bandeau tel qu'affiché, ou null s'il est caché (Visible dépend de la fenêtre : on lit l'état voulu).</summary>
        internal string BannerText { get { return bannerShown ? banner.Text : null; } }

        /// <summary>Le texte d'avertissement quand la sortie est coupée ou à 0 dans Windows, sinon null (fonction pure).</summary>
        internal static string OutputVolumeWarning(bool known, bool muted, double volume)
        {
            if (!known) return null;
            string what;
            if (muted) what = "coupée";
            else if (volume < 0.005) what = "à 0";   // arrondi au pour cent = 0 %, comme le diagnostic
            else return null;
            return "La sortie des prothèses est " + what + " dans Windows : tu n'entends rien. "
                + "Paramètres → Système → Son → clique sur tes prothèses et réactive le son.";
        }

        /// <summary>
        /// Avertissement « sortie coupée » à afficher (fonction pure). En veille, on garde le précédent : le rendu est fermé
        /// (volume inconnu), et le bandeau ne doit ni apparaître ni clignoter à chaque cycle veille → son.
        /// </summary>
        internal static string NextVolumeWarning(string previous, EngineState state, EngineStats st)
        {
            if (state == EngineState.Running)
                return st == null ? previous : OutputVolumeWarning(st.OutputVolumeKnown, st.OutputMuted, st.OutputVolume);
            if (state == EngineState.Idle) return previous;
            return null;
        }

        internal void UpdateTimerState(bool visible)
        {
            uiTimer.Enabled = visible;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateTimerState(Visible);
            if (Visible) Tick40();
        }

        /// <summary>Un tour du minuteur de 40 ms (appelable à la main pour la vérification visuelle).</summary>
        internal void Tick40()
        {
            if (IsDisposed || !built) return;
            EngineStats st = null;
            try { st = engine.GetStats(); }
            catch (Exception) { st = null; }
            if (st != null)
            {
                lastHandsFree = st.OutputIsHandsFree;
                lastSystemCut = st.SystemSoundCut;
                lastVolumeWarning = NextVolumeWarning(lastVolumeWarning, engine.State, st);
                inHold = Math.Max(st.InPeakDb, inHold - 3.0);
                outHold = Math.Max(st.OutPeakDb, outHold - 3.0);
                meterIn.ValueDb = inHold;
                meterOut.ValueDb = outHold;
                // Brut : la chaîne envoie l'entrée brute ; le compresseur tourne sur un chemin jeté.
                bool raw = engine.Bypass;
                if (raw != holdIsRaw) { compInHold = -120; holdIsRaw = raw; }
                double live = raw ? st.InPeakDb : st.CompressorInputDb;
                if (double.IsNaN(live)) live = -120.0;
                compInHold = Math.Max(live, compInHold - 3.0);
                compGraph.LiveInputDb = compInHold;
                compHistory.Bypass = raw;
                compHistory.Push(raw ? 0.0 : -Math.Abs(st.CompressorReductionDb));
                limiterLabel.Text = st.LimiterWorkingHard ? "Limiteur : travaille" : "Limiteur : repos";
                limiterLabel.ForeColor = st.LimiterWorkingHard ? Theme.Warn : Theme.Muted;
                UpdateCurveRate(st.SampleRate);
                UpdateSpectrum(st);
            }
            RefreshStatus(st);
        }

        /// <summary>Fréquence d'échantillonnage utilisée pour la courbe de l'égaliseur.</summary>
        internal double CurveSampleRate
        {
            get { return curveRate; }
        }

        private void UpdateCurveRate(int rate)
        {
            if (rate <= 0 || rate == curveRate) return;
            GraphicEq fresh = new GraphicEq(rate, 2);
            fresh.SetGains(settings.Chain.EqGainsDb);
            curveEq = fresh;
            curveRate = rate;
            eqGraph.Invalidate();
        }

        private void UpdateSpectrum(EngineStats st)
        {
            if (st.SampleRate <= 0)
            {
                analyzer = null;
                analyzerRate = 0;
                if (eqGraph.SpectrumDb != null) eqGraph.SpectrumDb = null;
                return;
            }
            if (analyzer == null || analyzerRate != st.SampleRate)
            {
                analyzer = new SpectrumAnalyzer(st.SampleRate);
                analyzerRate = st.SampleRate;
            }
            int n;
            try { n = engine.ReadSpectrumSamples(spectrumBuf); }
            catch (Exception) { n = 0; }
            if (n < SpectrumAnalyzer.Size)
            {
                if (eqGraph.SpectrumDb != null) eqGraph.SpectrumDb = null;
                return;
            }
            eqGraph.SpectrumDb = analyzer.ThirdOctaveDb(spectrumBuf);
        }

        private void OnEngineStateChanged(object sender, EventArgs e)
        {
            // Levé sur le fil audio : jamais Invoke (un Stop en cours pourrait bloquer).
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) RefreshStatus(null); })); }
            catch (InvalidOperationException) { }   // inclut ObjectDisposedException (poignée détruite entre-temps)
        }

        private void RefreshStatus(EngineStats st)
        {
            EngineState state = engine.State;
            string msg = engine.StatusMessage ?? "";
            Color dot = Theme.ForState(state);
            if (state == EngineState.Running && lastSystemCut && !settings.SystemSoundsToAids) msg = SystemSoundCutStatus;
            if (saveError != null) { msg = saveError; dot = Theme.Bad; }
            statusLine.SetStatus(dot, msg, settings.OutputDeviceName);
            RefreshPauseButton();   // l'icône peut aussi basculer la pause
            RefreshSystemSoundsButton();   // l'icône et les paramètres aussi

            string text = null;
            if (state == EngineState.Paused)
                text = null;   // pause voulue : rien n'est envoyé, aucun bandeau
            else if (state == EngineState.LoopPrevented)
                text = "Les prothèses sont la sortie par défaut de Windows : l'envoi est suspendu pour éviter le larsen. "
                    + "Mets les haut-parleurs du PC en sortie par défaut (ou coche « Remettre automatiquement… » dans les paramètres).";
            else if ((state == EngineState.Running || state == EngineState.Idle) && lastVolumeWarning != null)
                text = lastVolumeWarning;   // plus haut que « mains libres » : tant qu'elle est coupée, rien ne s'entend
            else if (lastHandsFree)
                text = "Sortie en mode mains libres : son de mauvaise qualité. Dans Teams, choisis le micro du PC.";
            bool show = text != null;
            if (show && banner.Text != text) banner.Text = text;
            if (show != bannerShown)
            {
                bannerShown = show;
                banner.Visible = show;
                LayoutAll();
            }
        }

        // ------------------------------------------------------------------ réglages

        private void AfterEqEdit()
        {
            curveEq.SetGains(settings.Chain.EqGainsDb);
            RefreshBands();
            eqGraph.Invalidate();
            MarkModified();
        }

        private void MarkModified()
        {
            settings.PresetModified = true;
            engine.ApplySettings(settings.Chain.Clone());
            RefreshCompressorGraph();
            ScheduleSave();
            UpdatePresetUi();
        }

        private void ScheduleSave()
        {
            saveDirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void CaptureWindowBounds()
        {
            if (!IsHandleCreated || WindowState == FormWindowState.Minimized) return;
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (r.Width <= 0 || r.Height <= 0) return;
            settings.WindowX = r.X; settings.WindowY = r.Y; settings.WindowW = r.Width; settings.WindowH = r.Height;
            ScheduleSave();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            // Fenêtre déplacée sur un autre écran : le minimum suit sa zone de travail.
            try { MinimumSize = FitMinimumSize(BaseMinimumSize, Screen.FromControl(this).WorkingArea); }
            catch (Exception) { }
            CaptureWindowBounds();
        }

        /// <summary>Taille minimale bornée à la zone de travail (écran plus petit que le minimum : la zone de travail).</summary>
        internal static Size FitMinimumSize(Size min, Rectangle workingArea)
        {
            return new Size(Math.Max(1, Math.Min(min.Width, workingArea.Width)), Math.Max(1, Math.Min(min.Height, workingArea.Height)));
        }

        /// <summary>
        /// Ramène une fenêtre dans la zone de travail (fonction pure) : au moins le minimum borné, au plus la zone,
        /// puis déplacée pour y tenir entièrement.
        /// </summary>
        internal static Rectangle FitToWorkingArea(Rectangle r, Size min, Rectangle workingArea)
        {
            Size m = FitMinimumSize(min, workingArea);
            int w = Math.Min(Math.Max(r.Width, m.Width), workingArea.Width);
            int h = Math.Min(Math.Max(r.Height, m.Height), workingArea.Height);
            int x = Math.Max(workingArea.Left, Math.Min(r.X, workingArea.Right - w));
            int y = Math.Max(workingArea.Top, Math.Min(r.Y, workingArea.Bottom - h));
            return new Rectangle(x, y, w, h);
        }

        private static Rectangle WorkingAreaOf(Rectangle r)
        {
            try { return Screen.FromRectangle(r).WorkingArea; }
            catch (Exception) { return new Rectangle(0, 0, 1920, 1040); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason == CloseReason.UserClosing && !allowClose)
            {
                e.Cancel = true;
                CaptureWindowBounds();
                Hide();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            LayoutAll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { engine.StateChanged -= stateHandler; }
                catch (Exception) { }
                uiTimer.Stop();
                saveTimer.Stop();
                try { CaptureWindowBounds(); FlushSave(); }
                catch (Exception) { }
                uiTimer.Dispose();
                saveTimer.Dispose();
                tips.Dispose();
            }
            base.Dispose(disposing);
        }

        private List<OutputDevice> SafeListOutputs()
        {
            try
            {
                List<OutputDevice> l = listOutputs == null ? null : listOutputs();
                return l ?? new List<OutputDevice>();
            }
            catch (Exception)
            {
                return new List<OutputDevice>();
            }
        }

        private Rectangle InitialBounds()
        {
            Rectangle wa = new Rectangle(0, 0, 1920, 1080);
            if (Screen.PrimaryScreen != null) wa = Screen.PrimaryScreen.WorkingArea;
            if (settings.WindowW > 0 && settings.WindowH > 0)
            {
                Rectangle r = new Rectangle(settings.WindowX, settings.WindowY, settings.WindowW, settings.WindowH);
                foreach (Screen sc in Screen.AllScreens)
                {
                    Rectangle common = Rectangle.Intersect(r, sc.WorkingArea);
                    if (common.Width >= 120 && common.Height >= 60) return FitToWorkingArea(r, BaseMinimumSize, sc.WorkingArea);
                }
            }
            Rectangle centered = new Rectangle(wa.X + (wa.Width - DefaultSize1.Width) / 2, wa.Y + (wa.Height - DefaultSize1.Height) / 2,
                DefaultSize1.Width, DefaultSize1.Height);
            return FitToWorkingArea(centered, BaseMinimumSize, wa);
        }

        // ------------------------------------------------------------------ construction

        private Label MakeLabel(string text, Font font, Color color, Color back, ContentAlignment align)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = back;
            l.TextAlign = align;
            l.AutoSize = false;
            l.UseMnemonic = false;
            return l;
        }

        private ComboBox MakeCombo(string tip)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.DrawMode = DrawMode.OwnerDrawFixed;
            c.ItemHeight = 24;
            c.FlatStyle = FlatStyle.Flat;
            c.Font = Theme.Font;
            c.BackColor = DarkButton.Face;
            c.ForeColor = Theme.Text;
            c.IntegralHeight = false;
            c.MaxDropDownItems = 12;
            tips.SetToolTip(c, tip);
            return c;
        }

        private ParamSlider MakeParam(string label, string unit, double min, double max, double step, EventHandler changed)
        {
            ParamSlider p = new ParamSlider();
            p.Label = label;
            p.Unit = unit;
            p.Min = min;     // Min et Max avant Value : Value est bornée à [Min, Max]
            p.Max = max;
            p.Step = step;
            p.Size = new Size(220, 40);
            p.ValueChanged += changed;
            return p;
        }

        private void BuildControls()
        {
            SuspendLayout();

            statusLine = new StatusLine();
            Controls.Add(statusLine);

            btnRaw = DarkButton.Make("Brut", 72, delegate(object s, EventArgs e) { if (!engine.Bypass) ToggleBypass(); });
            btnTreated = DarkButton.Make("Traité", 84, delegate(object s, EventArgs e) { if (engine.Bypass) ToggleBypass(); });
            btnPause = DarkButton.Make(PauseButtonLabel(false), 196, delegate(object s, EventArgs e) { ToggleOutputPause(); });
            btnPause.AccessibleRole = AccessibleRole.CheckButton;
            btnPause.AccessibleName = btnPause.Text;
            btnPause.AccessibleDescription = "Le son est envoyé aux prothèses. Appuie pour les mettre en pause.";
            tips.SetToolTip(btnPause, "Pause : plus rien n'est envoyé, les prothèses repassent en mode normal");
            Controls.Add(btnPause);
            btnSystemSounds = DarkButton.Make(SystemSoundsButtonLabel(true), SystemSoundsButtonWidth, delegate(object s, EventArgs e) { ToggleSystemSounds(); });
            btnSystemSounds.AccessibleRole = AccessibleRole.CheckButton;
            tips.SetToolTip(btnSystemSounds, "Bips et notifications de Windows : les entendre ou non dans les prothèses (ils restent sur les haut-parleurs du PC)");
            Controls.Add(btnSystemSounds);
            btnSettings = DarkButton.Make("⚙", 40, OnSettingsClick);
            btnSettings.Font = new Font("Segoe UI Symbol", 12f, FontStyle.Regular, GraphicsUnit.Point);
            tips.SetToolTip(btnRaw, "Brut : le son du PC, sans aucun traitement");
            tips.SetToolTip(btnTreated, "Traité : égaliseur, compresseur et limiteur");
            tips.SetToolTip(btnSettings, "Paramètres");
            Controls.Add(btnRaw);
            Controls.Add(btnTreated);
            Controls.Add(btnSettings);

            outputCombo = MakeCombo("Sortie audio (les prothèses)");
            outputCombo.DropDown += delegate(object s, EventArgs e) { PopulateOutputs(); };
            outputCombo.SelectedIndexChanged += OnOutputComboChanged;
            outputCombo.DrawItem += delegate(object s, DrawItemEventArgs e) { DrawComboItem(outputCombo, e, null); };
            Controls.Add(outputCombo);

            presetCombo = MakeCombo("Préréglage");
            presetCombo.SelectedIndexChanged += OnPresetComboChanged;
            presetCombo.DrawItem += delegate(object s, DrawItemEventArgs e) { DrawComboItem(presetCombo, e, PresetDisplayName); };
            Controls.Add(presetCombo);

            btnSave = DarkButton.Make("Enregistrer", 104, OnSaveClick);
            btnSaveAs = DarkButton.Make("Enregistrer sous…", 152, OnSaveAsClick);
            btnRename = DarkButton.Make("Renommer", 94, OnRenameClick);
            btnDelete = DarkButton.Make("Supprimer", 98, OnDeleteClick);
            Controls.Add(btnSave);
            Controls.Add(btnSaveAs);
            Controls.Add(btnRename);
            Controls.Add(btnDelete);

            banner = MakeLabel("", Theme.Font, DarkButton.TextOn, Theme.Warn, ContentAlignment.MiddleLeft);
            banner.Padding = new Padding(10, 0, 10, 0);
            banner.Visible = false;
            Controls.Add(banner);

            eqGraph = new EqGraph();
            Controls.Add(eqGraph);

            btnView31 = DarkButton.Make("31 bandes", 112, delegate(object s, EventArgs e) { SetTenBandView(false); });
            btnView10 = DarkButton.Make("10 bandes", 112, delegate(object s, EventArgs e) { SetTenBandView(true); });
            btnFlat = DarkButton.Make("Remettre à plat", 150, delegate(object s, EventArgs e)
            {
                settings.Chain.EqGainsDb = new double[GraphicEq.BandCount];
                AfterEqEdit();
            });
            hint = MakeLabel("Glisse un curseur  ·  molette : ±0,5 dB  ·  double-clic : retour à 0",
                Theme.Small, Theme.Muted, Theme.Background, ContentAlignment.MiddleCenter);
            Controls.Add(btnView31);
            Controls.Add(btnView10);
            Controls.Add(btnFlat);
            Controls.Add(hint);

            bands = new BandSliders();
            bands.TabStop = false;
            bands.ValueChanged += delegate(object s, BandChangedEventArgs e)
            {
                if (settings.TenBandView) SetOctaveGain(e.Index, e.ValueDb);
                else SetBandGain(e.Index, e.ValueDb);
            };
            Controls.Add(bands);

            // Compresseur
            panelComp = new Panel();
            panelComp.BackColor = Theme.Panel;
            compTitle = MakeLabel("COMPRESSEUR", TitleFont, Theme.Accent, Theme.Panel, ContentAlignment.MiddleLeft);
            btnCompOn = DarkButton.Make("Activé", 96, delegate(object s, EventArgs e) { ToggleCompressor(); });
            btnCompOn.Height = 28;
            // Courbe de transfert + historique de la réduction : remplacent l'ancien compteur « Réduction »
            // (la valeur actuelle est écrite à gauche de l'historique).
            compGraph = new CompressorGraph();
            compGraph.BackColor = Theme.Panel;
            compHistory = new ReductionHistoryGraph();
            tips.SetToolTip(compGraph, "Niveau de sortie selon le niveau d'entrée du compresseur. Le point : le son actuel.");
            tips.SetToolTip(compHistory, "Réduction de gain du compresseur sur les 5 dernières secondes");
            pThreshold = MakeParam("Seuil", "dB", -60, 0, 1, delegate(object s, EventArgs e) { settings.Chain.Compressor.ThresholdDb = pThreshold.Value; MarkModified(); });
            pRatio = MakeParam("Taux", ": 1", 1, 20, 0.5, delegate(object s, EventArgs e) { settings.Chain.Compressor.Ratio = pRatio.Value; MarkModified(); });
            pAttack = MakeParam("Attaque", "ms", 1, 200, 1, delegate(object s, EventArgs e) { settings.Chain.Compressor.AttackMs = pAttack.Value; MarkModified(); });
            pRelease = MakeParam("Relâchement", "ms", 20, 1000, 10, delegate(object s, EventArgs e) { settings.Chain.Compressor.ReleaseMs = pRelease.Value; MarkModified(); });
            pKnee = MakeParam("Genou", "dB", 0, 12, 1, delegate(object s, EventArgs e) { settings.Chain.Compressor.KneeDb = pKnee.Value; MarkModified(); });
            pMakeup = MakeParam("Compensation", "dB", 0, 24, 1, delegate(object s, EventArgs e) { settings.Chain.Compressor.MakeupDb = pMakeup.Value; MarkModified(); });
            panelComp.Controls.Add(compTitle);
            panelComp.Controls.Add(btnCompOn);
            panelComp.Controls.Add(compGraph);
            panelComp.Controls.Add(compHistory);
            panelComp.Controls.Add(pThreshold);
            panelComp.Controls.Add(pRatio);
            panelComp.Controls.Add(pAttack);
            panelComp.Controls.Add(pRelease);
            panelComp.Controls.Add(pKnee);
            panelComp.Controls.Add(pMakeup);
            Controls.Add(panelComp);

            // Niveaux
            panelLevels = new Panel();
            panelLevels.BackColor = Theme.Panel;
            levelsTitle = MakeLabel("NIVEAUX", TitleFont, Theme.Accent, Theme.Panel, ContentAlignment.MiddleLeft);
            limiterLabel = MakeLabel("Limiteur : repos", Theme.Font, Theme.Muted, Theme.Panel, ContentAlignment.MiddleRight);
            meterIn = new LevelMeter();
            meterIn.Label = "Entrée";
            meterOut = new LevelMeter();
            meterOut.Label = "Sortie";
            pPre = MakeParam("Pré-gain", "dB", ChainSettings.MinPreGainDb, ChainSettings.MaxPreGainDb, 0.5, delegate(object s, EventArgs e)
            {
                settings.Chain.PreGainDb = pPre.Value;
                eqGraph.PreGainDb = pPre.Value;
                MarkModified();
            });
            pVolume = MakeParam("Volume", "dB", ChainSettings.MinVolumeDb, ChainSettings.MaxVolumeDb, 0.5, delegate(object s, EventArgs e)
            {
                settings.Chain.VolumeDb = pVolume.Value;
                MarkModified();
            });
            panelLevels.Controls.Add(levelsTitle);
            panelLevels.Controls.Add(limiterLabel);
            panelLevels.Controls.Add(meterIn);
            panelLevels.Controls.Add(meterOut);
            panelLevels.Controls.Add(pPre);
            panelLevels.Controls.Add(pVolume);
            Controls.Add(panelLevels);

            ResumeLayout(false);
        }

        // ------------------------------------------------------------------ mise en page

        private void LayoutAll()
        {
            if (!built) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            if (W < 200 || H < 200) return;
            SuspendLayout();

            // Ligne 1 : état à gauche ; sons de Windows, pause des prothèses, Brut | Traité et paramètres à droite.
            int y = 8;
            int x = W - Pad - 40;
            btnSettings.SetBounds(x, y, 40, 32);
            x -= 10 + 84;
            btnTreated.SetBounds(x, y, 84, 32);
            x -= 72;
            btnRaw.SetBounds(x, y, 72, 32);
            x -= 10 + 196;
            btnPause.SetBounds(x, y, 196, 32);
            x -= 10 + SystemSoundsButtonWidth;
            btnSystemSounds.SetBounds(x, y, SystemSoundsButtonWidth, 32);
            statusLine.SetBounds(Pad, y, Math.Max(50, x - 14 - Pad), 32);
            y += 32 + 8;

            // Ligne 2 : listes et boutons de préréglage.
            int bx = W - Pad;
            bx -= 98; btnDelete.SetBounds(bx, y, 98, 32);
            bx -= 6 + 94; btnRename.SetBounds(bx, y, 94, 32);
            bx -= 6 + 152; btnSaveAs.SetBounds(bx, y, 152, 32);
            bx -= 6 + 104; btnSave.SetBounds(bx, y, 104, 32);
            int space = bx - 10 - Pad;
            int outW = (space - 8) / 2;
            int presetW = space - 8 - outW;
            outputCombo.SetBounds(Pad, y + 1, outW, 30);
            presetCombo.SetBounds(Pad + outW + 8, y + 1, presetW, 30);
            y += 32 + 10;

            if (bannerShown)
            {
                banner.SetBounds(Pad, y, W - 2 * Pad, 34);
                y += 34 + 8;
            }

            // Zone centrale : courbe, barre d'outils, curseurs.
            int bottomY = H - 10 - PanelHeight;
            int avail = bottomY - y - 3 * 6 - 32;
            if (avail < 150) avail = 150;
            int sliderH = (int)Math.Round(avail * 0.42);
            if (sliderH < 96) sliderH = 96;
            if (sliderH > 190) sliderH = 190;
            int graphH = avail - sliderH;

            eqGraph.SetBounds(Pad, y, W - 2 * Pad, graphH);
            y += graphH + 6;

            btnView31.SetBounds(Pad, y, 112, 32);
            btnView10.SetBounds(Pad + 112, y, 112, 32);
            btnFlat.SetBounds(W - Pad - 150, y, 150, 32);
            int hintX = Pad + 224 + 12;
            int hintW = W - Pad - 150 - 12 - hintX;
            hint.SetBounds(hintX, y, Math.Max(0, hintW), 32);
            hint.Visible = hintW >= 200;
            y += 32 + 6;

            bands.SetBounds(Pad, y, W - 2 * Pad, sliderH);

            // Panneaux du bas : compresseur (réglages, historique, courbe) puis niveaux, plus étroits.
            int total = W - 2 * Pad - 8;
            int levelsW = (int)Math.Round(total * 0.3);
            if (levelsW < 270) levelsW = 270;
            if (levelsW > 360) levelsW = 360;
            int compW = total - levelsW;
            panelComp.SetBounds(Pad, bottomY, compW, PanelHeight);
            panelLevels.SetBounds(Pad + compW + 8, bottomY, levelsW, PanelHeight);

            // Compresseur : courbe carrée à droite, réglages en deux colonnes à gauche, historique dessous.
            int cgH = PanelHeight - 16;
            int cgW = Math.Min(cgH + 14, (int)(compW * 0.42));
            compGraph.SetBounds(compW - 10 - cgW, 8, cgW, cgH);
            int pw = Math.Max(40, compW - 10 - cgW - 12 - 10);
            compTitle.SetBounds(10, 8, 128, 28);
            btnCompOn.SetBounds(140, 8, 96, 28);
            int colW = (pw - 12) / 2;
            ParamSlider[] left = new ParamSlider[] { pThreshold, pAttack, pKnee };
            ParamSlider[] right = new ParamSlider[] { pRatio, pRelease, pMakeup };
            for (int i = 0; i < 3; i++)
            {
                left[i].SetBounds(10, 42 + i * 40, colW, 40);
                right[i].SetBounds(10 + colW + 12, 42 + i * 40, colW, 40);
            }
            compHistory.SetBounds(10, 168, pw, PanelHeight - 168 - 8);

            // Niveaux : compteurs puis pré-gain et volume l'un sous l'autre.
            int rw = levelsW - 20;
            levelsTitle.SetBounds(10, 8, 100, 28);
            limiterLabel.SetBounds(112, 8, Math.Max(0, rw - 102), 28);
            meterIn.SetBounds(10, 44, rw, 26);
            meterOut.SetBounds(10, 76, rw, 26);
            pPre.SetBounds(10, 118, rw, 40);
            pVolume.SetBounds(10, 166, rw, 40);

            ResumeLayout(false);
            Invalidate(true);
        }

        // ------------------------------------------------------------------ listes et boutons

        private void DrawComboItem(ComboBox c, DrawItemEventArgs e, string faceText)
        {
            bool face = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool selected = !face && (e.State & DrawItemState.Selected) != 0;
            string text = null;
            if (faceText != null && (face || e.Index < 0)) text = faceText;
            else if (e.Index >= 0 && e.Index < c.Items.Count) text = Convert.ToString(c.Items[e.Index]);
            using (SolidBrush b = new SolidBrush(selected ? ComboSelected : DarkButton.Face))
                e.Graphics.FillRectangle(b, e.Bounds);
            if (string.IsNullOrEmpty(text)) return;
            Rectangle r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
            UiUtil.DrawText(e.Graphics, text, Theme.Font, Theme.Text, r, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private void PopulateOutputs()
        {
            List<OutputDevice> list = SafeListOutputs();
            List<OutputDevice> items = new List<OutputDevice>(list);
            string cur = settings.OutputDeviceId ?? "";
            int sel = -1;
            for (int i = 0; i < items.Count; i++)
                if (string.Equals(items[i].Id, cur, StringComparison.Ordinal)) { sel = i; break; }
            if (sel < 0 && cur.Length > 0)
            {
                OutputDevice missing = new OutputDevice();
                missing.Id = cur;
                missing.Name = (string.IsNullOrEmpty(settings.OutputDeviceName) ? "Sortie choisie" : settings.OutputDeviceName) + " (absente)";
                items.Add(missing);
                sel = items.Count - 1;
            }
            outputItems = items;
            updating = true;
            try
            {
                outputCombo.BeginUpdate();
                outputCombo.Items.Clear();
                foreach (OutputDevice d in items)
                    outputCombo.Items.Add(d.IsDefault ? d.Name + " (par défaut)" : d.Name);
                outputCombo.SelectedIndex = sel;
                outputCombo.EndUpdate();
            }
            finally { updating = false; }
        }

        private void PopulatePresets()
        {
            List<Preset> all = presets.All();
            currentPresetIsCustom = false;
            foreach (Preset p in all)
                if (string.Equals(p.Name, settings.CurrentPreset, StringComparison.OrdinalIgnoreCase)) { currentPresetIsCustom = !p.BuiltIn; break; }
            updating = true;
            try
            {
                presetCombo.BeginUpdate();
                presetCombo.Items.Clear();
                foreach (Preset p in all) presetCombo.Items.Add(p.Name);
                presetCombo.EndUpdate();
            }
            finally { updating = false; }
            SyncPresetCombo();
            UpdatePresetUi();
        }

        private void SyncPresetCombo()
        {
            int idx = -1;
            for (int i = 0; i < presetCombo.Items.Count; i++)
                if (string.Equals(Convert.ToString(presetCombo.Items[i]), settings.CurrentPreset, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            updating = true;
            try { presetCombo.SelectedIndex = idx; }
            finally { updating = false; }
        }

        private void UpdatePresetUi()
        {
            bool can = CanRenameOrDelete;
            btnRename.Enabled = can;
            btnDelete.Enabled = can;
            presetCombo.Invalidate();
        }

        private void OnOutputComboChanged(object sender, EventArgs e)
        {
            if (updating) return;
            int i = outputCombo.SelectedIndex;
            if (i >= 0 && i < outputItems.Count) SelectOutput(outputItems[i].Id);
        }

        private void OnPresetComboChanged(object sender, EventArgs e)
        {
            if (updating) return;
            int i = presetCombo.SelectedIndex;
            if (i >= 0) SelectPreset(Convert.ToString(presetCombo.Items[i]));
        }

        private void ShowError(string message)
        {
            MessageBox.Show(this, message, "Préréglage", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            Preset cur = presets.Find(settings.CurrentPreset);
            if (cur == null || cur.BuiltIn) { OnSaveAsClick(sender, e); return; }
            string err;
            if (!SavePresetAs(cur.Name, out err)) ShowError(err);
        }

        private void OnSaveAsClick(object sender, EventArgs e)
        {
            Preset cur = presets.Find(settings.CurrentPreset);
            string suggestion = cur == null ? settings.CurrentPreset : (cur.BuiltIn ? cur.Name + " perso" : cur.Name);
            string name = NameDialog.Ask(this, "Enregistrer sous…", "Nom du préréglage :", suggestion);
            if (name == null) return;
            Preset existing = presets.Find(name);
            if (existing != null && !existing.BuiltIn)
            {
                DialogResult r = MessageBox.Show(this, "Le préréglage « " + existing.Name + " » existe déjà. Le remplacer ?",
                    "Enregistrer sous", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            string err;
            if (!SavePresetAs(name, out err)) ShowError(err);
        }

        private void OnRenameClick(object sender, EventArgs e)
        {
            if (!CanRenameOrDelete) return;
            string name = NameDialog.Ask(this, "Renommer", "Nouveau nom du préréglage :", settings.CurrentPreset);
            if (name == null) return;
            string err;
            if (!RenameCurrentPreset(name, out err)) ShowError(err);
        }

        private void OnDeleteClick(object sender, EventArgs e)
        {
            if (!CanRenameOrDelete) return;
            DialogResult r = MessageBox.Show(this, "Supprimer le préréglage « " + settings.CurrentPreset + " » ?",
                "Supprimer", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            string err;
            if (!DeleteCurrentPreset(out err)) ShowError(err);
        }

        private void OnSettingsClick(object sender, EventArgs e)
        {
            // L'action de démarrage automatique est fournie par l'application (Tâche 13).
            using (SettingsDialog d = new SettingsDialog(settings, engine, SetAutoStartAction))
            {
                d.ShowDialog(this);
            }
            ScheduleSave();
        }

        /// <summary>Action appelée par « Lancer à l'ouverture de session » ; l'application la branche (Tâche 13).</summary>
        public Action<bool> AutoStartAction;

        private void SetAutoStartAction(bool on)
        {
            Action<bool> a = AutoStartAction;
            if (a != null) a(on);
        }

        // ------------------------------------------------------------------ affichage des réglages

        private void LoadControlsFromSettings()
        {
            ChainSettings c = settings.Chain;
            curveEq.SetGains(c.EqGainsDb);
            eqGraph.PreGainDb = c.PreGainDb;
            eqGraph.Invalidate();
            RefreshBands();
            RefreshViewButtons();
            RefreshBypassButtons();
            RefreshCompressorButton();
            pThreshold.Value = c.Compressor.ThresholdDb;
            pRatio.Value = c.Compressor.Ratio;
            pAttack.Value = c.Compressor.AttackMs;
            pRelease.Value = c.Compressor.ReleaseMs;
            pKnee.Value = c.Compressor.KneeDb;
            pMakeup.Value = c.Compressor.MakeupDb;
            pPre.Value = c.PreGainDb;
            pVolume.Value = c.VolumeDb;
            RefreshCompressorGraph();
            SyncPresetCombo();
            UpdatePresetUi();
        }

        private void RefreshBands()
        {
            if (settings.TenBandView)
            {
                bands.Labels = TenLabels;
                bands.Values = GraphicEq.OctaveView(settings.Chain.EqGainsDb);
            }
            else
            {
                bands.Labels = ThirtyOneLabels;
                bands.Values = settings.Chain.EqGainsDb;
            }
        }

        private void RefreshViewButtons()
        {
            btnView31.On = !settings.TenBandView;
            btnView10.On = settings.TenBandView;
        }

        private void RefreshBypassButtons()
        {
            btnRaw.On = engine.Bypass;
            btnTreated.On = !engine.Bypass;
        }

        private void RefreshCompressorGraph()
        {
            if (compGraph != null) compGraph.SetSettings(settings.Chain.Compressor, settings.Chain.VolumeDb, engine.Bypass);
        }

        private void RefreshCompressorButton()
        {
            bool on = settings.Chain.Compressor.Enabled;
            btnCompOn.Text = on ? "Activé" : "Désactivé";
            btnCompOn.On = on;
        }
    }
}
