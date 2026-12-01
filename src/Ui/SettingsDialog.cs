using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using AudioProtheses.Audio;
using AudioProtheses.Settings;

namespace AudioProtheses.Ui
{
    /// <summary>Paramètres : démarrage automatique, remise des haut-parleurs, rappel du montage, diagnostic.</summary>
    public sealed class SettingsDialog : Form
    {
        private readonly AppSettings settings;
        private readonly IEngine engine;
        private readonly Action<bool> setAutoStart;
        private readonly CheckBox autoStartBox;
        private readonly CheckBox autoRestoreBox;
        private readonly TextBox diagBox;
        private bool loading;

        public SettingsDialog(AppSettings s, IEngine engine, Action<bool> setAutoStart)
        {
            if (s == null) throw new ArgumentNullException("s");
            if (engine == null) throw new ArgumentNullException("engine");
            this.settings = s;
            this.engine = engine;
            this.setAutoStart = setAutoStart;

            AutoScaleMode = AutoScaleMode.None;
            Text = "Paramètres";
            Font = Theme.Font;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(660, 590);

            autoStartBox = MakeCheck("Lancer à l'ouverture de session", s.AutoStart, 16);
            autoStartBox.CheckedChanged += OnAutoStartChanged;
            Controls.Add(autoStartBox);

            autoRestoreBox = MakeCheck("Remettre automatiquement les haut-parleurs du PC en sortie par défaut", s.AutoRestoreDefault, 52);
            autoRestoreBox.CheckedChanged += OnAutoRestoreChanged;
            Controls.Add(autoRestoreBox);

            Label note = new Label();
            note.AutoSize = false;
            note.UseMnemonic = false;
            note.SetBounds(16, 96, 628, 112);
            note.BackColor = Theme.Panel;
            note.ForeColor = Theme.Text;
            note.Padding = new Padding(12, 8, 12, 8);
            note.Text = "Montage conseillé : les haut-parleurs du PC restent la sortie par défaut de Windows, et ils sont coupés. "
                + "Dans Teams, choisis le micro et le haut-parleur du PC, pas ceux des prothèses : sinon Windows passe les "
                + "prothèses en mode « mains libres » et le son devient mauvais. AudioProtheses capte le son du PC, "
                + "le règle, puis l'envoie lui-même aux prothèses.";
            Controls.Add(note);

            Label diagTitle = new Label();
            diagTitle.AutoSize = false;
            diagTitle.UseMnemonic = false;
            diagTitle.SetBounds(16, 222, 628, 26);
            diagTitle.Text = "Diagnostic";
            diagTitle.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Regular, GraphicsUnit.Point);
            diagTitle.ForeColor = Theme.Accent;
            diagTitle.BackColor = Theme.Background;
            Controls.Add(diagTitle);

            diagBox = new TextBox();
            diagBox.Multiline = true;
            diagBox.ReadOnly = true;
            diagBox.ScrollBars = ScrollBars.Vertical;
            diagBox.BorderStyle = BorderStyle.FixedSingle;
            diagBox.BackColor = Theme.Panel;
            diagBox.ForeColor = Theme.Text;
            diagBox.Font = new Font("Consolas", 10f, FontStyle.Regular, GraphicsUnit.Point);
            diagBox.SetBounds(16, 250, 628, 276);
            Controls.Add(diagBox);

            DarkButton copy = DarkButton.Make("Copier", 110, OnCopyClick);
            copy.Location = new Point(16, 540);
            Controls.Add(copy);
            DarkButton refresh = DarkButton.Make("Actualiser", 110, delegate(object o, EventArgs e) { RefreshDiagnostic(); });
            refresh.Location = new Point(16 + 110 + 8, 540);
            Controls.Add(refresh);
            DarkButton close = DarkButton.Make("Fermer", 110, null);
            close.Location = new Point(660 - 16 - 110, 540);
            close.DialogResult = DialogResult.Cancel;
            Controls.Add(close);
            CancelButton = close;
            AcceptButton = close;

            RefreshDiagnostic();
        }

        internal CheckBox AutoStartBox { get { return autoStartBox; } }
        internal CheckBox AutoRestoreBox { get { return autoRestoreBox; } }

        public string DiagnosticText { get { return diagBox.Text; } }

        private CheckBox MakeCheck(string text, bool value, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = false;
            c.UseMnemonic = false;
            c.SetBounds(16, y, 628, 30);
            c.ForeColor = Theme.Text;
            c.BackColor = Theme.Background;
            c.Font = Theme.Font;
            c.Checked = value;
            return c;
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (loading) return;
            bool on = autoStartBox.Checked;
            try
            {
                if (setAutoStart != null) setAutoStart(on);
                settings.AutoStart = on;
            }
            catch (Exception ex)
            {
                loading = true;
                autoStartBox.Checked = !on;
                loading = false;
                MessageBox.Show(this, "Impossible de modifier le démarrage automatique : " + ex.Message,
                    "Paramètres", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnAutoRestoreChanged(object sender, EventArgs e)
        {
            if (loading) return;
            bool on = autoRestoreBox.Checked;
            settings.AutoRestoreDefault = on;
            string cand = engine.RestoreCandidateId;
            if (!string.IsNullOrEmpty(cand)) settings.RestoreCandidateId = cand;
            engine.SetAutoRestore(on, settings.RestoreCandidateId);
        }

        private void RefreshDiagnostic()
        {
            diagBox.Text = BuildDiagnostic(engine, settings);
            diagBox.SelectionStart = 0;
            diagBox.SelectionLength = 0;
        }

        private void OnCopyClick(object sender, EventArgs e)
        {
            try { Clipboard.SetText(diagBox.Text); }
            catch (ExternalException)
            {
                MessageBox.Show(this, "Le presse-papiers est occupé : réessaie dans un instant.", "Copier",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ThreadStateException)
            {
                MessageBox.Show(this, "Copie impossible depuis ce fil.", "Copier", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        internal static string BuildDiagnostic(IEngine engine, AppSettings s)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            EngineStats st = null;
            try { st = engine.GetStats(); }
            catch (Exception) { st = null; }

            sb.AppendLine("État : " + engine.State + " : " + (engine.StatusMessage ?? ""));
            sb.AppendLine("Sortie : " + (string.IsNullOrEmpty(s.OutputDeviceName) ? "(aucune)" : s.OutputDeviceName)
                + (string.IsNullOrEmpty(s.OutputDeviceId) ? "" : " [" + s.OutputDeviceId + "]"));
            if (st != null)
            {
                sb.AppendLine("Format : " + (st.Format ?? "(inconnu)"));
                sb.AppendLine("Fréquence : " + st.SampleRate.ToString(inv) + " Hz, " + st.Channels.ToString(inv) + " canaux");
                sb.AppendLine("Latence : " + st.LatencyMs.ToString("F1", inv) + " ms");
                sb.AppendLine("Trames captées : " + st.CapturedFrames.ToString(inv));
                sb.AppendLine("Silences comblés : " + st.SilenceFills.ToString(inv));
                sb.AppendLine("Sauts (dérive) : " + st.Drops.ToString(inv));
                sb.AppendLine("Réduction du compresseur : " + st.CompressorReductionDb.ToString("F1", inv) + " dB");
                sb.AppendLine("Réduction du limiteur : " + st.LimiterReductionDb.ToString("F1", inv) + " dB");
                sb.AppendLine("Sortie en mains libres : " + (st.OutputIsHandsFree ? "oui" : "non"));
                string vol;
                if (!st.OutputVolumeKnown) vol = "inconnu";
                else if (st.OutputMuted) vol = "coupée";
                else vol = Math.Round(st.OutputVolume * 100, MidpointRounding.AwayFromZero).ToString("F0", inv) + " %";
                sb.AppendLine("Volume Windows de la sortie : " + vol);
            }
            else
            {
                sb.AppendLine("Mesures du moteur indisponibles.");
            }
            sb.AppendLine("Windows : " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64 bits)" : " (32 bits)"));
            sb.AppendLine(".NET : " + Environment.Version);
            return sb.ToString();
        }
    }
}
