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
    public FeelT Feel = new();
    public VrT Vr = new();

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
    }

    public sealed class FeelT
    {
        public float HitstopMs = 80f;
        public bool ReduceFlashes = false;
    }

    /// <summary>Lot VR : geste de lancer (modèle du prototype Lancer, validé au casque), mode salon, pointeur, mode PC. Réglages de présentation et de confort, pas de règles.</summary>
    public sealed class VrT
    {
        // Prise et lâcher (proto Lancer) : seuils avec hystérésis de la poignée, détection du lâcher en plein geste.
        public float GrabOn = 0.6f, GrabOff = 0.3f, ReleaseDrop = 0.3f, ReleaseLookbackMs = 200f;
        public float MinThrowSpeed = 1.2f, MaxThrowSpeed = 40f;
        /// <summary>Poignet et doigts que la manette ne voit pas : main mesurée à 47 km/h sur un tir appuyé = ballon à 80 km/h (tirs de jules, 18/12).</summary>
        public float StrongHandKmh = 47f, StrongShotKmh = 80f;
        /// <summary>Fermeture des doigts autour de la balle tenue (0..1).</summary>
        public float HoldClosure = 0.5f;
        // Mode salon (petit espace)
        public float SalonMaxSpeed = 1.8f, SalonStickDead = 0.15f, SalonSnapDegrees = 30f, SalonSnapOn = 0.7f, SalonSnapOff = 0.3f;
        /// <summary>Zone jouable de la carte (demi-largeur, demi-profondeur) où le mode salon borne la tête : carte 15 × 8 m moins la marge de 0,5 m.</summary>
        public float SalonHalfX = 7f, SalonHalfZ = 3.5f;
        /// <summary>Si l'espace de jeu du casque est plus petit que ça (grand côté, petit côté), le mode salon est activé.</summary>
        public float SalonAreaMinX = 14f, SalonAreaMinZ = 7f;
        public float VignetteMax = 0.85f, VignetteInSpeed = 6f, VignetteOutSpeed = 3f, SnapBlinkSeconds = 0.18f;
        // Pointeur (menus) et vibrations
        public float PointerRange = 8f;
        public float HapticScale = 1f;
        // Mode PC (clavier-souris)
        public float PcThrowSpeed = 14f, PcWalkSpeed = 2.5f, PcMouseSensitivity = 0.0022f, PcCrouchRatio = 0.6f, PcReach = 1.6f;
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
