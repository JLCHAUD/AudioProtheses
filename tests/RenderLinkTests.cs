using System;
using System.Collections.Generic;
using AudioProtheses.Audio;

namespace AudioProtheses.Tests
{
    /// <summary>Machine d'état ouverture/fermeture du rendu, sans matériel : le côté moteur est simulé.</summary>
    public static class RenderLinkTests
    {
        private sealed class FakeSide : IRenderSide
        {
            public readonly List<string> Calls = new List<string>();
            public bool HandsFreeValue;
            public bool FailOpen;
            public bool RenderOpen;
            public bool PublishedHandsFree;
            public EngineState State = EngineState.Stopped;

            public void OpenRender()
            {
                Calls.Add("open");
                if (FailOpen) throw new InvalidOperationException("prothèses absentes");
            }

            public void CloseRender() { Calls.Add("close"); RenderOpen = false; }
            public void RenderOpened() { Calls.Add("published"); RenderOpen = true; PublishedHandsFree = HandsFreeValue; }
            public void FadeInFromSilence() { Calls.Add("fadein0"); }
            public void FadeOut() { Calls.Add("fadeout"); }
            public void FadeIn() { Calls.Add("fadein"); }
            public void Mute() { Calls.Add("mute"); }
            public void SetRunning() { State = EngineState.Running; }
            public void SetGateState(GateDecision d) { State = d == GateDecision.Paused ? EngineState.Paused : EngineState.Idle; }

            public string Joined() { return string.Join(",", Calls.ToArray()); }
        }

        public static void StartedWithRenderFadesInAndPublishes()
        {
            FakeSide side = new FakeSide();
            side.HandsFreeValue = true;
            RenderLink link = new RenderLink(side);
            link.Started(true, GateDecision.Send);
            Check.True(link.IsOpen, "ouvert");
            Check.Equal(side.Joined(), "fadein0,published", "fondu depuis le silence puis publication");
            Check.True(side.PublishedHandsFree, "mains libres publié");
            Check.Equal(side.State, EngineState.Running, "actif");
        }

        public static void StartedWithoutRenderStaysSilent()
        {
            FakeSide side = new FakeSide();
            RenderLink link = new RenderLink(side);
            link.Started(false, GateDecision.Paused);
            Check.True(!link.IsOpen, "fermé");
            Check.Equal(side.Joined(), "mute", "pas de fondu entrant : la chaîne reste à 0 (vu-mètre de sortie, spectre)");
            Check.Equal(side.State, EngineState.Paused, "en pause");
        }

        public static void CloseWaitsForFadeOut()
        {
            FakeSide side = new FakeSide();
            RenderLink link = new RenderLink(side);
            link.Started(true, GateDecision.Send);
            side.Calls.Clear();
            link.Update(GateDecision.Idle, 1000);
            Check.Equal(side.Joined(), "fadeout", "fondu de sortie d'abord");
            Check.True(link.IsOpen && link.FadingOut, "toujours ouvert pendant le fondu");
            Check.Equal(side.State, EngineState.Running, "toujours actif pendant le fondu");
            link.Update(GateDecision.Idle, 1000 + RenderLink.FadeOutMs - 1);
            Check.True(link.IsOpen, "ouvert à 149 ms");
            link.Update(GateDecision.Idle, 1000 + RenderLink.FadeOutMs);
            Check.True(!link.IsOpen && !link.FadingOut, "fermé à 150 ms");
            Check.Equal(side.Joined(), "fadeout,close", "un seul fondu, une seule fermeture");
            Check.Equal(side.State, EngineState.Idle, "en veille");
            link.Update(GateDecision.Idle, 5000);
            Check.Equal(side.Joined(), "fadeout,close", "rien de plus en veille");
        }

        public static void WakeDuringFadeOutCancelsIt()
        {
            FakeSide side = new FakeSide();
            RenderLink link = new RenderLink(side);
            link.Started(true, GateDecision.Send);
            side.Calls.Clear();
            link.Update(GateDecision.Idle, 0);
            link.Update(GateDecision.Send, 50);
            Check.Equal(side.Joined(), "fadeout,fadein", "retour depuis le gain courant");
            Check.True(link.IsOpen && !link.FadingOut, "toujours ouvert, fondu annulé");
            link.Update(GateDecision.Send, 1000);
            Check.Equal(side.Joined(), "fadeout,fadein", "pas de fermeture tardive");
        }

        public static void WakeAfterReopenDuringIdlePublishesHandsFree()
        {
            // Les prothèses reviennent pendant un silence : flux rouvert sans rendu, puis le son revient.
            FakeSide side = new FakeSide();
            side.HandsFreeValue = true;
            RenderLink link = new RenderLink(side);
            link.Started(false, GateDecision.Idle);
            Check.True(!side.PublishedHandsFree, "rien de publié tant que le rendu est fermé");
            link.Update(GateDecision.Send, 100);
            Check.True(link.IsOpen, "rendu ouvert au réveil");
            Check.Equal(side.Joined(), "mute,open,fadein0,published", "ouverture, fondu depuis le silence, publication");
            Check.True(side.PublishedHandsFree, "mains libres publié au réveil");
            Check.Equal(side.State, EngineState.Running, "actif");
        }

        public static void PauseWhileClosedDoesNotOpen()
        {
            FakeSide side = new FakeSide();
            RenderLink link = new RenderLink(side);
            link.Started(false, GateDecision.Idle);
            link.Update(GateDecision.Paused, 10);
            Check.Equal(side.State, EngineState.Paused, "veille → pause");
            link.Update(GateDecision.Idle, 20);
            Check.Equal(side.State, EngineState.Idle, "pause → veille");
            Check.True(!side.Calls.Contains("open"), "jamais ouvert");
        }

        public static void FailedOpenStaysClosedAndRetries()
        {
            FakeSide side = new FakeSide();
            side.FailOpen = true;
            RenderLink link = new RenderLink(side);
            link.Started(false, GateDecision.Idle);
            bool thrown = false;
            try { link.Update(GateDecision.Send, 10); }
            catch (InvalidOperationException) { thrown = true; }
            Check.True(thrown, "l'échec remonte (le moteur le classe)");
            Check.True(!link.IsOpen, "reste fermé");
            Check.True(!side.Calls.Contains("published"), "rien de publié");
            side.FailOpen = false;
            link.Update(GateDecision.Send, 20);
            Check.True(link.IsOpen, "réessai réussi");
        }
    }
}
