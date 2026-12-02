using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using AudioProtheses.Audio;
using AudioProtheses.Settings;
using AudioProtheses.Ui;

namespace AudioProtheses.Tests
{
    public static class MainFormTests
    {
        // La fenêtre est créée mais jamais affichée : on appelle ses méthodes publiques, puis Dispose.
        private sealed class Rig : IDisposable
        {
            public readonly string Dir;
            public readonly FakeEngine Engine = new FakeEngine();
            public readonly AppSettings Settings = new AppSettings();
            public readonly PresetStore Presets;
            public readonly MainForm Form;

            public Rig() : this(true) { }

            public Rig(bool systemSoundsToAids)
            {
                Dir = Path.Combine(Path.GetTempPath(), "AudioProthesesTests_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Dir);
                Settings.SystemSoundsToAids = systemSoundsToAids;
                Presets = new PresetStore(Dir);
                Form = new MainForm(Engine, Settings, Presets, Dir, Outputs);
            }

            public void Dispose()
            {
                Form.Dispose();
                try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static List<OutputDevice> Outputs()
        {
            List<OutputDevice> l = new List<OutputDevice>();
            OutputDevice pc = new OutputDevice();
            pc.Id = "id-pc"; pc.Name = "Haut-parleurs (PC)"; pc.IsDefault = true;
            OutputDevice aids = new OutputDevice();
            aids.Id = "id-aids"; aids.Name = "Prothèses (test)";
            l.Add(pc);
            l.Add(aids);
            return l;
        }

        public static void CurveFollowsEngineSampleRate()
        {
            using (Rig r = new Rig())
            {
                Check.Near(r.Form.CurveSampleRate, 48000, 0, "48 kHz tant que le moteur ne dit rien");
                r.Engine.SampleRateValue = 96000;
                r.Form.Tick40();
                Check.Near(r.Form.CurveSampleRate, 96000, 0, "fréquence du moteur");
                r.Engine.SampleRateValue = 0;
                r.Form.Tick40();
                Check.Near(r.Form.CurveSampleRate, 96000, 0, "fréquence inconnue : on garde la dernière");
            }
        }

        private static void Key(System.Windows.Forms.Control c, System.Windows.Forms.Keys k)
        {
            System.Reflection.MethodInfo m = typeof(System.Windows.Forms.Control).GetMethod("OnKeyDown",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            m.Invoke(c, new object[] { new System.Windows.Forms.KeyEventArgs(k) });
        }

        public static void CompressorGraphFollowsSliders()
        {
            using (Rig r = new Rig())
            {
                CompressorGraph g = r.Form.CompressorGraphControl;
                Check.Near(g.ThresholdDb, r.Settings.Chain.Compressor.ThresholdDb, 0, "seuil des réglages au lancement");
                double before = g.OutputAt(-6);
                Key(r.Form.ThresholdSlider, System.Windows.Forms.Keys.Right);
                Check.Near(r.Settings.Chain.Compressor.ThresholdDb, -23, 1e-9, "seuil réglé par le curseur");
                Check.Near(g.ThresholdDb, -23, 1e-9, "le graphe suit le seuil");
                Check.True(g.OutputAt(-6) > before, "seuil plus haut : sortie plus haute à -6 dB");
                double ratioBefore = g.OutputAt(-6);
                Key(r.Form.RatioSlider, System.Windows.Forms.Keys.Right);
                Check.Near(g.Ratio, 3.5, 1e-9, "le graphe suit le taux");
                Check.True(g.OutputAt(-6) < ratioBefore, "taux plus fort : sortie plus basse à -6 dB");
                r.Form.ToggleCompressor();
                Check.True(!g.Active, "compresseur désactivé : graphe en gris");
                Check.Near(g.OutputAt(-6), -6, 1e-9, "désactivé : diagonale");
                r.Form.SelectPreset("Graves +");
                Check.Near(g.ThresholdDb, r.Settings.Chain.Compressor.ThresholdDb, 1e-9, "préréglage chargé : le graphe suit");
                Check.True(g.Active == r.Settings.Chain.Compressor.Enabled, "préréglage chargé : état du compresseur");
            }
        }

        public static void CompressorGraphShowsLiveInputAndHistory()
        {
            using (Rig r = new Rig())
            {
                r.Engine.CompressorInputDb = -18;
                r.Form.Tick40();
                Check.Near(r.Form.CompressorGraphControl.LiveInputDb, -18, 1e-9, "point en direct à l'entrée du compresseur");
                ReductionHistory h = r.Form.ReductionHistoryControl.History;
                Check.Equal(h.Count, 1, "un échantillon par tour de minuterie");
                Check.Near(h.Latest, -3, 1e-9, "réduction du moteur");
                r.Engine.CompressorInputDb = -120;
                for (int i = 0; i < 200; i++) r.Form.Tick40();
                Check.Equal(h.Count, h.Capacity, "historique borné");
                Check.True(r.Form.CompressorGraphControl.LiveInputDb < -60, "silence : le point redescend sous l'échelle");
            }
        }

        public static void CompressorGraphInBypassShowsWhatIsSent()
        {
            using (Rig r = new Rig())
            {
                r.Engine.InPeakDb = -16;
                r.Engine.CompressorInputDb = 0;   // pré-gain et égaliseur forts : le chemin traité, jeté en Brut, est haut
                r.Form.ToggleBypass();
                r.Form.Tick40();
                CompressorGraph g = r.Form.CompressorGraphControl;
                Check.True(g.Bypass && !g.Active, "Brut : courbe grise");
                Check.Near(g.LiveInputDb, -16, 1e-9, "Brut : point sur l'entrée brute, ce qui est réellement envoyé");
                Check.True(!g.LiveLimited, "Brut : point pas « limité » à tort");
                ReductionHistoryGraph h = r.Form.ReductionHistoryControl;
                Check.True(h.Bypass, "Brut : historique grisé");
                Check.Near(h.History.Latest, 0, 0, "Brut : aucune réduction n'agit");
                Check.True(h.AccessibleDescription.Contains("Brut"), "description de l'historique : " + h.AccessibleDescription);
                r.Form.ToggleBypass();
                r.Form.Tick40();
                Check.True(!h.Bypass, "Traité : historique normal");
                Check.Near(h.History.Latest, -3, 1e-9, "Traité : réduction du moteur");
                Check.Near(g.LiveInputDb, 0, 1e-9, "Traité : point à l'entrée du compresseur");
            }
        }

        public static void WindowSizeFitsWorkingArea()
        {
            Size min = new Size(960, 640);
            Rectangle big = new Rectangle(0, 0, 1920, 1040);
            Check.Equal(MainForm.FitMinimumSize(min, big), min, "grand écran : minimum inchangé");
            Rectangle small = new Rectangle(0, 0, 1093, 583);
            Check.Equal(MainForm.FitMinimumSize(min, small), new Size(960, 583), "petit écran : minimum ramené à la zone de travail");
            Check.Equal(MainForm.FitMinimumSize(min, new Rectangle(0, 0, 800, 500)), new Size(800, 500), "écran plus petit que le minimum");
            Rectangle saved = new Rectangle(100, 50, 1100, 900);
            Rectangle fit = MainForm.FitToWorkingArea(saved, min, small);
            Check.True(small.Contains(fit), "fenêtre mémorisée ramenée dans la zone de travail : " + fit);
            Check.Equal(fit.Size, new Size(1093, 583), "taille bornée");
            Rectangle ok = new Rectangle(10, 20, 1100, 760);
            Check.Equal(MainForm.FitToWorkingArea(ok, min, big), ok, "déjà dans l'écran : inchangée");
            Rectangle off = new Rectangle(1500, 900, 1100, 760);
            Rectangle moved = MainForm.FitToWorkingArea(off, min, big);
            Check.True(big.Contains(moved) && moved.Size == off.Size, "débordant : déplacée sans être réduite : " + moved);
            Check.Equal(MainForm.FitToWorkingArea(new Rectangle(0, 0, 500, 300), min, big).Size, min, "trop petite : agrandie au minimum");
        }

        public static void SelectPresetAppliesChain()
        {
            using (Rig r = new Rig())
            {
                r.Form.SelectPreset("Graves +");
                Check.Near(r.Engine.LastSettings.EqGainsDb[7], 8, 1e-9, "bande 7 reçue par le moteur");
                Check.Equal(r.Form.PresetDisplayName, "Graves +", "nom affiché");
                Check.True(!r.Settings.PresetModified, "préréglage non modifié");
            }
        }

        public static void EditMarksModified()
        {
            using (Rig r = new Rig())
            {
                r.Form.SetBandGain(17, 3);
                Check.True(r.Form.PresetDisplayName.EndsWith("(modifié)"), "nom se termine par (modifié) : " + r.Form.PresetDisplayName);
                Check.Near(r.Engine.LastSettings.EqGainsDb[17], 3, 1e-9, "bande 17 reçue par le moteur");
            }
        }

        public static void OctaveEditMovesThreeBands()
        {
            using (Rig r = new Rig())
            {
                r.Form.SetTenBandView(true);
                r.Form.SetOctaveGain(5, 6);
                double[] g = r.Engine.LastSettings.EqGainsDb;
                Check.Near(g[16], 6, 1e-9, "bande 16");
                Check.Near(g[17], 6, 1e-9, "bande 17");
                Check.Near(g[18], 6, 1e-9, "bande 18");
                Check.Near(g[15], 0, 1e-9, "bande 15");
                Check.Near(g[19], 0, 1e-9, "bande 19");
                Check.True(r.Settings.TenBandView, "vue 10 bandes mémorisée");
            }
        }

        public static void BypassToggles()
        {
            using (Rig r = new Rig())
            {
                r.Form.ToggleBypass();
                Check.True(r.Engine.Bypass, "contourné après le premier appel");
                r.Form.ToggleBypass();
                Check.True(!r.Engine.Bypass, "traité après le second appel");
            }
        }

        public static void SettingsSavedAfterDebounce()
        {
            using (Rig r = new Rig())
            {
                r.Form.SetBandGain(0, -3);
                r.Form.FlushSave();
                AppSettings back = AppSettings.Load(r.Dir);
                Check.Near(back.Chain.EqGainsDb[0], -3, 1e-9, "bande 0 relue");
                Check.True(back.PresetModified, "modifié relu");
            }
        }

        public static void SelectOutputForwardsToEngine()
        {
            using (Rig r = new Rig())
            {
                r.Form.SelectOutput("id-aids");
                Check.Equal(r.Engine.OutputId, "id-aids", "identifiant reçu par le moteur");
                Check.Equal(r.Settings.OutputDeviceId, "id-aids", "identifiant mémorisé");
                Check.Equal(r.Settings.OutputDeviceName, "Prothèses (test)", "nom repris de la liste");
            }
        }

        public static void PresetBuiltInCannotBeRenamed()
        {
            using (Rig r = new Rig())
            {
                Check.True(!r.Form.CanRenameOrDelete, "Renommer et Supprimer grisés sur « Plat »");
                string err;
                Check.True(!r.Form.RenameCurrentPreset("Autre", out err), "renommage refusé");
                Check.True(!string.IsNullOrEmpty(err), "message d'erreur en français");
                Check.True(!r.Form.DeleteCurrentPreset(out err), "suppression refusée");
                Check.Equal(r.Form.PresetDisplayName, "Plat", "nom inchangé");
            }
        }

        public static void PresetSaveRenameDelete()
        {
            using (Rig r = new Rig())
            {
                string err;
                r.Form.SetBandGain(3, 4);
                Check.True(r.Form.SavePresetAs("Mon réglage", out err), "enregistrement : " + err);
                Check.Equal(r.Form.PresetDisplayName, "Mon réglage", "nom affiché après enregistrement");
                Preset p = r.Presets.Find("Mon réglage");
                Check.True(p != null, "préréglage retrouvé");
                Check.Near(p.Chain.EqGainsDb[3], 4, 1e-9, "gain enregistré");
                Check.True(r.Form.CanRenameOrDelete, "Renommer et Supprimer actifs sur un préréglage perso");

                Check.True(r.Form.RenameCurrentPreset("Soirée", out err), "renommage : " + err);
                Check.Equal(r.Form.PresetDisplayName, "Soirée", "nom affiché après renommage");
                Check.True(r.Presets.Find("Mon réglage") == null, "ancien nom disparu");

                Check.True(!r.Form.SavePresetAs("Plat", out err), "nom d'un préréglage fourni refusé");
                Check.True(r.Form.DeleteCurrentPreset(out err), "suppression : " + err);
                Check.Equal(r.Form.PresetDisplayName, "Plat", "retour sur Plat");
                Check.True(r.Presets.Find("Soirée") == null, "préréglage supprimé");
            }
        }

        public static void EditsDoNotReadPresetsFromDisk()
        {
            using (Rig r = new Rig())
            {
                string err;
                r.Form.SetBandGain(3, 4);
                Check.True(r.Form.SavePresetAs("Mon réglage", out err), "enregistrement : " + err);
                // Sans le dossier des préréglages, toute lecture disque verrait un préréglage absent.
                Directory.Delete(Path.Combine(r.Dir, "presets"), true);
                for (int i = 0; i < 20; i++) r.Form.SetBandGain(i, (i % 5) - 2);
                Check.True(r.Form.CanRenameOrDelete, "Renommer et Supprimer gardent leur état (personnel)");
                Check.True(r.Form.PresetDisplayName.EndsWith("(modifié)"), "nom modifié");

                r.Form.SelectPreset("Graves +");
                Directory.CreateDirectory(Path.Combine(r.Dir, "presets"));
                Directory.Delete(Path.Combine(r.Dir, "presets"), true);
                for (int i = 0; i < 20; i++) r.Form.SetBandGain(i, 1);
                Check.True(!r.Form.CanRenameOrDelete, "Renommer et Supprimer restent grisés (fourni)");
            }
        }

        public static void PreviewExitsLoopWhenHidden()
        {
            using (Rig r = new Rig())
            {
                int exits = 0;
                Preview.ExitWhenHidden(r.Form, delegate { exits++; });
                // Fenêtre transparente, hors barre des tâches, le temps du test.
                r.Form.ShowInTaskbar = false;
                r.Form.Opacity = 0;
                r.Form.Show();
                Check.Equal(exits, 0, "pas de sortie tant que la fenêtre est visible");
                r.Form.Close();   // CloseReason.UserClosing : la fenêtre se cache au lieu de se fermer
                Check.True(!r.Form.Visible, "fenêtre cachée par la croix");
                Check.True(!r.Form.IsDisposed, "fenêtre non détruite");
                Check.Equal(exits, 1, "sortie de boucle demandée une fois");
            }
        }

        public static void HiddenFormStopsTimer()
        {
            using (Rig r = new Rig())
            {
                Check.True(!r.Form.UiTimerRunning, "minuteur arrêté tant que la fenêtre n'est pas affichée");
                r.Form.UpdateTimerState(true);
                Check.True(r.Form.UiTimerRunning, "minuteur lancé à l'affichage");
                r.Form.UpdateTimerState(false);
                Check.True(!r.Form.UiTimerRunning, "minuteur arrêté quand la fenêtre est cachée");
            }
        }

        public static void SettingsDialogDiagnosticHasVersions()
        {
            AppSettings s = new AppSettings();
            using (SettingsDialog d = new SettingsDialog(s, new FakeEngine(), delegate(bool on) { }))
            {
                Check.True(d.DiagnosticText.Contains("Windows"), "version de Windows");
                Check.True(d.DiagnosticText.Contains(".NET"), "version de .NET");
                Check.True(d.DiagnosticText.Contains("48000"), "fréquence d'échantillonnage");
            }
        }

        public static void OutputVolumeWarningText()
        {
            string muted = MainForm.OutputVolumeWarning(true, true, 0.8);
            Check.True(muted != null && muted.Contains("est coupée dans Windows"), "coupée : « est coupée »");
            Check.True(muted.Contains("tu n'entends rien") && muted.Contains("réactive le son"), "coupée : consigne complète");
            string zero = MainForm.OutputVolumeWarning(true, false, 0.0);
            Check.True(zero != null && zero.Contains("est à 0 dans Windows"), "volume 0 : « est à 0 »");
            Check.True(MainForm.OutputVolumeWarning(true, false, 0.004) != null, "volume 0,4 % (affiché 0 %) : avertissement");
            Check.True(MainForm.OutputVolumeWarning(true, false, 0.01f) == null, "volume 1 % (affiché 1 %) : rien, pas de contradiction avec le diagnostic");
            Check.True(MainForm.OutputVolumeWarning(true, false, 0.005) == null, "volume 0,5 % (affiché 1 %) : rien");
            Check.True(MainForm.OutputVolumeWarning(true, false, 1.0) == null, "volume normal : rien");
            Check.True(MainForm.OutputVolumeWarning(false, true, -1) == null, "inconnu : rien, même si le drapeau dit coupé");
            Check.True(MainForm.OutputVolumeWarning(false, false, 0) == null, "inconnu à 0 : rien");
        }

        public static void MutedOutputShowsBannerThenClears()
        {
            using (Rig r = new Rig())
            {
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "pas de bandeau quand le son passe");
                r.Engine.OutputMuted = true;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("est coupée"), "bandeau présent après un tick");
                r.Engine.OutputMuted = false;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "bandeau disparu une fois le son rétabli");
                r.Engine.OutputVolume = 0;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("est à 0"), "bandeau à volume 0");
                r.Engine.OutputVolumeKnown = false;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "volume inconnu : pas de bandeau");
            }
        }

        public static void MutedBannerBeatsHandsFreeBanner()
        {
            using (Rig r = new Rig())
            {
                r.Engine.OutputIsHandsFree = true;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("mains libres"), "mains libres seul : bandeau mains libres");
                r.Engine.OutputMuted = true;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("est coupée"), "coupée et mains libres : « coupée » gagne : " + r.Form.BannerText);
                r.Engine.OutputMuted = false;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("mains libres"), "son rétabli : retour au bandeau mains libres");
            }
        }

        public static void NoVolumeBannerWhenNotRunning()
        {
            using (Rig r = new Rig())
            {
                r.Engine.OutputMuted = true;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null, "Running et coupée : bandeau");
                r.Engine.StateValue = EngineState.WaitingForDevice;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "WaitingForDevice : pas de bandeau malgré la valeur périmée : " + r.Form.BannerText);
                r.Engine.StateValue = EngineState.Stopped;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "Stopped : pas de bandeau");
                r.Engine.StateValue = EngineState.Running;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null, "Running de nouveau : bandeau");
            }
        }

        public static void TrayBalloonFiresOncePerTransition()
        {
            EngineStats ok = new EngineStats(); ok.OutputVolumeKnown = true; ok.OutputVolume = 1;
            EngineStats muted = new EngineStats(); muted.OutputVolumeKnown = true; muted.OutputMuted = true; muted.OutputVolume = 0.7;
            EngineStats zero = new EngineStats(); zero.OutputVolumeKnown = true; zero.OutputVolume = 0;
            EngineStats unknown = new EngineStats();
            bool w = false;
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, ok, ref w) == null && !w, "son normal : rien");
            string t = TrayController.VolumeAlertStep(EngineState.Running, muted, ref w);
            Check.True(t != null && t.Contains("est coupée") && w, "passage à coupée : une bulle avec le texte du bandeau");
            for (int i = 0; i < 5; i++)
                Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) == null && w, "toujours coupée : pas de nouvelle bulle (" + i + ")");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, zero, ref w) == null && w, "coupée puis à 0 : même passage, pas de bulle");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, ok, ref w) == null && !w, "son rétabli : rien, état remis à zéro");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) != null, "nouvelle coupure : nouvelle bulle");
            Check.True(TrayController.VolumeAlertStep(EngineState.WaitingForDevice, muted, ref w) == null && !w, "hors Running : rien, état remis à zéro");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) != null, "retour en Running toujours coupée : bulle");
            // Inconnu ou absent n'est pas « vu non coupée » : l'alerte n'est pas réarmée.
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, unknown, ref w) == null && w, "inconnu : rien, alerte non réarmée");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, null, ref w) == null && w, "mesures absentes : rien, alerte non réarmée");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, ok, ref w) == null && !w, "vue non coupée : réarmée");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, unknown, ref w) == null && !w, "inconnu sans alerte : rien");
            Check.Equal(TrayController.TipText(EngineState.Running, "Envoi vers X", true), "AudioProtheses — Sortie coupée dans Windows", "infobulle de l'icône");
            Check.Equal(TrayController.TipText(EngineState.Running, "Envoi vers X", false), "AudioProtheses — Envoi vers X", "infobulle normale");
        }

        public static void DiagnosticShowsWindowsVolume()
        {
            AppSettings s = new AppSettings();
            FakeEngine e = new FakeEngine();
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Volume Windows de la sortie : 100 %"), "100 %");
            e.OutputMuted = true;
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Volume Windows de la sortie : coupée"), "coupée");
            e.OutputVolumeKnown = false;
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Volume Windows de la sortie : inconnu"), "inconnu");
        }

        public static void PauseButtonTogglesEngine()
        {
            using (Rig r = new Rig())
            {
                Check.True(!r.Engine.OutputPaused, "actif au lancement (pause non mémorisée)");
                Check.Equal(r.Form.PauseButtonText, "Prothèses : actives", "texte du bouton au lancement");
                Check.True(r.Form.PauseButtonAccessibleName.Contains("actives"), "nom accessible : " + r.Form.PauseButtonAccessibleName);
                r.Form.ToggleOutputPause();
                Check.True(r.Engine.OutputPaused, "moteur en pause");
                Check.Equal(r.Form.PauseButtonText, "Prothèses : en pause", "texte du bouton en pause");
                Check.True(r.Form.PauseButtonAccessibleName.Contains("en pause"), "nom accessible en pause");
                r.Form.Tick40();
                Check.Equal(r.Form.StatusText, AudioEngine.MsgPaused, "ligne d'état en pause");
                r.Form.ToggleOutputPause();
                Check.True(!r.Engine.OutputPaused, "moteur réactivé");
                Check.Equal(r.Form.PauseButtonText, "Prothèses : actives", "texte du bouton réactivé");
                r.Engine.StateValue = EngineState.Idle;
                r.Form.Tick40();
                Check.True(r.Form.StatusText.StartsWith("En veille (pas de son)"), "ligne d'état en veille : " + r.Form.StatusText);
                Check.Equal(r.Form.PauseButtonText, "Prothèses : actives", "la veille n'est pas une pause");
            }
        }

        public static void PauseAndIdleHideBanners()
        {
            using (Rig r = new Rig())
            {
                r.Engine.OutputMuted = true;
                r.Engine.OutputIsHandsFree = true;
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null, "actif et coupée : bandeau");
                r.Form.ToggleOutputPause();
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "pause : aucun bandeau : " + r.Form.BannerText);
                r.Form.ToggleOutputPause();
                r.Form.Tick40();
                Check.True(r.Form.BannerText != null && r.Form.BannerText.Contains("est coupée"), "de nouveau actif : bandeau");
            }
        }

        // Sortie coupée dans Windows et appel avec des silences : chaque cycle veille → son ne relance pas la bulle.
        public static void IdleCycleDoesNotRearmVolumeBalloon()
        {
            EngineStats muted = new EngineStats(); muted.OutputVolumeKnown = true; muted.OutputMuted = true; muted.RenderOpen = true;
            EngineStats closed = new EngineStats();   // rendu fermé : volume inconnu
            EngineStats ok = new EngineStats(); ok.OutputVolumeKnown = true; ok.OutputVolume = 1; ok.RenderOpen = true;
            bool w = false;
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) != null, "première coupure : bulle");
            for (int cycle = 0; cycle < 5; cycle++)
            {
                Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) == null, "fondu de sortie, cycle " + cycle);
                Check.True(TrayController.VolumeAlertStep(EngineState.Idle, closed, ref w) == null && w, "veille : alerte gardée, cycle " + cycle);
                Check.True(TrayController.VolumeAlertStep(EngineState.Running, closed, ref w) == null && w, "réveil, volume pas encore lu, cycle " + cycle);
                Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) == null, "réveil toujours coupée : pas de nouvelle bulle, cycle " + cycle);
            }
            Check.True(TrayController.VolumeAlertStep(EngineState.Paused, closed, ref w) == null && w, "pause : alerte gardée");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) == null, "fin de pause toujours coupée : pas de bulle");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, ok, ref w) == null && !w, "son rétabli : réarmée");
            Check.True(TrayController.VolumeAlertStep(EngineState.Running, muted, ref w) != null, "nouvelle coupure : bulle");
        }

        public static void IdleCycleKeepsBannerSteady()
        {
            using (Rig r = new Rig())
            {
                r.Engine.OutputMuted = true;
                r.Form.Tick40();
                string text = r.Form.BannerText;
                Check.True(text != null && text.Contains("est coupée"), "actif et coupée : bandeau");
                for (int cycle = 0; cycle < 3; cycle++)
                {
                    r.Engine.StateValue = EngineState.Idle;     // le faux moteur publie alors un volume inconnu, comme le vrai
                    r.Form.Tick40();
                    Check.Equal(r.Form.BannerText, text, "veille : le bandeau reste, cycle " + cycle);
                    r.Engine.StateValue = EngineState.Running;
                    r.Form.Tick40();
                    Check.Equal(r.Form.BannerText, text, "réveil : le bandeau reste, cycle " + cycle);
                }
                r.Engine.OutputMuted = false;
                r.Engine.StateValue = EngineState.Idle;
                r.Form.Tick40();
                Check.Equal(r.Form.BannerText, text, "veille : on ne sait pas encore que le son est rétabli");
                r.Engine.StateValue = EngineState.Running;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "réveil, son rétabli : bandeau parti");
                r.Engine.OutputMuted = true;
                r.Engine.StateValue = EngineState.Idle;
                r.Form.Tick40();
                Check.True(r.Form.BannerText == null, "coupée pendant la veille : le bandeau n'apparaît pas en veille");
            }
        }

        public static void IdleCutSettingReachesEngine()
        {
            using (Rig r = new Rig())
            {
                Check.True(r.Engine.IdleCutOn, "coupure sans son transmise au moteur (activée par défaut)");
                Check.Equal(r.Engine.IdleCutSeconds, 3, "durée transmise au moteur");
            }
        }

        public static void TrayTextsForPauseAndIdle()
        {
            Check.Equal(TrayController.TipText(EngineState.Paused, AudioEngine.MsgPaused, false),
                "AudioProtheses — En pause : rien n'est envoyé aux prothèses", "infobulle en pause");
            Check.True(TrayController.TipText(EngineState.Idle, AudioEngine.MsgIdle, false).StartsWith("AudioProtheses — En veille (pas de son)"),
                "infobulle en veille");
            Check.True(TrayController.TipText(EngineState.Paused, AudioEngine.MsgPaused, false).Length <= 63, "infobulle ≤ 63 caractères");
            Check.True(TrayController.TipText(EngineState.Idle, AudioEngine.MsgIdle, false).Length <= 63, "infobulle veille ≤ 63 caractères");
            Check.Equal(TrayController.PauseMenuText(false), "Mettre les prothèses en pause", "menu, actif");
            Check.Equal(TrayController.PauseMenuText(true), "Réactiver les prothèses", "menu, en pause");
            EngineStats muted = new EngineStats(); muted.OutputVolumeKnown = true; muted.OutputMuted = true;
            bool w = false;
            Check.True(TrayController.VolumeAlertStep(EngineState.Paused, muted, ref w) == null && !w, "pause : pas de bulle « coupée »");
            Check.True(TrayController.VolumeAlertStep(EngineState.Idle, muted, ref w) == null && !w, "veille : pas de bulle « coupée »");
            Check.Equal(TrayController.TipFor(EngineState.Idle, AudioEngine.MsgIdle, true), TrayController.TipText(EngineState.Idle, AudioEngine.MsgIdle, false),
                "veille : l'infobulle dit « veille », pas « sortie coupée »");
            Check.Equal(TrayController.TipFor(EngineState.Running, "x", true), "AudioProtheses — Sortie coupée dans Windows", "actif et coupée : infobulle « coupée »");
            Check.True(!TrayController.IsProblem(EngineState.Paused), "pause : pas une alerte (pas de bulle)");
            Check.True(!TrayController.IsProblem(EngineState.Idle), "veille : pas une alerte (pas de bulle)");
            Check.True(TrayController.IsProblem(EngineState.WaitingForDevice), "attente : alerte");
            Check.True(Theme.ForState(EngineState.Paused) == Theme.Muted, "pause : gris");
            Check.True(Theme.ForState(EngineState.Idle) == Theme.Accent, "veille : bleu");
        }

        public static void SettingsDialogIdleCut()
        {
            AppSettings s = new AppSettings();
            FakeEngine e = new FakeEngine();
            using (SettingsDialog d = new SettingsDialog(s, e, delegate(bool on) { }))
            {
                Check.True(d.IdleCutBox.Checked, "case cochée par défaut");
                Check.True(d.IdleCutBox.Text.Contains("Couper l'envoi quand il n'y a pas de son"), "libellé");
                Check.Near((double)d.IdleSecondsBox.Value, 3, 0, "3 s par défaut");
                Check.Near((double)d.IdleSecondsBox.Minimum, 1, 0, "minimum 1 s");
                Check.Near((double)d.IdleSecondsBox.Maximum, 60, 0, "maximum 60 s");
                d.IdleCutBox.Checked = false;
                Check.True(!s.IdleCut && !e.IdleCutOn, "décochée : réglage et moteur");
                Check.True(!d.IdleSecondsBox.Enabled, "durée grisée quand la case est décochée");
                d.IdleCutBox.Checked = true;
                d.IdleSecondsBox.Value = 5;
                Check.Equal(s.IdleCutSeconds, 5, "durée mémorisée");
                Check.True(e.IdleCutOn && e.IdleCutSeconds == 5, "durée transmise au moteur");
            }
        }

        public static void DiagnosticShowsSendingState()
        {
            AppSettings s = new AppSettings();
            FakeEngine e = new FakeEngine();
            string t = SettingsDialog.BuildDiagnostic(e, s);
            Check.True(t.Contains("Envoi vers les prothèses : actif"), "actif : " + t);
            Check.True(t.Contains("Coupure quand il n'y a pas de son : oui, après 3 s"), "réglage de veille");
            e.OutputPaused = true;
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Envoi vers les prothèses : En pause"), "en pause");
            e.OutputPaused = false;
            e.StateValue = EngineState.Idle;
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Envoi vers les prothèses : En veille (pas de son)"), "en veille");
            s.IdleCut = false;
            Check.True(SettingsDialog.BuildDiagnostic(e, s).Contains("Coupure quand il n'y a pas de son : non"), "veille désactivée");
        }

        public static void SystemSoundsButtonTogglesAndPersists()
        {
            using (Rig r = new Rig())
            {
                Check.True(r.Engine.SetSystemSoundsCount >= 1 && r.Engine.SystemSoundsToAids, "réglage « oui » transmis au moteur à l'ouverture");
                Check.True(r.Form.SystemSoundsToAids, "oui par défaut");
                Check.Equal(r.Form.SystemSoundsButtonText, "Sons Windows : entendus", "texte du bouton");
                Check.True(r.Form.SystemSoundsButtonAccessibleName.Contains("entendus"), "nom accessible");
                Check.True(r.Form.SystemSoundsButtonAccessibleDescription.Contains("haut-parleurs"), "description accessible");

                r.Form.ToggleSystemSounds();
                Check.True(!r.Engine.SystemSoundsToAids, "moteur : sons de Windows coupés");
                Check.True(!r.Settings.SystemSoundsToAids, "réglage mémorisé");
                Check.Equal(r.Form.SystemSoundsButtonText, "Sons Windows : coupés", "texte du bouton, coupés");
                Check.True(r.Form.SystemSoundsButtonAccessibleName.Contains("coupés"), "nom accessible, coupés");
                r.Form.FlushSave();
                Check.True(!AppSettings.Load(r.Dir).SystemSoundsToAids, "réglage enregistré dans settings.ini");

                r.Form.ToggleSystemSounds();
                Check.True(r.Engine.SystemSoundsToAids && r.Settings.SystemSoundsToAids, "retour à « oui »");
            }
        }

        public static void SavedSystemSoundsSettingReachesEngine()
        {
            using (Rig r = new Rig(false))
            {
                Check.True(!r.Engine.SystemSoundsToAids, "réglage « non » mémorisé transmis au moteur à l'ouverture");
                Check.Equal(r.Form.SystemSoundsButtonText, "Sons Windows : coupés", "bouton à l'ouverture");
            }
        }

        public static void StatusShowsSystemSoundCut()
        {
            using (Rig r = new Rig())
            {
                r.Form.ToggleSystemSounds();
                r.Engine.SystemSoundCutValue = true;
                r.Form.Tick40();
                Check.Equal(r.Form.StatusText, MainForm.SystemSoundCutStatus, "ligne d'état pendant un son de Windows");
                r.Engine.SystemSoundCutValue = false;
                r.Form.Tick40();
                Check.Equal(r.Form.StatusText, "Moteur factice", "ligne d'état après le son");
                r.Engine.SystemSoundCutValue = true;
                r.Engine.OutputPaused = true;
                r.Form.Tick40();
                Check.Equal(r.Form.StatusText, AudioEngine.MsgPaused, "en pause : la pause l'emporte");
            }
        }

        public static void TrayMenuItemForSystemSounds()
        {
            using (Rig r = new Rig())
            {
                System.Windows.Forms.ToolStripMenuItem it = TrayController.MakeSystemSoundsItem(r.Form);
                Check.Equal(it.Text, "Sons de Windows dans les prothèses", "libellé du menu");
                TrayController.RefreshSystemSoundsItem(it, r.Form);
                Check.True(it.Checked, "cochée par défaut");
                it.PerformClick();
                Check.True(!r.Engine.SystemSoundsToAids && !r.Settings.SystemSoundsToAids, "clic : sons de Windows coupés");
                TrayController.RefreshSystemSoundsItem(it, r.Form);
                Check.True(!it.Checked, "décochée");
                Check.Equal(r.Form.SystemSoundsButtonText, "Sons Windows : coupés", "le bouton de la fenêtre suit");
                it.Dispose();
            }
        }

        public static void SettingsDialogSystemSounds()
        {
            AppSettings s = new AppSettings();
            FakeEngine e = new FakeEngine();
            using (SettingsDialog d = new SettingsDialog(s, e, delegate(bool on) { }))
            {
                Check.True(d.SystemSoundsBox.Checked, "cochée par défaut");
                Check.True(d.SystemSoundsBox.Text.Contains("sons de Windows"), "libellé : " + d.SystemSoundsBox.Text);
                d.SystemSoundsBox.Checked = false;
                Check.True(!s.SystemSoundsToAids && !e.SystemSoundsToAids, "décochée : réglage et moteur");
            }
        }

        public static void DiagnosticShowsSystemSounds()
        {
            AppSettings s = new AppSettings();
            FakeEngine e = new FakeEngine();
            string t = SettingsDialog.BuildDiagnostic(e, s);
            Check.True(t.Contains("Sons de Windows dans les prothèses : oui"), "oui : " + t);
            Check.True(!t.Contains("Session « Sons système »"), "rien d'autre quand c'est oui");
            s.SystemSoundsToAids = false;
            e.SystemSoundsToAids = false;
            t = SettingsDialog.BuildDiagnostic(e, s);
            Check.True(t.Contains("Sons de Windows dans les prothèses : non"), "non : " + t);
            Check.True(t.Contains("Session « Sons système » : introuvable"), "session introuvable : " + t);
            Check.True(t.Contains("Avance de la coupure sur le son : pas encore mesurée"), "pas de mesure : " + t);
            e.SystemSoundSessionFoundValue = true;
            e.SystemSoundCutsValue = 4;
            e.SystemSoundLastLeadMsValue = 21;
            e.SystemSoundMinLeadMsValue = 10;
            e.SystemSoundLeadMeasuresValue = 3;
            t = SettingsDialog.BuildDiagnostic(e, s);
            Check.True(t.Contains("Session « Sons système » : trouvée"), "trouvée : " + t);
            Check.True(t.Contains("Sons de Windows coupés : 4"), "compteur : " + t);
            Check.True(t.Contains("Avance de la coupure sur le son : dernière 21 ms, minimum 10 ms (3 mesures, 0 en retard)"), "avance : " + t);
        }

        public static void SettingsDialogAutoStartAndRestore()
        {
            AppSettings s = new AppSettings();
            bool started = false;
            using (SettingsDialog d = new SettingsDialog(s, new FakeEngine(), delegate(bool on) { started = on; }))
            {
                d.AutoStartBox.Checked = true;
                Check.True(started, "action de démarrage automatique appelée");
                Check.True(s.AutoStart, "AutoStart mémorisé");
                Check.True(d.AutoRestoreBox.Checked, "remise automatique cochée par défaut");
                d.AutoRestoreBox.Checked = false;
                Check.True(!s.AutoRestoreDefault, "AutoRestoreDefault mémorisé");
            }
        }
    }
}
