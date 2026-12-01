using System;
using System.Collections.Generic;
using AudioProtheses.Audio;

namespace AudioProtheses.Tests
{
    public static class SupervisorTests
    {
        private static DeviceSnapshot Snap(string def, string output, bool present)
        {
            DeviceSnapshot s = new DeviceSnapshot();
            s.DefaultOutputId = def;
            s.OutputId = output;
            s.OutputPresent = present;
            return s;
        }

        public static void MissingOutputWaits()
        {
            Check.Equal(Supervisor.Decide(Snap("spk", "", true), "spk", true, "spk", false), SupervisorAction.WaitForDevice, "OutputId vide");
            Check.Equal(Supervisor.Decide(Snap("spk", null, true), "spk", true, "spk", false), SupervisorAction.WaitForDevice, "OutputId null");
            Check.Equal(Supervisor.Decide(Snap("spk", "aids", false), "spk", true, "spk", false), SupervisorAction.WaitForDevice, "sortie absente");
        }

        public static void DefaultIsAidsRestores()
        {
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, "spk", false), SupervisorAction.RestoreDefault, "restauration");
            Check.Equal(Supervisor.Decide(Snap("AIDS", "aids", true), "aids", true, "spk", false), SupervisorAction.RestoreDefault, "casse ignorée");
        }

        public static void RestoreFailedPreventsLoop()
        {
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, "spk", true), SupervisorAction.PreventLoop, "restauration échouée");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", false, "spk", false), SupervisorAction.PreventLoop, "autoRestore désactivé");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, "", false), SupervisorAction.PreventLoop, "sans candidat");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, null, false), SupervisorAction.PreventLoop, "candidat null");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, "aids", false), SupervisorAction.PreventLoop, "candidat = prothèses");
        }

        public static void DefaultChangedRestartsCapture()
        {
            Check.Equal(Supervisor.Decide(Snap("hdmi", "aids", true), "spk", true, "spk", false), SupervisorAction.StartOrRestart, "défaut changé");
            Check.Equal(Supervisor.Decide(Snap("spk", "aids", true), null, true, "spk", false), SupervisorAction.StartOrRestart, "rien capturé (null)");
            Check.Equal(Supervisor.Decide(Snap("spk", "aids", true), "", true, "spk", false), SupervisorAction.StartOrRestart, "rien capturé (vide)");
            Check.Equal(Supervisor.Decide(Snap("", "aids", true), "spk", true, "spk", false), SupervisorAction.WaitForDevice, "défaut vide");
        }

        public static void SteadyStateNone()
        {
            Check.Equal(Supervisor.Decide(Snap("spk", "aids", true), "spk", true, "spk", false), SupervisorAction.None, "stable");
            Check.Equal(Supervisor.Decide(Snap("SPK", "aids", true), "spk", true, "spk", false), SupervisorAction.None, "stable, casse ignorée");
        }

        public static void DecideRejectsNull()
        {
            bool threw = false;
            try { Supervisor.Decide(null, "spk", true, "spk", false); }
            catch (ArgumentNullException) { threw = true; }
            Check.True(threw, "now null refusé");
        }

        public static void CandidateTracksLastNonAidDefault()
        {
            string c = null;
            c = Supervisor.NextRestoreCandidate(c, Snap("spk", "aids", true));
            Check.Equal(c, "spk", "premier défaut");
            c = Supervisor.NextRestoreCandidate(c, Snap("aids", "aids", true));
            Check.Equal(c, "spk", "défaut = prothèses : inchangé");
            c = Supervisor.NextRestoreCandidate(c, Snap("hdmi", "aids", true));
            Check.Equal(c, "hdmi", "nouveau défaut");
            c = Supervisor.NextRestoreCandidate(c, Snap("", "aids", true));
            Check.Equal(c, "hdmi", "défaut vide : inchangé");
            c = Supervisor.NextRestoreCandidate(c, Snap("AIDS", "aids", true));
            Check.Equal(c, "hdmi", "prothèses (casse) : inchangé");
            Check.Equal(Supervisor.NextRestoreCandidate("x", null), "x", "now null");
        }

        private static OutputDevice Dev(string id, string name, bool handsFree)
        {
            OutputDevice d = new OutputDevice();
            d.Id = id;
            d.Name = name;
            d.IsHandsFree = handsFree;
            return d;
        }

        private const string HandsFreeName = "Casque (Phonak Hands-Free AG Audio)";

        public static void CandidateSkipsHandsFreeDefault()
        {
            DeviceSnapshot s = Snap("hf", "aids", true);
            s.DefaultOutputName = HandsFreeName;
            Check.Equal(Supervisor.NextRestoreCandidate("spk", s), "spk", "défaut mains libres : inchangé");
            s.DefaultOutputName = null;
            Check.Equal(Supervisor.NextRestoreCandidate("spk", s), "hf", "nom inconnu : mémorisé, filtré au choix");
            s.DefaultOutputName = "Haut-parleurs (Realtek(R) Audio)";
            Check.Equal(Supervisor.NextRestoreCandidate("spk", s), "hf", "nom ordinaire : mémorisé");
        }

        public static void FirstLaunchFallsBackToSpeakers()
        {
            // Premier lancement : le candidat mémorisé est l'ID des prothèses (rien n'était choisi).
            List<OutputDevice> active = new List<OutputDevice>();
            active.Add(Dev("aids", "Écouteurs (Phonak)", false));
            active.Add(Dev("spk", "Haut-parleurs (Realtek(R) Audio)", false));
            string target = Supervisor.ChooseRestoreTarget("aids", "aids", active);
            Check.Equal(target, "spk", "haut-parleurs choisis");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, target, false),
                SupervisorAction.RestoreDefault, "remise des haut-parleurs");
            Check.Equal(Supervisor.ChooseRestoreTarget("AIDS", "aids", active), "spk", "casse ignorée");
        }

        public static void AbsentCandidateFallsBackToFirstActive()
        {
            // Station d'accueil absente : son ID mémorisé n'est plus dans la liste active.
            List<OutputDevice> active = new List<OutputDevice>();
            active.Add(Dev("aids", "Écouteurs (Phonak)", false));
            active.Add(Dev("hf", HandsFreeName, true));
            active.Add(Dev("spk", "Haut-parleurs (Realtek(R) Audio)", false));
            active.Add(Dev("hdmi", "Écran HDMI", false));
            Check.Equal(Supervisor.ChooseRestoreTarget("dock", "aids", active), "spk", "première sortie convenable");
            Check.Equal(Supervisor.ChooseRestoreTarget(null, "aids", active), "spk", "sans candidat mémorisé");
            Check.Equal(Supervisor.ChooseRestoreTarget("", "aids", active), "spk", "candidat vide");
        }

        public static void OnlyHandsFreeLeftPreventsLoop()
        {
            List<OutputDevice> active = new List<OutputDevice>();
            active.Add(Dev("aids", "Écouteurs (Phonak)", false));
            active.Add(Dev("hf", HandsFreeName, true));
            string target = Supervisor.ChooseRestoreTarget("hf", "aids", active);
            Check.True(target == null, "aucun candidat");
            Check.Equal(Supervisor.Decide(Snap("aids", "aids", true), "aids", true, target, false),
                SupervisorAction.PreventLoop, "larsen évité");

            // Le nom suffit, même si l'indicateur n'a pas été posé.
            List<OutputDevice> byName = new List<OutputDevice>();
            byName.Add(Dev("aids", "Écouteurs (Phonak)", false));
            byName.Add(Dev("hf", HandsFreeName, false));
            Check.True(Supervisor.ChooseRestoreTarget("hf", "aids", byName) == null, "mains libres reconnu au nom");
        }

        public static void RememberedCandidatePreferred()
        {
            List<OutputDevice> active = new List<OutputDevice>();
            active.Add(Dev("spk", "Haut-parleurs (Realtek(R) Audio)", false));
            active.Add(Dev("aids", "Écouteurs (Phonak)", false));
            active.Add(Dev("dock", "Haut-parleurs (Station d'accueil)", false));
            Check.Equal(Supervisor.ChooseRestoreTarget("dock", "aids", active), "dock", "candidat mémorisé préféré");
            Check.Equal(Supervisor.ChooseRestoreTarget("DOCK", "aids", active), "dock", "casse ignorée");
        }

        public static void NoActiveOutputGivesNull()
        {
            Check.True(Supervisor.ChooseRestoreTarget("spk", "aids", new List<OutputDevice>()) == null, "liste vide");
            Check.True(Supervisor.ChooseRestoreTarget("spk", "aids", null) == null, "liste null");
            List<OutputDevice> odd = new List<OutputDevice>();
            odd.Add(null);
            odd.Add(Dev("", "Sans ID", false));
            Check.True(Supervisor.ChooseRestoreTarget("spk", "aids", odd) == null, "entrées inutilisables");
        }
    }
}
