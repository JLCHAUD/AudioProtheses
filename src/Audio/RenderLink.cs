using System;

namespace AudioProtheses.Audio
{
    /// <summary>Ce que la machine d'état du rendu demande au moteur (fil audio). Remplacé par un faux dans les tests.</summary>
    public interface IRenderSide
    {
        /// <summary>Ouvre le client de rendu vers les prothèses ; lève en cas d'échec (le moteur classe l'erreur).</summary>
        void OpenRender();
        /// <summary>Libère le client de rendu (le lien Bluetooth peut se fermer) ; la capture reste.</summary>
        void CloseRender();
        /// <summary>Publie l'ouverture effective : rendu ouvert, « mains libres », volume Windows de la sortie.</summary>
        void RenderOpened();
        void FadeInFromSilence();
        void FadeOut();
        void FadeIn();
        /// <summary>Chaîne à 0 sans rampe (rien n'est envoyé : vu-mètre de sortie et spectre à zéro).</summary>
        void Mute();
        void SetRunning();
        void SetGateState(GateDecision d);
    }

    /// <summary>
    /// Ouverture et fermeture du rendu selon la porte (logique pure, temps injecté) : fermeture après un fondu de
    /// sortie et FadeOutMs de délai (la réserve se vide), fondu annulé par un réveil, ouverture avec fondu depuis
    /// le silence et publication à CHAQUE ouverture effective.
    /// </summary>
    public sealed class RenderLink
    {
        // Fondu de 30 ms dans la chaîne, puis ≤ 50 ms de tampon de latence et ≤ 50 ms de réserve de rendu.
        public const int FadeOutMs = 150;

        private readonly IRenderSide side;
        private long closeAtMs;

        public RenderLink(IRenderSide side)
        {
            if (side == null) throw new ArgumentNullException("side");
            this.side = side;
        }

        public bool IsOpen { get; private set; }
        public bool FadingOut { get; private set; }

        /// <summary>Flux (ré)ouvert ; opened : le rendu a été ouvert avec la capture.</summary>
        public void Started(bool opened, GateDecision d)
        {
            IsOpen = opened;
            FadingOut = false;
            if (opened)
            {
                side.FadeInFromSilence();
                side.RenderOpened();
                side.SetRunning();
            }
            else
            {
                side.Mute();
                side.SetGateState(d);
            }
        }

        /// <summary>À chaque tour de pompe, avec ou sans paquet capté.</summary>
        public void Update(GateDecision d, long nowMs)
        {
            if (IsOpen)
            {
                if (d == GateDecision.Send)
                {
                    if (FadingOut)
                    {
                        FadingOut = false;
                        side.FadeIn();   // fondu interrompu : retour depuis le gain courant
                    }
                    return;
                }
                if (!FadingOut)
                {
                    FadingOut = true;
                    closeAtMs = nowMs + FadeOutMs;
                    side.FadeOut();
                    return;
                }
                if (nowMs < closeAtMs) return;
                side.CloseRender();
                IsOpen = false;
                FadingOut = false;
                side.SetGateState(d);
                return;
            }

            if (d == GateDecision.Send)
            {
                side.OpenRender();   // lève : on reste fermé
                IsOpen = true;
                side.FadeInFromSilence();
                side.RenderOpened();
                side.SetRunning();
            }
            else
            {
                side.SetGateState(d);   // veille ↔ pause, rendu déjà fermé
            }
        }
    }
}
