using System;

namespace AudioProtheses.Audio
{
    /// <summary>Ce que la porte demande pour la sortie des prothèses.</summary>
    public enum GateDecision
    {
        Send,    // client de rendu ouvert, le son est envoyé
        Paused,  // pause manuelle : rendu fermé, le superviseur ne le rouvre pas
        Idle     // veille : pas de son depuis HoldMs, rendu fermé jusqu'au prochain son
    }

    /// <summary>
    /// Décide s'il faut garder la sortie des prothèses ouverte (fonction pure du temps injecté et des crêtes observées,
    /// sans matériel ; utilisée seulement sur le fil audio).
    /// Seuil : −60 dBFS crête, mesuré sur le son capté AVANT la chaîne (indépendant des réglages).
    /// Le silence d'un loopback est fait de zéros ou de paquets marqués silencieux (crête 0), ou d'aucun paquet du tout :
    /// la décision ne dépend que du temps écoulé depuis la dernière crête au-dessus du seuil, donc les trois cas
    /// se traitent pareil. Hystérésis : réveil au premier paquet au-dessus du seuil, veille après HoldMs continues.
    /// La pause manuelle l'emporte sur tout.
    /// </summary>
    public sealed class SilenceGate
    {
        public const double ThresholdDb = -60.0;
        public const int DefaultHoldSeconds = 3;
        public const int MinHoldSeconds = 1;
        public const int MaxHoldSeconds = 60;

        private readonly float thresholdLinear;
        private long lastLoudMs = long.MinValue / 2;
        private int holdMs = DefaultHoldSeconds * 1000;

        public SilenceGate()
        {
            thresholdLinear = (float)Math.Pow(10.0, ThresholdDb / 20.0);
            AutoEnabled = true;
        }

        public bool AutoEnabled { get; set; }

        public bool ManualPause { get; set; }

        /// <summary>Durée de silence continu avant la veille, bornée à [MinHoldSeconds, MaxHoldSeconds] s.</summary>
        public int HoldMs
        {
            get { return holdMs; }
            set
            {
                int lo = MinHoldSeconds * 1000, hi = MaxHoldSeconds * 1000;
                holdMs = value < lo ? lo : (value > hi ? hi : value);
            }
        }

        public static int ClampHoldSeconds(int seconds)
        {
            if (seconds < MinHoldSeconds) return MinHoldSeconds;
            if (seconds > MaxHoldSeconds) return MaxHoldSeconds;
            return seconds;
        }

        /// <summary>Repart comme si un son venait d'arriver (lancement du moteur : actif).</summary>
        public void Reset(long nowMs)
        {
            lastLoudMs = nowMs;
        }

        /// <summary>Crête linéaire (valeur absolue) d'un morceau capté ; un paquet marqué silencieux vaut 0.</summary>
        public void Observe(long nowMs, float peakLinear)
        {
            if (peakLinear > thresholdLinear) lastLoudMs = nowMs;   // NaN : comparaison fausse, ignoré
        }

        public GateDecision Decide(long nowMs)
        {
            if (ManualPause) return GateDecision.Paused;
            if (!AutoEnabled) return GateDecision.Send;
            return nowMs - lastLoudMs >= holdMs ? GateDecision.Idle : GateDecision.Send;
        }
    }
}
