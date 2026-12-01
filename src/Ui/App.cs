using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using AudioProtheses.Audio;
using AudioProtheses.Settings;

namespace AudioProtheses.Ui
{
    /// <summary>Point d'entrée : instance unique, moteur, fenêtre, icône, boucle de messages.</summary>
    public static class App
    {
        private static bool errorBoxOpen;

        public static int Run(string appDir, bool startMinimized)
        {
            InstallErrorHandlers();
            try { Application.EnableVisualStyles(); }
            catch (Exception) { }
            try { Application.SetCompatibleTextRenderingDefault(false); }
            catch (InvalidOperationException) { }   // déjà fait dans cette session

            using (SingleInstance instance = SingleInstance.TryAcquire())
            {
                if (instance == null)
                {
                    SingleInstance.SignalExisting();
                    return 0;
                }
                RunOwner(appDir, startMinimized, instance);
                return 0;
            }
        }

        private static void RunOwner(string appDir, bool startMinimized, SingleInstance instance)
        {
            string dir = AppSettings.DefaultDir();
            string startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            AppSettings settings = AppSettings.Load(dir);
            // Le raccourci fait foi : la case « Lancer à l'ouverture de session » reflète la réalité.
            settings.AutoStart = StartupShortcut.Exists(startupFolder);
            PresetStore presets = new PresetStore(dir);

            AudioEngine engine = new AudioEngine(TestMode.None);
            engine.SetOutputDevice(settings.OutputDeviceId);
            engine.SetAutoRestore(settings.AutoRestoreDefault, settings.RestoreCandidateId);
            engine.ApplySettings(settings.Chain);
            engine.SetIdleCut(settings.IdleCut, settings.IdleCutSeconds);   // la pause manuelle n'est pas mémorisée : actif

            MainForm form = new MainForm(engine, settings, presets, dir, new Func<System.Collections.Generic.List<OutputDevice>>(DeviceManager.ListOutputs));
            form.AutoStartAction = delegate(bool on) { StartupShortcut.Set(on, appDir, startupFolder); };
            IntPtr handle = form.Handle;   // la poignée existe même si la fenêtre reste cachée : BeginInvoke en dépend

            bool exiting = false;
            bool engineStopped = false;
            Action stopEngine = delegate()
            {
                if (engineStopped) return;   // un seul Stop (il attend jusqu'à 2 s)
                engineStopped = true;
                try { engine.Stop(); } catch (Exception ex) { LogError(ex); }
            };
            TrayController tray = null;
            Action quit = delegate()
            {
                if (exiting) return;
                exiting = true;
                form.AllowClose();
                try { form.FlushSave(); } catch (Exception ex) { LogError(ex); }
                stopEngine();
                if (tray != null) tray.Dispose();
                Application.ExitThread();
            };
            tray = new TrayController(form, engine, presets, quit);

            // Fermeture de la session Windows : la fenêtre se ferme vraiment, on termine proprement.
            form.FormClosed += delegate(object s, FormClosedEventArgs e) { quit(); };

            instance.Listen(delegate()
            {
                if (form.IsDisposed || !form.IsHandleCreated) return;
                try { form.BeginInvoke(new MethodInvoker(delegate() { tray.ShowMainWindow(); })); }
                catch (InvalidOperationException) { }
            }, delegate()
            {
                // Demande de Mettre-a-jour.ps1 : même sortie que « Quitter » (réglages enregistrés, moteur arrêté).
                if (form.IsDisposed || !form.IsHandleCreated) return;
                try { form.BeginInvoke(new MethodInvoker(delegate() { quit(); })); }
                catch (InvalidOperationException) { }
            });

            engine.Start();
            ApplicationContext context = new ApplicationContext();
            if (!startMinimized) form.Show();
            try
            {
                Application.Run(context);
            }
            finally
            {
                try { if (!form.IsDisposed) form.FlushSave(); } catch (Exception ex) { LogError(ex); }
                stopEngine();
                tray.Dispose();
                if (!form.IsDisposed) form.Dispose();
            }
        }

        // ------------------------------------------------------------------ erreurs

        private static void InstallErrorHandlers()
        {
            try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); }
            catch (InvalidOperationException) { }
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                Report(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Report(e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject)));
            };
        }

        private static void Report(Exception ex)
        {
            LogError(ex);
            if (errorBoxOpen) return;
            errorBoxOpen = true;
            try
            {
                MessageBox.Show("AudioProtheses a rencontré une erreur :\n\n" + ex.Message
                    + "\n\nLe détail est dans le fichier erreur.log, dans le dossier " + AppSettings.DefaultDir() + ".",
                    "AudioProtheses", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception) { }
            finally { errorBoxOpen = false; }
        }

        /// <summary>Ajoute l'erreur à erreur.log. Ne lève jamais.</summary>
        public static void LogError(Exception ex)
        {
            try
            {
                string dir = AppSettings.DefaultDir();
                Directory.CreateDirectory(dir);
                string line = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
                    + " " + (ex == null ? "(erreur inconnue)" : ex.ToString()) + Environment.NewLine;
                File.AppendAllText(Path.Combine(dir, "erreur.log"), line, new System.Text.UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }
}
