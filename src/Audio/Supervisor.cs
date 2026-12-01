using System;
using System.Collections.Generic;

namespace AudioProtheses.Audio
{
    // Paused : pause manuelle des prothèses ; Idle : veille faute de son (la capture continue dans les deux cas).
    public enum EngineState { Stopped, Running, WaitingForDevice, LoopPrevented, Error, Paused, Idle }

    // HoldPaused : en pause manuelle, prothèses ou sortie choisie absentes : on reste « En pause » (pas d'attente ni de bulle).
    public enum SupervisorAction { None, StartOrRestart, WaitForDevice, RestoreDefault, PreventLoop, HoldPaused }

    public sealed class DeviceSnapshot
    {
        public string DefaultOutputId;
        // Nom de la sortie par défaut ; null s'il n'est pas connu au moment de l'instantané.
        public string DefaultOutputName;
        public string OutputId;
        public bool OutputPresent;
    }

    /// <summary>Décide quoi faire quand les périphériques changent (fonction pure, sans matériel).</summary>
    public static class Supervisor
    {
        private static bool SameId(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static SupervisorAction Decide(DeviceSnapshot now, string capturedDeviceId, bool autoRestore,
            string restoreCandidateId, bool restoreFailed)
        {
            if (now == null) throw new ArgumentNullException("now");

            if (string.IsNullOrEmpty(now.OutputId)) return SupervisorAction.WaitForDevice;
            if (!now.OutputPresent) return SupervisorAction.WaitForDevice;

            if (SameId(now.DefaultOutputId, now.OutputId))
            {
                if (autoRestore && !string.IsNullOrEmpty(restoreCandidateId)
                    && !SameId(restoreCandidateId, now.OutputId) && !restoreFailed)
                    return SupervisorAction.RestoreDefault;
                return SupervisorAction.PreventLoop;
            }

            if (string.IsNullOrEmpty(now.DefaultOutputId)) return SupervisorAction.WaitForDevice;

            if (!SameId(capturedDeviceId, now.DefaultOutputId)) return SupervisorAction.StartOrRestart;

            return SupervisorAction.None;
        }

        /// <summary>
        /// La pause n'ouvre ni ne ferme rien d'autre que le rendu : seule l'attente des prothèses (et sa bulle) devient
        /// « En pause ». La remise des haut-parleurs et l'état « larsen évité » continuent : si les prothèses redeviennent
        /// la sortie par défaut, Windows leur enverrait le son du PC sans limiteur.
        /// </summary>
        public static SupervisorAction WhilePaused(SupervisorAction action, bool paused)
        {
            if (paused && action == SupervisorAction.WaitForDevice) return SupervisorAction.HoldPaused;
            return action;
        }

        public static string NextRestoreCandidate(string current, DeviceSnapshot now)
        {
            if (now == null) return current;
            if (string.IsNullOrEmpty(now.DefaultOutputId) || SameId(now.DefaultOutputId, now.OutputId)) return current;
            // Nom inconnu (null) : on mémorise quand même ; ChooseRestoreTarget refiltre au moment du choix.
            if (DeviceManager.IsHandsFreeName(now.DefaultOutputName)) return current;
            return now.DefaultOutputId;
        }

        private static bool Suitable(OutputDevice d, string outputId)
        {
            return d != null && !string.IsNullOrEmpty(d.Id) && !SameId(d.Id, outputId)
                && !d.IsHandsFree && !DeviceManager.IsHandsFreeName(d.Name);
        }

        /// <summary>
        /// Sortie à remettre par défaut (spec § 5.1) : le candidat mémorisé s'il est actif, différent de la
        /// sortie choisie et pas « mains libres » ; sinon la première sortie active qui convient ; sinon null.
        /// </summary>
        public static string ChooseRestoreTarget(string remembered, string outputId, IList<OutputDevice> activeOutputs)
        {
            if (activeOutputs == null) return null;
            string first = null;
            foreach (OutputDevice d in activeOutputs)
            {
                if (!Suitable(d, outputId)) continue;
                if (!string.IsNullOrEmpty(remembered) && SameId(d.Id, remembered)) return d.Id;
                if (first == null) first = d.Id;
            }
            return first;
        }
    }
}
