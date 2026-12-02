using System;

namespace AudioProtheses.Audio
{
    /// <summary>
    /// Coupure des sons de Windows vers les prothèses (logique pure, temps injecté ; fil audio seulement).
    ///
    /// Entrées, à chaque tour de pompe AVANT de traiter les paquets captés : l'état de la session « Sons système » de la
    /// sortie captée (active ou non), son compteur d'activations (une activation brève entre deux tours n'est pas perdue)
    /// et son compteur de crête (le son de la session, lu seulement quand elle est active).
    ///
    /// Mesures sur le PC de dev (bips Hand et Asterisk, notification Windows) : la session devient active 30 à 45 ms avant
    /// que le son apparaisse dans la capture loopback ; son compteur de crête s'allume 15 à 30 ms avant et s'éteint 100 à
    /// 160 ms APRÈS la fin du son capté ; la session ne redevient inactive que ~0,6 s après la fin du son.
    ///
    /// Règle : coupé dès l'activation ; tant que la session est active et sonore, coupé ; reprise HoldMs après le dernier
    /// son de la session, sans attendre l'inactivité (0,6 s de voix de gagnées). StartGraceMs laisse au son le temps de
    /// démarrer après l'activation (compteur encore muet). La coupure agit à l'ENTRÉE de la chaîne, donc avant le tampon de
    /// latence : ce qui compte est l'avance de l'activation sur la capture, pas les 25 ms du tampon.
    /// Pourquoi 150 ms : le compteur de crête s'éteint déjà 100 à 160 ms après le son capté (la queue est couverte) ; les
    /// 150 ms ajoutent la gigue du fil audio (tours de 10 ms, rappels COM) et les réverbérations sous −60 dB du compteur.
    /// </summary>
    public sealed class SystemSoundGate
    {
        public const int HoldMs = 150;
        public const int StartGraceMs = 300;
        /// <summary>Silence de la capture avant la coupure pour que la mesure d'avance ait un sens (sinon : voix déjà là).</summary>
        public const int QuietBeforeMs = 100;

        private const long Never = long.MinValue / 2;
        private readonly float thresholdLinear = (float)Math.Pow(10.0, SilenceGate.ThresholdDb / 20.0);
        private int seenActivations;
        private long lastSoundMs = Never;
        private long graceUntilMs = Never;
        private long lastCaptureLoudMs = Never;
        private bool measuring;
        private long cutStartMs;

        public SystemSoundGate()
        {
            LastLeadMs = -1;
            MinLeadMs = -1;
        }

        /// <summary>Vrai : couper les sons de Windows (réglage « Sons de Windows dans les prothèses » sur « non »).</summary>
        public bool Enabled { get; set; }

        /// <summary>Dernière décision : l'envoi doit être coupé.</summary>
        public bool Cut { get; private set; }

        /// <summary>Nombre de coupures commencées.</summary>
        public long Cuts { get; private set; }

        public int SeenActivations { get { return seenActivations; } }

        /// <summary>Avance (ms, temps du fil audio) de la dernière coupure sur l'arrivée du son dans la capture ; -1 si aucune.</summary>
        public double LastLeadMs { get; private set; }
        public double MinLeadMs { get; private set; }
        public long LeadMeasures { get; private set; }
        /// <summary>Son capté dans le même tour que la coupure : son début passe pendant le fondu de 5 ms.</summary>
        public long LateCuts { get; private set; }

        /// <summary>Nouvelle session suivie : son compteur d'activations sert de base, sans compter de son.</summary>
        public void Rebase(int activations)
        {
            seenActivations = activations;
        }

        public bool Update(long nowMs, bool sessionActive, int activations, bool sessionLoud)
        {
            if (activations != seenActivations)
            {
                seenActivations = activations;
                lastSoundMs = nowMs;
                graceUntilMs = nowMs + StartGraceMs;
            }
            if (sessionActive && sessionLoud) lastSoundMs = nowMs;
            bool want = Enabled && (nowMs - lastSoundMs < HoldMs || (sessionActive && nowMs < graceUntilMs));
            if (want && !Cut)
            {
                Cuts++;
                measuring = nowMs - lastCaptureLoudMs >= QuietBeforeMs;
                cutStartMs = nowMs;
            }
            if (!want) measuring = false;
            Cut = want;
            return want;
        }

        /// <summary>Crête d'un morceau capté (avant la chaîne), au temps du tour de pompe qui le traite.</summary>
        public void ObserveCapture(long nowMs, float peakLinear)
        {
            if (!(peakLinear > thresholdLinear)) return;   // NaN : ignoré
            if (measuring)
            {
                measuring = false;
                double lead = nowMs - cutStartMs;
                LastLeadMs = lead;
                MinLeadMs = LeadMeasures == 0 ? lead : Math.Min(MinLeadMs, lead);
                LeadMeasures++;
                if (lead <= 0) LateCuts++;
            }
            lastCaptureLoudMs = nowMs;
        }

        /// <summary>
        /// Faut-il montrer ce son à la veille (SilenceGate) ? Pendant une coupure, seulement si l'envoi est déjà actif :
        /// un son de Windows seul ne réveille pas l'envoi (le Bluetooth ne s'ouvre pas pour du silence), et pendant l'envoi
        /// il compte comme du son (pas de mise en veille au milieu d'une conversation coupée par un bip).
        /// </summary>
        public static bool ShouldObserveForIdle(bool cut, GateDecision current)
        {
            return !cut || current == GateDecision.Send;
        }
    }
}
