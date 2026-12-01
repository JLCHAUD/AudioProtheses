using System;

namespace AudioProtheses.Audio
{
    public enum EngineState { Stopped, Running, WaitingForDevice, LoopPrevented, Error }

    public enum SupervisorAction { None, StartOrRestart, WaitForDevice, RestoreDefault, PreventLoop }

    public sealed class DeviceSnapshot
    {
        public string DefaultOutputId;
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

        public static string NextRestoreCandidate(string current, DeviceSnapshot now)
        {
            if (now == null) return current;
            if (!string.IsNullOrEmpty(now.DefaultOutputId) && !SameId(now.DefaultOutputId, now.OutputId))
                return now.DefaultOutputId;
            return current;
        }
    }
}
