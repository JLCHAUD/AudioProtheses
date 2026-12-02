using System;
using AudioProtheses.Audio;

namespace AudioProtheses.Tests
{
    /// <summary>
    /// Coupure des sons de Windows (logique pure, temps injecté). Chronologie mesurée sur le PC de dev (Hand, Asterisk,
    /// notification) : session active ~30 à 45 ms avant le son capté ; compteur de la session non nul ~15 à 30 ms avant ;
    /// fin du compteur ~100 à 160 ms après la fin du son capté ; session inactive ~0,6 s après la fin du son.
    /// </summary>
    public static class SystemSoundGateTests
    {
        private static float Lin(double db)
        {
            return (float)Math.Pow(10.0, db / 20.0);
        }

        private static SystemSoundGate Enabled()
        {
            SystemSoundGate g = new SystemSoundGate();
            g.Enabled = true;
            return g;
        }

        public static void ConstantsAreTheDocumentedOnes()
        {
            Check.Equal(SystemSoundGate.HoldMs, 150, "maintien après la fin du son de la session");
            Check.Equal(SystemSoundGate.StartGraceMs, 300, "délai laissé au son pour démarrer après l'activation");
            Check.True(!new SystemSoundGate().Enabled, "désactivée par défaut (les sons de Windows vont aux prothèses)");
        }

        public static void DisabledNeverCuts()
        {
            SystemSoundGate g = new SystemSoundGate();
            Check.True(!g.Update(0, true, 1, true), "réglage « oui » : jamais de coupure, même session active et sonore");
            Check.True(!g.Update(10, true, 1, true), "toujours rien");
            Check.Equal(g.Cuts, 0L, "aucune coupure comptée");
        }

        public static void ActivationCutsImmediately()
        {
            SystemSoundGate g = Enabled();
            Check.True(!g.Update(0, false, 0, false), "session inactive : pas de coupure");
            Check.True(g.Update(10, true, 1, false), "session active : coupure tout de suite, avant que le son soit capté");
            Check.True(g.Cut, "Cut suit la décision");
            Check.Equal(g.Cuts, 1L, "une coupure comptée");
        }

        public static void ShortActivationBetweenTwoTicksIsNotMissed()
        {
            // Active puis inactive entre deux tours de pompe : le compteur d'activations l'a vu.
            SystemSoundGate g = Enabled();
            g.Update(0, false, 0, false);
            Check.True(g.Update(10, false, 1, false), "activation manquée par l'état mais comptée : coupure");
            Check.True(g.Update(10 + SystemSoundGate.HoldMs - 1, false, 1, false), "maintenue pendant le maintien");
            Check.True(!g.Update(10 + SystemSoundGate.HoldMs, false, 1, false), "reprise après le maintien");
        }

        public static void SoundOfTheSessionKeepsTheCutThenHoldThenResume()
        {
            SystemSoundGate g = Enabled();
            g.Update(0, true, 1, false);                 // activation
            for (long t = 30; t <= 1500; t += 10)
                Check.True(g.Update(t, true, 1, true), "compteur de la session non nul à " + t + " ms : coupé");
            Check.True(g.Update(1500 + SystemSoundGate.HoldMs - 1, true, 1, false), "fin du son : maintien de 150 ms");
            Check.True(!g.Update(1500 + SystemSoundGate.HoldMs, true, 1, false),
                "session encore active mais muette depuis 150 ms : reprise (sans attendre l'inactivité, ~0,6 s plus tard)");
            Check.True(!g.Update(2200, false, 1, false), "session inactive : toujours rien");
            Check.Equal(g.Cuts, 1L, "une seule coupure pour un son");
        }

        public static void GraceCoversTheStartOfTheSound()
        {
            // Le son démarre ~30 à 45 ms après l'activation : le compteur est encore muet, on reste coupé.
            SystemSoundGate g = Enabled();
            g.Update(0, true, 1, false);
            Check.True(g.Update(SystemSoundGate.StartGraceMs - 1, true, 1, false), "muet mais dans le délai de démarrage : coupé");
            Check.True(!g.Update(SystemSoundGate.StartGraceMs, true, 1, false), "toujours muet après 300 ms : reprise");
            Check.True(g.Update(SystemSoundGate.StartGraceMs + 50, true, 1, true), "un son arrive plus tard dans la même session : recoupé");
            Check.Equal(g.Cuts, 2L, "deux coupures");
        }

        public static void InactiveSessionEndsGraceButNotHold()
        {
            SystemSoundGate g = Enabled();
            g.Update(0, true, 1, false);
            g.Update(40, true, 1, true);
            Check.True(g.Update(100, false, 1, false), "inactive 60 ms après le dernier son : maintien en cours");
            Check.True(!g.Update(40 + SystemSoundGate.HoldMs, false, 1, false), "fin du maintien : reprise, le délai de démarrage ne compte plus");
        }

        public static void ChainedSoundsGiveOneLongCut()
        {
            SystemSoundGate g = Enabled();
            g.Update(0, true, 1, false);
            g.Update(50, true, 1, true);
            g.Update(400, true, 1, true);
            // Deuxième son 100 ms après la fin du premier (pendant le maintien), session restée active.
            Check.True(g.Update(500, true, 1, false), "entre deux sons, dans le maintien");
            Check.True(g.Update(500, true, 1, true), "deuxième son");
            // Troisième son : nouvelle activation pendant le maintien.
            g.Update(600, false, 1, false);
            Check.True(g.Update(620, true, 2, false), "nouvelle activation pendant le maintien : coupé");
            g.Update(760, true, 2, true);
            Check.True(g.Update(760 + SystemSoundGate.HoldMs, true, 2, false), "150 ms après le dernier son mais encore dans le délai de démarrage");
            Check.True(!g.Update(620 + SystemSoundGate.StartGraceMs, true, 2, false), "reprise à la fin du délai de démarrage");
            Check.Equal(g.Cuts, 1L, "une seule coupure pour toute la rafale (pas de reprise entre les sons)");
        }

        public static void SilentMeterWhileInactiveIsIgnored()
        {
            // Le compteur n'est lu que session active ; une valeur « sonore » session inactive ne coupe pas.
            SystemSoundGate g = Enabled();
            Check.True(!g.Update(0, false, 0, true), "session inactive : le compteur ne compte pas");
        }

        public static void EnablingDuringASoundCutsAndDisablingResumes()
        {
            SystemSoundGate g = new SystemSoundGate();
            g.Update(0, true, 1, false);
            Check.True(!g.Update(20, true, 1, true), "réglage « oui » : rien");
            g.Enabled = true;
            Check.True(g.Update(30, true, 1, true), "passé à « non » pendant le son : coupé");
            g.Enabled = false;
            Check.True(!g.Update(40, true, 1, true), "repassé à « oui » : reprise immédiate");
        }

        public static void RebaseDoesNotFakeAnActivation()
        {
            // Session retrouvée (sortie par défaut changée) : son compteur d'activations est un autre, ce n'est pas un son.
            SystemSoundGate g = Enabled();
            g.Update(0, false, 0, false);
            g.Rebase(7);
            Check.True(!g.Update(10, false, 7, false), "nouvelle session, compteur à 7 : pas de coupure");
            Check.Equal(g.SeenActivations, 7, "compteur suivi");
        }

        // Veille : un son de Windows seul ne réveille pas l'envoi ; pendant l'envoi, il ne provoque pas de mise en veille.
        public static void IdleGateIsNotWokenBySystemSound()
        {
            Check.True(SystemSoundGate.ShouldObserveForIdle(false, GateDecision.Idle), "pas de coupure : le son réveille normalement");
            Check.True(!SystemSoundGate.ShouldObserveForIdle(true, GateDecision.Idle), "coupure en veille : le son ne réveille pas");
            Check.True(SystemSoundGate.ShouldObserveForIdle(true, GateDecision.Send), "coupure pendant l'envoi : le son compte (pas de veille au milieu)");
            Check.True(!SystemSoundGate.ShouldObserveForIdle(true, GateDecision.Paused), "pause : rien à réveiller");

            SilenceGate idle = new SilenceGate();
            idle.Reset(0);
            Check.Equal(idle.Decide(3000), GateDecision.Idle, "veille après 3 s");
            SystemSoundGate g = Enabled();
            g.Update(3000, true, 1, false);
            for (long t = 3040; t < 4000; t += 10)
            {
                g.Update(t, true, 1, true);
                if (SystemSoundGate.ShouldObserveForIdle(g.Cut, idle.Decide(t))) idle.Observe(t, Lin(-20));
            }
            Check.Equal(idle.Decide(4000), GateDecision.Idle, "un bip de Windows seul laisse la veille (le Bluetooth ne s'ouvre pas)");
        }

        public static void LeadIsMeasuredFromQuietCapture()
        {
            SystemSoundGate g = Enabled();
            g.ObserveCapture(0, Lin(-70));
            g.Update(500, true, 1, false);              // coupure demandée
            g.ObserveCapture(510, Lin(-70));            // pas encore le son
            g.ObserveCapture(540, Lin(-20));            // le son arrive dans la capture
            Check.Near(g.LastLeadMs, 40, 0, "avance de la coupure sur le son : 40 ms");
            Check.Near(g.MinLeadMs, 40, 0, "minimum");
            Check.Equal(g.LeadMeasures, 1L, "une mesure");
            Check.Equal(g.LateCuts, 0L, "pas en retard");
            g.ObserveCapture(560, Lin(-20));
            Check.Equal(g.LeadMeasures, 1L, "une seule mesure par coupure");
        }

        public static void LeadIsNotMeasuredOverOtherSound()
        {
            // De la voix juste avant : impossible de savoir quand le son de Windows commence.
            SystemSoundGate g = Enabled();
            g.ObserveCapture(450, Lin(-20));
            g.Update(500, true, 1, false);
            g.ObserveCapture(520, Lin(-20));
            Check.Equal(g.LeadMeasures, 0L, "pas de mesure : la capture n'était pas silencieuse");
            Check.Near(g.LastLeadMs, -1, 0, "aucune valeur");
        }

        public static void LateCutIsCounted()
        {
            // Son capté dans le même tour de pompe que la coupure : le début du son passe pendant le fondu.
            SystemSoundGate g = Enabled();
            g.Update(500, true, 1, false);
            g.ObserveCapture(500, Lin(-20));
            Check.Equal(g.LateCuts, 1L, "coupure en retard comptée");
            Check.Near(g.MinLeadMs, 0, 0, "avance nulle");
        }
    }
}
