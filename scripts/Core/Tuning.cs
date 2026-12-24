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
    public PracticeT Practice = new();
    public ThrowT Throw = new();
    public DefenseT Defense = new();
    public VerticalT Vertical = new();
    public ItemsT Items = new();
    public BotsT Bots = new();
    public VitrineT Vitrine = new();
    public TutoT Tuto = new();
    public TvT Tv = new();
    public FeelT Feel = new();
    public GagsT Gags = new();
    /// <summary>Canettes à lancer du Quartier (distributeurs touchés par une balle).</summary>
    public CanT Can = new();
    /// <summary>Lot arène : géométrie de secours, bouches à balle, recalage (champs ajoutés par le lot arène).</summary>
    public MapT Map = new();
    public VrT Vr = new();
    public PcT Pc = new();
    public SalonT Salon = new();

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
        public float HitProtection = 1.7f;
        public int MaxBallsEarly = 2, MaxBalls = 3;
        public float ThirdBallAt = 15f, PadRespawnDelay = 5f, ReserveSeconds = 2f;
        public float SpecialAnnounceAt = 55f, SpecialAt = 60f;
        public float CrateFirstAt = 20f, CrateRespawn = 20f;
        public int ItemsFromRound = 3;
        public float GroundFloatAfter = 1.5f, GroundHeight = 0.6f, FloatHeight = 1.0f, IdleReturnAfter = 3.5f;
        public float CourtReturnAfter = 2.4f, CourtReturnSpeed = 4.5f;
        public float HoldWarnAfter = 6f, HoldEscapeAfter = 8f;
        /// <summary>Lot match : rayon d'une marque de départ (m), pause entre la fin de manche et la pause (s), sommet du tir du lanceur central (m), seuil « immobile » (m), vitesse de remontée d'une balle flottante (m/s), marge hors carte (m).</summary>
        public float MarkRadius = 0.5f, RoundEndSeconds = 4f, LauncherApex = 2.5f, StillMove = 0.1f, RiseSpeed = 1.5f, OutOfMapMargin = 1f;
    }

    /// <summary>Réglages propres à l'entraînement. Les autres modes gardent les règles du match.</summary>
    public sealed class PracticeT
    {
        public float RespawnAfter = 1.25f, RegenAfter = 5f;
        public float SupplyDelay = 1.5f, GroundReturn = 1f, HumanHold = 20f;
        public float BotSkill = .32f, BotAim = .55f, BotThrowSpeed = 10.5f, BotShotGap = 2.8f;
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
        // Ajouts du lot « cœur de jeu » (hors GDD : réglages de simulation et de ressenti)
        /// <summary>Décalage de la balle tenue devant la paume (m).</summary>
        public float HoldForward = 0.08f;
        /// <summary>Après un désarmé, la charge et le verrou restent valables ce temps (s) pour un lâcher tardif ; ensuite c'est une feinte (charge à 0).</summary>
        public float ThrowGrace = 0.3f;
        public float Gravity = 9.8f, Drag = 0.008f, SpinCurve = 0.004f;
        public float Restitution = 0.5f, FloorRestitution = 0.55f, RollDecel = 0.8f;
        public int MaxDecorBounces = 2;
    }

    public sealed class DefenseT
    {
        public float Window = 0.45f, Perfect = 0.2f, Disarm = 0.6f, TwoHandGap = 0.1f, TwoHandMaxDist = 0.4f;
        public float StunNormal = 1.2f, StunPerfect = 1.7f;
        public float BodyRadius = 0.25f, CatchRadius = 0.3f, CatchMagnet = 0.5f, PickupRadius = 0.3f;
        public float ParryMinSpeed = 1.5f, ParryJudgeDist = 1f; public int ParryMaxTier = 2;
        public float TargetOnlyNear = 0.8f, PassCatchDist = 0.5f;
        // Ajouts du lot « cœur de jeu »
        /// <summary>Longueur de la capsule du corps sous la tête (m) : tête → bassin.</summary>
        public float BodyDrop = 0.7f;
        public float ShieldRadius = 0.3f;
        /// <summary>Marge (s) après le passage de la balle avant de punir une parade dans le vide.</summary>
        public float SweepSlack = 0.08f;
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
        /// <summary>Lot match : rayon de prise d'une caisse, rayon main droite/montre, seuil « montre vers la tête » (cosinus), délai d'une bombe collée au bouclier, côté de la caisse.</summary>
        public float CrateGrabRadius = 0.4f, WatchGrabRadius = 0.25f, WatchFlipDot = 0.5f, ShieldBombDelay = 0.5f, CrateSize = 0.4f;
    }

    public sealed class BotsT
    {
        /// <summary>0 = débutant, 1 = fort. Réglé par le mode vitrine pour que le joueur gagne de justesse.</summary>
        public float Skill = 0.5f;
        public float ReactionMin = 0.18f, ReactionMax = 0.45f;
        public float CatchSuccessAtSkill1 = 0.9f, FeintChance = 0.15f, PassChance = 0.25f;
        public float WalkSpeed = 1.9f;

        // --- Ajouts du lot Bots (valeurs de réglage des bots, pas des règles) ---
        /// <summary>Vitesse d'un pas de côté d'esquive (m/s), sous la limite de course de 2 m/s.</summary>
        public float DodgeSpeed = 1.95f;
        public float ThrowSpeedMin = 10f, ThrowSpeedMax = 15f, PassSpeed = 8f;
        /// <summary>Durée du geste de lancer vers l'avant (s).</summary>
        public float SwingTime = 0.15f;
        /// <summary>Garde du bras armé avant le geste (s) : min/max, selon la situation (0 = tir vif, max = charge palier 2).</summary>
        public float ChargeMin = 0f, ChargeMax = 0.6f;
        public float ThinkInterval = 0.15f;
        public float NavCell = 0.25f, AgentRadius = 0.2f;
        public float LeftHandedChance = 0.1f, LiftChance = 0.12f, CoverChance = 0.5f, StepOutDistance = 0.8f;
        /// <summary>Délai (s) avant de rejouer après un tir sans que la balle ait quitté la main (garde-fou).</summary>
        public float RecoverTime = 0.25f;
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
        public float LockWait = 0.35f;
        /// <summary>Montée de la balle par la main ouverte (s) : durée d'une prise/relâche.</summary>
        public float GrabTime = 0.25f;
        public float PerchSeconds = 6f;
        /// <summary>Lot live : un adversaire plus proche de la balle d'au moins cette marge (m) la prendra, d'où une pénalité de distance ; pénalité si le coéquipier la vise déjà.</summary>
        public float EnemyCloserMargin = 1.5f, EnemyCloserPenalty = 3f, MateBallPenalty = 8f;
        /// <summary>Lot live : facteur sur le temps de réaction à une balle lancée (le bot suit le verrou adverse, il anticipe).</summary>
        public float ReactionScale = 0.6f;
        /// <summary>Lot live2 : bonus de probabilité d'attrape (ajouté à Skill x CatchSuccessAtSkill1) : l'attrape est le moment signature.</summary>
        public float CatchBonus = 0.55f;
        /// <summary>Lot live2 : probabilité de tenter le contre dès qu'une attrape ouvre la fenêtre, et délai de réaction (s) avant le geste.</summary>
        public float CounterChance = 0.85f, CounterDelay = 0.25f;
        /// <summary>Marge de réaction visée après le stun avant l'impact, intervalle entre passes par équipe, durée d'un choix d'abri.</summary>
        public float PostStunRead = .65f, TeamPassCooldown = 4f, CoverCommit = .8f;
    }

    /// <summary>Mode vitrine (1 humain + 3 bots) : format express et difficulté adaptative (le joueur gagne de justesse).</summary>
    public sealed class VitrineT
    {
        public int Rounds = 3, RoundsToWin = 2, KoToWinRound = 3;
        public float RoundSeconds = 120f, PauseSeconds = 8f;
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
        /// <summary>Durée minimale d'un plan (s), zoom bref sur contre/KO (facteur de champ, durée), caméra casque simulée (champ, raideur du lissage en 1/s).</summary>
        public float MinShot = 2.5f, PunchZoom = 0.7f, PunchSeconds = 0.8f, HeadFov = 90f, HeadSmooth = 9f;
        /// <summary>Plan d'action serré : champ (°), distance à la paire (m), hauteur de l'objectif au-dessus du sol (m). Plan d'ensemble : un plan sur WideEvery, WideMaxSeconds au plus.</summary>
        public float ActionFovMin = 50f, ActionFovMax = 55f, ActionDistMin = 5f, ActionDistMax = 7f, ActionHeightMin = 3f, ActionHeightMax = 4f, WideMaxSeconds = 3f;
        public int WideEvery = 6;
        /// <summary>Zoom d'impact (fraction de champ retirée, montée s, retour s) et secousse du KO (amplitude m, durée s).</summary>
        public float ImpactZoom = 0.25f, ImpactIn = 0.15f, ImpactOut = 0.6f, KoShakeAmp = 0.08f, KoShakeSeconds = 0.25f;
    }

    public sealed class FeelT
    {
        public float HitstopMs = 80f;
        public bool ReduceFlashes = false;
        /// <summary>Éclat d'impact : durée de l'anneau (s) et taille de l'étoile (m). Confettis du KO (< 64), durée du fantôme (s), échelle des étoiles d'étourdi.</summary>
        public float ImpactRingSeconds = 0.25f, ImpactStarSize = 0.9f, KoGhostSeconds = 1f, StunStarScale = 0.12f;
        public int ConfettiCount = 48;
        /// <summary>Lisibilité des équipes : part de couleur d'équipe dans la coque blanche des robots (capitaine, second),
        /// lueur des inserts colorés, éclaircissement de la balle (0 = couleurs du modèle, 1 = presque blanc).</summary>
        public float TeamShellTint = 0.75f, TeamShellTintSecond = 0.85f, TeamInsertGlow = 0.4f, BallLift = 0.35f;
        /// <summary>Liseré lumineux de la balle (force, puis couleur réservée : absente du décor et des équipes).</summary>
        public float BallRim = 1.8f;
        /// <summary>Liseré de contre-jour des robots (StandardMaterial3D.Rim, teinté par la couleur d'équipe).</summary>
        public float TeamRim = 0.8f;
        /// <summary>Force du liseré émissif (fresnel additif) des coques de robot, 0 pour l'enlever.</summary>
        public float TeamFresnel = 0.9f;
        /// <summary>Finesse du liseré émissif : plus grand, plus fin.</summary>
        public float TeamFresnelPower = 2f;
        /// <summary>Façades et fond cuits du Quartier : part de désaturation (le jeu passe devant le décor).</summary>
        public float DecorDesat = 0.35f;
        /// <summary>Façades et fond cuits du Quartier : part de mélange vers le mauve du crépuscule.</summary>
        public float DecorMauve = 0.22f;
        /// <summary>Façades et fond cuits du Quartier : contraste resserré vers un gris mauve (0 = tel que cuit).</summary>
        public float DecorFlatten = 0.12f;
        /// <summary>Bleu de la coque des robots bleus : plus profond que le bleu d'équipe de l'interface.</summary>
        public string BlueShellColor = "#0a66e0";
        /// <summary>Part minimale de bleu dans la coque des robots bleus (la coque orange garde TeamShellTint).</summary>
        public float BlueShellTint = 0.92f;
        /// <summary>Lueur propre de la coque bleue : reste bleue dans l'ombre au lieu de virer au lavande.</summary>
        public float BlueShellGlow = 0.3f;
        /// <summary>Balancement du public cuit du Quartier, en mètres au sommet de la tête.</summary>
        public float CrowdSway = 0.09f;
        /// <summary>Hauteur des petits sauts du public qui sautille, en mètres.</summary>
        public float CrowdHop = 0.05f;
        /// <summary>Cadence du public, en radians par seconde.</summary>
        public float CrowdRate = 1.8f;
        /// <summary>Durée de la liesse du public après un K.O., en secondes.</summary>
        public float CrowdCheerTime = 2.5f;
        /// <summary>Multiplicateur de la hauteur des sauts du public au plus fort de la liesse (5 cm -> 35 cm).</summary>
        public float CrowdCheerBoost = 7f;
        /// <summary>Luminosité du public cuit (1 = telle que cuite) : il passe derrière les joueurs.</summary>
        public float CrowdDim = 0.75f;
        /// <summary>Confettis lancés par le public à chaque K.O., par groupe de spectateurs (0 pour aucun).</summary>
        public int CrowdConfetti = 40;
        public string BallRimColor = "#d8ff3a";
    }

    /// <summary>Gags (lot Fx, purement visuels et sonores, aucune règle) : canards-trophées empilés sur la tête à chaque K.O.,
    /// onomatopées aux touches, taches de peinture d'équipe sur les murs touchés par une balle rapide.</summary>
    public sealed class GagsT
    {
        public bool Enabled = true;
        /// <summary>Canards visibles au plus sur une tête (un seul appel de dessin par pile), écart vertical entre deux canards à la taille 1 (m, multiplié par la taille), hauteur du premier au-dessus des yeux (m), taille (1 = 15 cm).</summary>
        public int TrophyMax = 6;
        public float TrophySpacing = 0.12f, TrophyHeadOffset = 0.14f, TrophyScale = 1.5f;
        /// <summary>Taille des canards hors casque (vue TV/PC), où ils se voient de plus loin.</summary>
        public float TrophyScaleTv = 2.1f;
        /// <summary>Balancement de la pile : raideur, amortissement, poussée de la vitesse de la tête, inclinaison max (rad).</summary>
        public float SwayStiffness = 60f, SwayDamping = 7f, SwayPush = 0.6f, SwayMax = 0.5f;
        /// <summary>Mots affichés à la touche (tirés au hasard), durée (s), taille du texte (m par pixel).</summary>
        public string[] HitWords = { "PAF !", "BONK !", "POUET !", "SPLAF !", "TCHAC !", "BIM !" };
        public float HitWordSeconds = 0.8f, HitWordPixel = 0.0035f;
        /// <summary>Pas de mot à moins de cette distance (m) des yeux d'un porteur de casque (mesurée au milieu de la montée du mot).</summary>
        public float HitWordMinDistance = 2f;
        /// <summary>Vue TV/PC seulement : le mot grandit avec la distance à la caméra au-delà de HitWordTvRefDistance (m), jusqu'à HitWordTvMaxScale.</summary>
        public float HitWordTvRefDistance = 5f, HitWordTvMaxScale = 2f;
        /// <summary>Mot aussi sur la touche qui met K.O. (faux : le K.O. a déjà sa tête-baudruche, on évite d'empiler les gags).</summary>
        public bool HitWordsOnKo = false;
        /// <summary>Au K.O., la tête de la victime gonfle comme une baudruche puis se dégonfle en pétaradant : marche, taille max (× la tête), durée (s).</summary>
        public bool HeadBalloon = true;
        public float BalloonScale = 2.4f, BalloonSeconds = 1.4f;
        /// <summary>Part de la durée de la baudruche pendant laquelle la victime reste opaque avant de passer en fantôme.</summary>
        public float BalloonSolidPart = 0.75f;
        /// <summary>Sons du K.O. échelonnés (s) : gonflement, trombone triste.</summary>
        public float BalloonSoundDelay = 0.1f, TromboneDelay = 1.3f;
        /// <summary>Taches sur les couverts fixes : vitesse minimale de la balle (m/s), nombre gardé à la fois, taille (m) à 6 et à 18 m/s.</summary>
        public float WallPaintMinSpeed = 6f, WallPaintSizeMin = 0.35f, WallPaintSizeMax = 0.7f;
        public int WallPaintMax = 8;
    }

    /// <summary>
    /// Canette à lancer : une balle qui frappe un distributeur du Quartier en fait sortir une. On la ramasse comme une
    /// balle et on la lance ; elle étourdit la cible (« PSCHITT ! ») sans lui ôter de cœur. Secouée dans la main, elle
    /// gicle au contact sur tous les adversaires proches, mais finit par exploser dans la main de qui la garde trop.
    /// </summary>
    public sealed class CanT
    {
        public bool Enabled = true;
        /// <summary>Canettes à lancer présentes à la fois (au-delà, le distributeur crache une canette décorative).</summary>
        public int MaxAlive = 2;
        /// <summary>Durée de vie d'une canette libre (s) ; tenue, elle ne disparaît pas.</summary>
        public float Life = 10f;
        /// <summary>Délai (s) avant que la canette vienne flotter devant le tireur humain qui l'a fait sortir.</summary>
        public float DeliverAfter = 0.8f;
        /// <summary>Étourdissement d'une canette normale, d'une canette secouée (s), rayon du jet d'une canette secouée (m).</summary>
        public float Stun = 1.6f, ShakenStun = 2.4f, ShakenRadius = 1.2f;
        /// <summary>Après une canette, la victime n'en reprend pas d'autre pendant ce délai (s) en plus de l'étourdissement.</summary>
        public float Immunity = 2.5f;
        /// <summary>Secousse : vitesse minimale de la main (m/s) pour qu'un aller-retour compte, gain par aller-retour (0..1), perte par seconde.</summary>
        public float ShakeSpeed = 1.6f, ShakeGain = 0.12f, ShakeDecay = 0.15f;
        /// <summary>Une canette pleinement secouée tenue plus de BurstAfter s explose dans la main (étourdit le porteur).</summary>
        public float BurstAfter = 3.5f;
        /// <summary>Reprise d'une canette secouée lâchée : au moins ce délai (s) avant qu'elle explose en main.</summary>
        public float RegrabGrace = 1f;
        /// <summary>Cartes sans distributeur : première canette tirée par le lanceur central à ce moment de la manche (s), puis toutes les CannonEvery s (0 = jamais).</summary>
        public float CannonFirst = 12f, CannonEvery = 18f;
        /// <summary>Point de chute de la canette du lanceur, entre le lanceur (0) et le plot de l'équipe (1).</summary>
        public float CannonReach = 0.55f;
        /// <summary>Attrait d'une canette pour les bots sans balle : comptée plus proche de ce nombre de mètres.</summary>
        public float BotLure = 1f;
        /// <summary>Les bots visent en priorité un adversaire aspergé (bonus de score de cible).</summary>
        public float BotFocus = 4f;
        /// <summary>Affiche « SECOUE ! » / « LANCE ! » au-dessus de la canette tenue.</summary>
        public bool HandHints = true;
        /// <summary>Durée d'affichage des conseils de canette (s).</summary>
        public float HintSeconds = 3f;
        /// <summary>Taille de la canette (1 = 33 cl, 6,6 × 12 cm) : plus grande pour se lire au casque.</summary>
        public float Scale = 2f;
        /// <summary>Vibration de la main pendant la secousse : amplitude au plein, durée d'une impulsion (s).</summary>
        public float HapticShake = 0.6f, HapticPulse = 0.05f;
        /// <summary>Mot affiché sur la cible, et pour la canette secouée.</summary>
        public string Word = "PSCHITT !", ShakenWord = "SPLOUTCH !";
        /// <summary>Conseils affichés au casque les premières fois : canette sortie, canette en main.</summary>
        public string HintSpawn = "Canette ! Lance-la : elle étourdit", HintHold = "Secoue pour asperger, puis lance vite !";
        public int HintTimes = 2;
    }

    /// <summary>Réglages du lot arène (GDD § 1, § 5, § 6). Ajoutés par le lot « arène, verticalité, sécurité ».</summary>
    public sealed class MapT
    {
        /// <summary>Rayon du cylindre du lanceur central (m), non listé dans le JSON.</summary>
        public float LauncherRadius = 0.4f;
        /// <summary>Hauteur des garde-corps (m) : sous la main de lancer, ils ne coupent pas la visée.</summary>
        public float RailHeight = 0.9f;
        /// <summary>Tolérance verticale du test de colonne : un bloc dont le dessus est à moins de ce seuil du sol virtuel n'est pas « dans le corps ».</summary>
        public float ColumnEpsilon = 0.05f;
        /// <summary>Marge autour de la niche du tuyau (m) pour qu'on puisse s'y tenir sans être hors jeu (niche 0,6 m, colonne 0,6 m).</summary>
        public float NicheSlack = 0.1f;
        /// <summary>Rayon de capture d'une bouche à balle (m) et hauteur de son ouverture (m).</summary>
        public float MouthRadius = 0.4f, MouthHeight = 2.2f, MouthExitDistance = 0.5f;
        /// <summary>Recalage : durée des 2 gâchettes tenues (s), immobilité exigée de la tête (m) ; mur « de face » (repère carte, défaut +X comme PlayArea.Default).</summary>
        public float CalibHold = 2f, CalibHeadMove = 0.3f, CalibFacingX = 1f, CalibFacingZ = 0f;
        /// <summary>Grille de bord : hauteur (m) et distance supplémentaire au-delà de WarnSoft où elle commence à apparaître (m).</summary>
        public float GridHeight = 3f, GridFadeExtra = 0.5f;
        /// <summary>Hystérésis de l'alerte de bord (m).</summary>
        public float WarnHysteresis = 0.05f;
        /// <summary>Saut de tête (m/s) au-delà duquel un déplacement est une téléportation (ignoré par le détecteur de course).</summary>
        public float TeleportSpeed = 12f;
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

    /// <summary>Pilote PC (sans casque) : tester et filmer au clavier-souris.</summary>
    public sealed class PcT
    {
        public float MaxSpeed = 1.6f, BoundX = 7f, BoundZ = 3.5f, MouseSens = 0.0022f, MaxPitchDeg = 85f;
        public float ThrowSpeed = 14f, SwingTime = 0.12f, ArmBehind = 0.3f, ArmDrop = 0.05f, ArmSide = 0.2f;
        public float CatchReach = 0.55f, HandSide = 0.25f, RestDrop = 0.55f, RestForward = 0.3f, PointerRange = 8f;
    }

    /// <summary>Mode salon : déplacement au joystick, crans de rotation, vignette de confort.</summary>
    public sealed class SalonT
    {
        public float MaxSpeed = 1.8f, Smoothing = 10f, StickDead = 0.2f, SnapDegrees = 30f, SnapThreshold = 0.7f, SnapRelease = 0.4f;
        public float BoundX = 7f, BoundZ = 3.5f, VignetteMove = 0.45f, VignetteSnap = 0.8f, SnapPulse = 0.25f;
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
