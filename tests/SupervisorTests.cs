using System;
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
    }
}
