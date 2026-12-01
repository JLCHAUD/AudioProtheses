using System;
using AudioProtheses.Audio;

namespace AudioProtheses.Tests
{
    public static class SilenceGateTests
    {
        private static float Lin(double db)
        {
            return (float)Math.Pow(10.0, db / 20.0);
        }

        private static SilenceGate Started(long now)
        {
            SilenceGate g = new SilenceGate();
            g.Reset(now);
            return g;
        }

        public static void StartsSendingAfterReset()
        {
            SilenceGate g = Started(1000);
            Check.Equal(g.Decide(1000), GateDecision.Send, "juste après Reset : envoi (actif au lancement)");
            Check.Equal(g.HoldMs, 3000, "durée par défaut : 3 s");
            Check.True(g.AutoEnabled, "coupure automatique active par défaut");
            Check.True(!g.ManualPause, "pas de pause au lancement");
        }

        public static void SilenceForHoldGoesIdle()
        {
            SilenceGate g = Started(0);
            for (long t = 0; t < 2999; t += 10) g.Observe(t, 0f);   // paquets marqués silencieux : crête 0
            Check.Equal(g.Decide(2999), GateDecision.Send, "2,999 s de silence : on envoie encore");
            g.Observe(3000, 0f);
            Check.Equal(g.Decide(3000), GateDecision.Idle, "3 s continues de silence : veille");
        }

        public static void MissingPacketsCountAsSilence()
        {
            // En loopback sans son, WASAPI peut ne livrer aucun paquet : seul le temps compte.
            SilenceGate g = Started(500);
            Check.Equal(g.Decide(3499), GateDecision.Send, "aucun paquet pendant 2,999 s : envoi");
            Check.Equal(g.Decide(3500), GateDecision.Idle, "aucun paquet pendant 3 s : veille");
        }

        public static void ThresholdIsMinus60Peak()
        {
            Check.Near(SilenceGate.ThresholdDb, -60, 1e-9, "seuil");
            SilenceGate g = Started(0);
            g.Observe(2900, Lin(-61));
            Check.Equal(g.Decide(3000), GateDecision.Idle, "-61 dBFS est du silence");
            g.Observe(3100, Lin(-59));
            Check.Equal(g.Decide(3100), GateDecision.Send, "-59 dBFS réveille");
            g.Observe(3200, float.NaN);
            Check.Equal(g.Decide(6100), GateDecision.Idle, "NaN ignoré (pas un son)");
        }

        public static void WakeIsImmediateSleepNeedsContinuousSilence()
        {
            SilenceGate g = Started(0);
            Check.Equal(g.Decide(5000), GateDecision.Idle, "veille après 5 s sans son");
            g.Observe(5010, Lin(-30));
            Check.Equal(g.Decide(5010), GateDecision.Send, "réveil au premier paquet au-dessus du seuil");
            // Un son bref toutes les 2,5 s : jamais 3 s continues, jamais de veille.
            for (long t = 5010; t < 20000; t += 10)
            {
                if ((t - 5010) % 2500 == 0) g.Observe(t, Lin(-20));
                else g.Observe(t, 0f);
                Check.Equal(g.Decide(t), GateDecision.Send, "hystérésis à " + t + " ms");
            }
        }

        public static void ManualPauseWins()
        {
            SilenceGate g = Started(0);
            g.ManualPause = true;
            g.Observe(10, Lin(-6));
            Check.Equal(g.Decide(10), GateDecision.Paused, "pause manuelle malgré un son fort");
            g.AutoEnabled = false;
            Check.Equal(g.Decide(10), GateDecision.Paused, "pause manuelle, auto désactivé");
            g.ManualPause = false;
            Check.Equal(g.Decide(20), GateDecision.Send, "fin de pause avec du son récent : envoi");
            g.AutoEnabled = true;
            g.ManualPause = true;
            Check.Equal(g.Decide(9000), GateDecision.Paused, "pause pendant le silence : pause, pas veille");
            g.ManualPause = false;
            Check.Equal(g.Decide(9000), GateDecision.Idle, "fin de pause en plein silence : veille directe");
        }

        public static void AutoDisabledAlwaysSends()
        {
            SilenceGate g = Started(0);
            g.AutoEnabled = false;
            Check.Equal(g.Decide(600000), GateDecision.Send, "10 min de silence, auto désactivé : envoi");
        }

        public static void HoldIsBounded()
        {
            SilenceGate g = Started(0);
            g.HoldMs = 10;
            Check.Equal(g.HoldMs, SilenceGate.MinHoldSeconds * 1000, "minimum");
            g.HoldMs = 10000000;
            Check.Equal(g.HoldMs, SilenceGate.MaxHoldSeconds * 1000, "maximum");
            g.HoldMs = 5000;
            Check.Equal(g.Decide(4999), GateDecision.Send, "5 s : envoi à 4,999 s");
            Check.Equal(g.Decide(5000), GateDecision.Idle, "5 s : veille à 5 s");
            Check.Equal(SilenceGate.ClampHoldSeconds(0), 1, "secondes : minimum");
            Check.Equal(SilenceGate.ClampHoldSeconds(99), 60, "secondes : maximum");
            Check.Equal(SilenceGate.ClampHoldSeconds(3), 3, "secondes : valeur normale");
        }

        public static void PausedSupervisorActions()
        {
            // Prothèses redevenues sortie par défaut pendant la pause : Windows leur enverrait le son du PC sans limiteur.
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.RestoreDefault, true), SupervisorAction.RestoreDefault, "pause : la remise des haut-parleurs continue");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.PreventLoop, true), SupervisorAction.PreventLoop, "pause : l'état larsen reste signalé");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.WaitForDevice, true), SupervisorAction.HoldPaused, "pause : pas d'attente des prothèses");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.StartOrRestart, true), SupervisorAction.StartOrRestart, "pause : la capture suit la sortie par défaut");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.None, true), SupervisorAction.None, "pause : rien");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.RestoreDefault, false), SupervisorAction.RestoreDefault, "hors pause : inchangé");
            Check.Equal(Supervisor.WhilePaused(SupervisorAction.WaitForDevice, false), SupervisorAction.WaitForDevice, "hors pause : inchangé");
        }
    }
}
