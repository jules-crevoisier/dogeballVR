using System;
using System.Text.Json;
using Godot;

namespace EvaArene;

/// <summary>
/// Tous les réglages de jeu (GDD § Tuning Knobs), lus dans res://config/arene.json au démarrage.
/// Les valeurs par défaut ci-dessous sont celles du GDD ; le JSON les remplace champ par champ.
/// Règle d'équipe : aucune valeur de gameplay en dur dans le code, tout passe par ici.
/// </summary>
public sealed class Tuning
{
    /// <summary>Réglages en cours (jamais null).</summary>
    public static Tuning C { get; private set; } = new Tuning();

    public RemapT Remap = new();
    public SafetyT Safety = new();
    public MatchT Match = new();
    public ThrowT Throw = new();
    public DefenseT Defense = new();
    public VerticalT Vertical = new();
    public ItemsT Items = new();
    public BotsT Bots = new();
    public VitrineT Vitrine = new();
    public TutoT Tuto = new();
    public TvT Tv = new();
    public FeelT Feel = new();

    public sealed class RemapT
    {
        /// <summary>Coin nord-ouest de la carte dans le repère carte (F1).</summary>
        public float CornerX = -7.5f, CornerZ = -4f;
        public float AvatarFadeDistance = 0.6f;
    }

    public sealed class SafetyT
    {
        /// <summary>Alerte de bord graduée (proposée, à valider EVA) : douce à 1,0 m du bord réel, forte à 0,5 m.</summary>
        public float WarnSoft = 1.0f, WarnHard = 0.5f;
        public float RunSpeedLimit = 2.0f, RunSmoothing = 0.5f;
        public float DecorHandGlow = 0.15f;
        public float BodyColumnRadius = 0.3f;
        public float OutOfPlayExitDelay = 0.3f;
    }

    public sealed class MatchT
    {
        public int Rounds = 5, RoundsToWin = 3, KoToWinRound = 3;
        public float RoundSeconds = 120f, OvertimeSeconds = 30f, PauseSeconds = 20f, CountdownSeconds = 3f, StartWaitMax = 15f;
        public int Hearts = 2;
        public float RegenAfter = 10f;
        public float GhostMinTime = 3f, GhostMaxTime = 10f, RespawnInvuln = 2f;
        public int MaxBallsEarly = 2, MaxBalls = 3;
        public float ThirdBallAt = 15f, PadRespawnDelay = 5f, ReserveSeconds = 2f;
        public float SpecialAnnounceAt = 55f, SpecialAt = 60f;
        public float CrateFirstAt = 20f, CrateRespawn = 20f;
        public int ItemsFromRound = 3;
        public float GroundFloatAfter = 1.5f, GroundHeight = 0.6f, FloatHeight = 1.0f, IdleReturnAfter = 5f;
        public float HoldWarnAfter = 6f, HoldEscapeAfter = 8f;
    }

    public sealed class ThrowT
    {
        public float ArmBehind = 0.05f, DisarmFront = 0.15f, DisarmFrontTime = 0.1f, ArmMinBelowHead = 0.35f;
        public float ChargeFreezeSpeed = 1.0f, TrackingGrace = 0.5f;
        public float LockCone = 20f, LockSwitchCone = 25f, LockSwitchTime = 0.2f, LockMinDist = 1.2f, LockMaxDist = 15f;
        public float LockDistanceWeight = 0.5f, ReleaseKeepLockCone = 60f;
        public float TierEvery = 0.5f; public int ChargeMaxTier = 2; public float OverheatAfter = 1.5f;
        public float VMinLocked = 8f, VClampMax = 13f, TierBonus = 0.1f, VMax = 17f, TMin = 0.45f;
        public float CounterSpeed = 19f, CounterWindow = 1.5f;
        public float HomingRate = 90f, FreeTime = 0.3f, TargetVelSmoothing = 0.1f, LateGravity = 0.3f, AimAboveTorso = 0.15f;
        public float LosLostDrop = 0.2f, IntangibleFirst = 1.2f, SlowdownCone = 30f;
        public float PassCone = 35f, PassVMin = 6f, PassVMax = 10f, PassApex = 0.6f, AssistWindow = 1f, AssistCone = 30f;
        public float BallRadius = 0.09f;
    }

    public sealed class DefenseT
    {
        public float Window = 0.45f, Perfect = 0.2f, Disarm = 0.6f, TwoHandGap = 0.1f, TwoHandMaxDist = 0.4f;
        public float StunNormal = 1.2f, StunPerfect = 1.7f;
        public float BodyRadius = 0.25f, CatchRadius = 0.3f, CatchMagnet = 0.5f, PickupRadius = 0.3f;
        public float ParryMinSpeed = 1.5f, ParryJudgeDist = 1f; public int ParryMaxTier = 2;
        public float TargetOnlyNear = 0.8f, PassCatchDist = 0.5f;
    }

    public sealed class VerticalT
    {
        public float LiftCrouchTime = 0.8f, LiftTravel = 1.5f, CrouchRatio = 0.72f;
        public float PerchMax = 8f, LiftCooldown = 5f, FadeAlpha = 0.5f, FadeTime = 0.3f, RailWarn = 1f;
        public float PipeCrouchTime = 0.5f, PipeCooldown = 3f, TerraceMax = 10f, BallPipeDelay = 0.5f;
    }

    public sealed class ItemsT
    {
        public float BombFuse = 4f, BombMinAfterThrow = 1.5f, BombRadius = 2f, BombStickExplode = 1.5f, DefuseHold = 0.5f, DefusedFuse = 3f;
        public float ShieldTime = 8f, ShieldRaiseWindow = 0.15f, ShieldRaiseSpeed = 1f, ShieldFaceCone = 45f;
        public float WeightBomb = 50f, WeightShield = 50f, CatchUpBonus = 0.5f;
        public float HeldItemExpire = 20f;
    }

    public sealed class BotsT
    {
        /// <summary>0 = débutant, 1 = fort. Réglé par le mode vitrine pour que le joueur gagne de justesse.</summary>
        public float Skill = 0.5f;
        public float ReactionMin = 0.18f, ReactionMax = 0.45f;
        public float CatchSuccessAtSkill1 = 0.75f, FeintChance = 0.15f, PassChance = 0.25f;
        public float WalkSpeed = 1.4f;

        // --- Ajouts du lot Bots (valeurs de réglage des bots, pas des règles) ---
        /// <summary>Vitesse d'un pas de côté d'esquive (m/s), sous la limite de course de 2 m/s.</summary>
        public float DodgeSpeed = 1.8f;
        public float ThrowSpeedMin = 11f, ThrowSpeedMax = 16f, PassSpeed = 8f;
        /// <summary>Durée du geste de lancer vers l'avant (s).</summary>
        public float SwingTime = 0.15f;
        /// <summary>Garde du bras armé avant le geste (s) : min/max, selon la situation (0 = tir vif, max = charge palier 2).</summary>
        public float ChargeMin = 0f, ChargeMax = 1.2f;
        public float ThinkInterval = 0.15f;
        public float NavCell = 0.25f, AgentRadius = 0.32f;
        public float LeftHandedChance = 0.1f, LiftChance = 0.12f, CoverChance = 0.6f, StepOutDistance = 0.8f;
        /// <summary>Délai (s) avant de rejouer après un tir sans que la balle ait quitté la main (garde-fou).</summary>
        public float RecoverTime = 0.4f;
        /// <summary>Vitesse angulaire max du regard (°/s) et du corps (°/s).</summary>
        public float GazeTurnRate = 260f, BodyTurnRate = 200f;
        /// <summary>Hauteur de la tête accroupie, en part de la taille debout (sous CrouchRatio).</summary>
        public float CrouchHeadRatio = 0.62f;
        public float WalkAccel = 4f;
        /// <summary>Tolérance (m) pour considérer qu'une marque / un point est atteint.</summary>
        public float ArriveRadius = 0.18f;
        /// <summary>Portée de détection d'un lancer adverse (m) et distance de tir préférée (min, max).</summary>
        public float ShootMin = 3f, ShootMax = 10f;
        /// <summary>Durée max (s) de recherche de verrou avant de tirer quand même.</summary>
        public float LockWait = 0.7f;
        /// <summary>Montée de la balle par la main ouverte (s) : durée d'une prise/relâche.</summary>
        public float GrabTime = 0.25f;
        public float PerchSeconds = 6f;
    }

    /// <summary>Mode vitrine (1 humain + 3 bots) : format express et difficulté adaptative (le joueur gagne de justesse).</summary>
    public sealed class VitrineT
    {
        public int Rounds = 3, RoundsToWin = 2, KoToWinRound = 3;
        public float RoundSeconds = 120f;
        /// <summary>Objets et tuyaux dès cette manche.</summary>
        public int ItemsFromRound = 2;
        /// <summary>Tuyaux à joueur dès cette manche (information pour le lot arène : non lu par les bots).</summary>
        public int PipesFromRound = 2;
        public float StartSkill = 0.4f, SkillMin = 0.12f, SkillMax = 0.85f;
        /// <summary>Compétence retirée/ajoutée par KO d'écart (bot mène = baisse).</summary>
        public float SkillPerKo = 0.12f;
        /// <summary>Glissement de la compétence vers sa cible (par seconde).</summary>
        public float SkillSlew = 0.15f;
        /// <summary>Compétence du coéquipier bot (fixe, il aide sans dominer).</summary>
        public float MateSkill = 0.45f;
        /// <summary>Compétence des bots en mode spectacle (jolis duels).</summary>
        public float SpectacleSkill = 0.7f;
        public float AutoStartSeconds = 40f;
        public float EndScreenSeconds = 10f;
    }

    /// <summary>Tuto de 30 s : durées des étapes (le joueur peut toujours passer).</summary>
    public sealed class TutoT
    {
        public float StepMaxSeconds = 9f, StepDoneSeconds = 1.2f, ArmHold = 0.6f;
        public float TargetDistance = 4f, PanelDistance = 1.25f;
        public float CatchBotSpeed = 9f, CatchFlightMin = 0.9f;
    }

    /// <summary>Caméra TV (spectacle, miroir PC, tournage).</summary>
    public sealed class TvT
    {
        public float CutMin = 2.2f, CutMax = 5.5f, WideHeight = 5.5f, Fov = 62f, ClearRadius = 0.35f;
        public float CloseDistance = 1.8f, ReceiverHold = 1.8f, CatwalkHeight = 3.6f;
    }

    public sealed class FeelT
    {
        public float HitstopMs = 80f;
        public bool ReduceFlashes = false;
    }

    static JsonSerializerOptions Options => new() { IncludeFields = true, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Charge res://config/arene.json (absent ou invalide : valeurs du GDD, avec un avertissement).</summary>
    public static void Load(string path = "res://config/arene.json")
    {
        try
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            if (f == null) { GD.PushWarning($"[Tuning] {path} introuvable : valeurs du GDD"); return; }
            var t = JsonSerializer.Deserialize<Tuning>(f.GetAsText(), Options);
            if (t != null) C = t;
        }
        catch (Exception e) { GD.PushWarning($"[Tuning] {path} illisible ({e.Message}) : valeurs du GDD"); }
    }

    /// <summary>Remplace les réglages (tests).</summary>
    public static void Set(Tuning t) => C = t;

    /// <summary>Écrit les réglages par défaut en JSON (outil : régénérer config/arene.json).</summary>
    public static string DefaultsJson() => JsonSerializer.Serialize(new Tuning(), new JsonSerializerOptions { IncludeFields = true, WriteIndented = true });
}
