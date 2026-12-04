using System.Collections.Generic;
using Godot;
using DogeballVR.Visual;

namespace DogeballVR.Gameplay;

/// <summary>
/// Balle de dodgeball. Côté hôte (autorité) : physique et touches. Côté clients : affichage.
/// Charge de passe (0 à 3) : une passe d'un allié donne le palier 1 (pas plus), une attrape parfaite +1 ; la balle devient plus lumineuse.
/// Le palier ne change jamais les dégâts (1 cœur par coup, voir KcRules.Damage) : au casque il raccourcit la fenêtre d'attrape
/// normale de celui qui reçoit la balle, au clavier-souris il rend le tir plus rapide (+15 % par palier).
/// </summary>
public partial class Ball : RigidBody3D
{
    public const int MaxCharge = 3;
    public const float HitMinSpeed = 5f; // en dessous, la balle ne blesse pas (vol minimal VR : 5,5 m/s au lancer, l'amortissement ne doit pas la désarmer)
    public const float LobHitMinSpeed = 4.5f;   // une cloche arrive presque à la verticale : seuil plus bas

    /// <summary>Réglages de la map (voir BallRulesDef) : gravité, et durée de vol après laquelle la balle ne blesse plus.</summary>
    public static float GravityFactor { get; set; } = 0.6f;
    public static float MaxFlightSeconds { get; set; }

    /// <summary>Distance au plus proche adversaire au moment du lancer (mesure de portée, remplie par le MatchController).</summary>
    public float ThrowDistance { get; set; } = -1f;
    public static event System.Action<Ball>? Released;
    /// <summary>Un adversaire attrape une balle lancée vite : (id du receveur, attrape parfaite). Statistiques ; le cœur rendu n'existe plus que si la map le demande (catchHealsHeart).</summary>
    public static event System.Action<int, bool>? CaughtThrow;
    double flightTime;

    /// <summary>Balle spéciale (une famille par match, voir specialBalls dans les maps) : 0 normale, 1 bombe, 2 rebond.</summary>
    public const int KindNormal = 0, KindBomb = 1, KindBounce = 2, KindExploded = 3;   // 3 : bombe explosée, envoyée aux clients 0,15 s avant sa disparition
    public const float BombRadius = 3f;
    static readonly Color BombColor = new(1f, 0.8f, 0.1f), BounceColor = new(0.7f, 0.4f, 1f);
    /// <summary>Une bombe explose : position, équipe et id du tireur, id de la cible déjà touchée (exclue du souffle).</summary>
    public static event System.Action<Vector3, int, int, int>? Exploded;
    int kind;
    double sinceRelease;
    bool exploded;
    double explodedFor;
    public bool HasExploded => exploded || kind == KindExploded;   // client : la marionnette de type 3 compte aussi
    public int Kind
    {
        get => kind;
        set
        {
            kind = value;
            if (core != null) core.MaterialOverride = Materials.Glow(KindColor() ?? Palette.BallCore, 1f);
            ShowDecor();
            UpdateLook();
        }
    }
    /// <summary>Modèles Blender (tools/blender/ball_kit.py), un par type de balle : coque en caoutchouc peinte et couture « Rainure »
    /// lumineuse, teintée ici à la couleur de l'équipe qui lance (ou du type quand la balle est neutre).</summary>
    readonly Node3D?[] decor = new Node3D?[3];
    Node3D visualPivot = null!;
    Node3D? bombSpark;
    StandardMaterial3D seamMaterial = null!;
    static GradientTexture2D? shadowTex;
    public static void ClearCache() => shadowTex = null;
    bool modeled;
    float bouncePop;

    void AddDecor()
    {
        seamMaterial = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, EmissionEnergyMultiplier = 2.4f };
        string[] names = { "balle_normale", "balle_bombe", "balle_rebond" };
        for (int i = 0; i < names.Length; i++)
        {
            var model = Visual.ModelLibrary.Instance(names[i]);
            if (model == null) continue;
            model.GetNodeOrNull<Node3D>("Balle")?.QueueFree();   // ancien modèle : le cœur procédural suffit
            if (model.FindChild("Rainure", true, false) is MeshInstance3D seam) { seam.MaterialOverride = seamMaterial; modeled = true; }
            if (i == KindBomb) bombSpark = model.FindChild("Etincelle", true, false) as Node3D;
            model.Visible = i == kind || (kind > KindBounce && i == 0);
            decor[i] = model;
            visualPivot.AddChild(model);
        }
    }

    void ShowDecor()
    {
        for (int i = 0; i < decor.Length; i++)
            if (decor[i] != null) decor[i]!.Visible = i == (kind <= KindBounce ? kind : 0);
    }

    Color? KindColor() => kind == KindBomb ? BombColor : kind == KindBounce ? BounceColor : null;
    MeshInstance3D? core;

    // Halo visuel plus grand que la hitbox (rayon 0,11 m) : lisibilité en VR, gameplay inchangé.
    // Palier 0 discret, palier 1 un peu plus lumineux, palier 2 binaire et très marqué : double halo + anneau orbital (voir UpdateLook).
    // Le double halo ne veut plus dire « KO » mais « attrape plus tôt » (VR : fenêtre plus courte ; PC : balle plus rapide).
    static readonly float[] HaloScale = { 1.0f, 1.12f, 1.35f, 1.5f };
    static readonly float[] HaloAlpha = { 0.22f, 0.32f, 0.6f, 0.75f };
    static readonly float[] PulseHz = { 0f, 0f, 2.5f, 2.5f };   // sous les 3 Hz (confort)
    /// <summary>Vitesse de lancer retenue par l'hôte (m/s) : l'attrape parfaite exige encore 80 % de cette vitesse. 0 = inconnue.</summary>
    public float SpeedCap { get; set; }
    // Traînée échantillonnée au temps (et non par image) : même longueur à 20, 60 ou 144 images/s.
    const double TrailStep = 0.015;                            // un point toutes les 15 ms
    const double TrailSeconds = 0.18;                          // durée couverte par le ruban
    const float TrailWidthMin = 0.12f, TrailWidthMax = 0.25f;  // largeur à la balle (m), selon la vitesse
    const float TrailWideSpeed = 22f;                          // vitesse donnant la largeur maximale (m/s)
    const float TrailMinSpeed = HitMinSpeed;                   // = seuil de blessure

    /// <summary>Identifiant réseau, attribué par l'hôte.</summary>
    public int NetId { get; set; }

    /// <summary>Côté client : simple image de la balle de l'hôte, sans physique.</summary>
    public bool IsPuppet { get; private set; }
    /// <summary>Client : tant que ce joueur local tient la marionnette, elle suit sa main sans attendre les snapshots (pas de retard, taille réduite).</summary>
    public Node3D? LocalHoldOverride { get; set; }
    /// <summary>
    /// Point de la main où l'avatar du porteur montre la balle, tant que <see cref="ShownFor"/> la tient. Marionnette (client) :
    /// la balle y est déplacée (avatar en retard d'affichage, balle extrapolée en avance). Balle de jeu (hôte) : seuls les
    /// visuels s'y décalent, le corps physique reste au point de tenue du jeu (point de lâcher inchangé).
    /// </summary>
    public Node3D? ShownAt { get; set; }
    public int ShownFor { get; set; } = -1;
    Vector3 shownOffset;   // balle de jeu montrée dans une main : écart monde des visuels, ramené à zéro en 80 ms au lâcher
    readonly System.Collections.Generic.Dictionary<Node3D, Vector3> shifted = new();   // décalage appliqué à chaque visuel

    /// <summary>Position où la balle se voit (centre des visuels).</summary>
    public Vector3 ShownPosition => GlobalPosition + shownOffset;

    /// <summary>Position de jeu : celle de l'hôte (marionnette : dernier état reçu, même quand elle s'affiche dans une main).</summary>
    public Vector3 NetPosition => IsPuppet ? netTarget : GlobalPosition;

    bool Shown => IsHeld && ShownFor == OwnerPlayerId && ShownAt != null && IsInstanceValid(ShownAt);

    void ShiftVisuals(float dt)
    {
        if (!IsPuppet && Shown) shownOffset = ShownAt!.GlobalPosition - GlobalPosition;
        else if (shownOffset != Vector3.Zero)
            shownOffset = shownOffset.LengthSquared() < 1e-6f ? Vector3.Zero : shownOffset.Lerp(Vector3.Zero, 1f - Mathf.Exp(-40f * dt));
        if (shownOffset == Vector3.Zero && shifted.Count == 0) return;
        var local = shownOffset == Vector3.Zero ? Vector3.Zero : ToLocal(GlobalPosition + shownOffset);
        foreach (var child in GetChildren())
        {
            if (child is not Node3D n || n is CollisionShape3D || n.TopLevel) continue;
            shifted.TryGetValue(n, out var applied);   // visuel ajouté entre-temps (alerte, effets) : rien d'appliqué encore
            if (applied.IsEqualApprox(local)) continue;
            n.Position += local - applied;
            if (local == Vector3.Zero) shifted.Remove(n); else shifted[n] = local;
        }
        if (local == Vector3.Zero) shifted.Clear();
    }
    bool overridden;
    Vector3 netTarget;

    public int OwnerPlayerId { get; private set; } = -1;
    public int OwnerTeam { get; private set; } = -1;
    /// <summary>Dernière équipe à avoir tenu la balle (reste valable après une touche) : une balle perdue revient à l'autre camp.</summary>
    public int LastTeam { get; private set; } = -1;
    public int Charge { get; private set; }
    public bool IsHeld { get; private set; }

    /// <summary>Mode de lancer : 0 tir tendu, 1 lob (cloche, blesse), 2 passe (cloche guidée vers un allié, ne blesse personne).</summary>
    public const int ModeLob = 1, ModePass = 2;
    public int ThrowMode { get; private set; }
    public bool IsPass => ThrowMode == ModePass;
    public const float ArcGravity = 9.8f, ArcMaxSeconds = 2.6f;   // en cloche la balle retombe à pleine gravité ; durée de vol plafonnée
    double arcTime;

    /// <summary>Temps passé immobile au sol (s) : au-delà, la balle est recyclée et réapparaît dans une autre zone.</summary>
    public double RestTime { get; private set; }

    StandardMaterial3D haloMaterial = null!;
    StandardMaterial3D halo2Material = null!;
    MeshInstance3D halo = null!;
    MeshInstance3D halo2 = null!;
    MeshInstance3D orbit = null!;
    StandardMaterial3D outlineMaterial = null!;
    MeshInstance3D outline = null!;
    StandardMaterial3D flightMaterial = null!;
    MeshInstance3D flightHalo = null!;
    float flightLit;   // 0 → 1 : balle lancée en vol (liseré et halo à la couleur du lanceur)
    MeshInstance3D? alertMarker;
    MeshInstance3D? bombRing;
    bool alert;
    Color alertColor = Colors.White;
    MeshInstance3D shadow = null!;
    MeshInstance3D trail = null!;
    ImmediateMesh trailMesh = null!;
    readonly List<(Vector3 Pos, double Time)> trailPoints = new();
    double visualTime;

    /// <summary>Effet de courbe : vitesse angulaire du poignet au lâcher (rad/s, axe vertical).</summary>
    float curveSpin;

    public static Ball Create()
    {
        var ball = new Ball { Name = "Ball" };
        ball.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.11f } });
        ball.visualPivot = new Node3D { Name = "VisualPivot" };
        ball.AddChild(ball.visualPivot);
        ball.core = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.15f, Height = 0.30f },
            MaterialOverride = Materials.Glow(Palette.BallCore, 1f),
        };
        ball.visualPivot.AddChild(ball.core);
        ball.AddDecor();
        ball.core.Visible = !ball.modeled;   // la coque du modèle remplace la sphère procédurale
        var outline = Materials.Flat(Palette.Panel);
        outline.CullMode = BaseMaterial3D.CullModeEnum.Front;
        outline.EmissionEnabled = true;
        outline.Emission = Colors.Black;
        ball.outlineMaterial = outline;
        ball.outline = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.168f, Height = 0.336f, RadialSegments = 24, Rings = 12 }, MaterialOverride = outline };
        ball.AddChild(ball.outline);
        // Halo de vol
        ball.flightMaterial = Materials.Additive(new Color(Palette.BallCore, 0f));
        ball.flightHalo = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.25f, Height = 0.5f, RadialSegments = 16, Rings = 8 }, MaterialOverride = ball.flightMaterial, Visible = false };
        ball.AddChild(ball.flightHalo);
        ball.outline.Visible = true;
        ball.haloMaterial = Materials.Additive(Palette.BallCore);
        ball.halo = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, RadialSegments = 16, Rings = 8 },
            MaterialOverride = ball.haloMaterial,
        };
        ball.AddChild(ball.halo);
        ball.halo2Material = Materials.Additive(Palette.BallCore);
        ball.halo2 = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 16, Rings = 8 }, MaterialOverride = ball.halo2Material, Visible = false };
        ball.AddChild(ball.halo2);
        ball.orbit = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.27f, OuterRadius = 0.31f, Rings = 24, RingSegments = 8 }, MaterialOverride = ball.haloMaterial, Visible = false };
        ball.AddChild(ball.orbit);
        // Ombre portée radiale douce au sol sous la balle
        shadowTex ??= new GradientTexture2D
        {
            Gradient = new Gradient { Offsets = new[] { 0f, 0.5f, 1f }, Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0) } },
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64,
        };
        var shadowMat = new StandardMaterial3D
        {
            AlbedoTexture = shadowTex,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.04f, 0.06f, 0.12f, 0.45f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        ball.shadow = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(0.42f, 0.42f) },
            MaterialOverride = shadowMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
        };
        ball.AddChild(ball.shadow);
        ball.trailMesh = new ImmediateMesh();
        ball.trail = new MeshInstance3D { Mesh = ball.trailMesh, MaterialOverride = Materials.Additive(Colors.White), TopLevel = true };
        ball.AddChild(ball.trail);
        ball.UpdateLook();
        return ball;
    }

    /// <summary>Balle marionnette (client) : gelée, déplacée uniquement par les snapshots de l'hôte.</summary>
    public static Ball CreatePuppet(int netId)
    {
        var ball = Create();
        ball.NetId = netId;
        ball.IsPuppet = true;
        ball.Freeze = true;
        ball.FreezeMode = FreezeModeEnum.Static;
        return ball;
    }

    /// <summary>Applique l'état envoyé par l'hôte (position lissée dans _Process).</summary>
    public void ApplyNet(Vector3 position, Vector3 velocity, int team, int ownerId, int charge, bool held, bool pass = false, int kind = 0)
    {
        if (kind != Kind) Kind = kind;
        ThrowMode = pass ? ModePass : 0;   // marionnette : sert au HUD et à la prise automatique d'une passe
        bool first = netTarget == Vector3.Zero;
        netTarget = position;
        if (first || GlobalPosition.DistanceTo(position) > 3f) GlobalPosition = position;
        // Client : Hold et Release ne tournent que chez l'hôte, les effets de prise et de lancer partent des changements d'état.
        if (!first && held && !IsHeld)
        {
            bool steal = OwnerTeam >= 0 && OwnerTeam != team && LinearVelocity.Length() >= HitMinSpeed;
            bool fromAlly = !steal && OwnerTeam == team && OwnerPlayerId >= 0 && OwnerPlayerId != ownerId && LinearVelocity.Length() > 1f;
            Visual.BallFx.Caught(this, GlobalPosition, LinearVelocity, team, steal ? Visual.BallFx.Catch.Steal : fromAlly ? Visual.BallFx.Catch.Pass : Visual.BallFx.Catch.Pickup, false);
        }
        else if (!first && !held && IsHeld) Visual.BallFx.Thrown(this, position, velocity, team, charge, ThrowMode);
        LinearVelocity = velocity;
        OwnerTeam = team;
        OwnerPlayerId = ownerId;
        Charge = charge;
        IsHeld = held;
        UpdateLook();
    }

    public override void _Ready()
    {
        AddToGroup("balls");
        AddChild(new Visual.BallChargeFx { Ball = this });   // anneaux et étincelles des paliers de charge
        Mass = 0.6f;
        GravityScale = GravityFactor; // un peu flottante, plus lisible en VR
        ContinuousCd = true;
        LinearDamp = 0.1f;   // faible : la portée vient surtout de la gravité réduite et du vol limité
        AngularDamp = 2f;
        PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0.55f, Friction = 1.2f };
        if (!IsPuppet)
        {
            ContactMonitor = true;   // bombe : explose au contact du décor
            MaxContactsReported = 4;
            BodyEntered += OnContact;
        }
    }

    /// <summary>
    /// Palier après une prise. Balle reçue d'un allié : palier 1 au plus, comme Knockout City (sinon deux passes donnent un KO
    /// en un coup sans risque) ; un palier déjà plus haut est gardé. Balle prise à l'adversaire : palier 0, ou charge gardée +1 sur attrape parfaite
    /// (une passe interceptée : palier 1 au plus).
    /// </summary>
    public static int ChargeOnCatch(int charge, bool fromAlly, bool fromOpponent, bool perfect, bool wasPass = false)
    {
        if (fromAlly) return Mathf.Max(charge, 1);
        // Attrape parfaite : la balle garde sa charge, +1. Une passe interceptée monte au palier 1 au plus (sinon intercepter une passe
        // alliée au palier 1 donnait une balle de KO au palier 2, et passer devenait un risque sans contrepartie).
        if (fromOpponent) return perfect ? Mathf.Min(charge + 1, wasPass ? 1 : MaxCharge) : 0;
        return charge;
    }

    /// <summary>Un joueur attrape la balle. Passe d'un allié : palier 1. Balle volée à l'adversaire (tir ou passe interceptée) : charge à zéro (gardée +1 si parfaite).</summary>
    public void Hold(Node3D hand, int playerId, int team, bool perfect = false)
    {
        if (OwnerTeam >= 0 && OwnerTeam != team && LinearVelocity.Length() >= HitMinSpeed) CaughtThrow?.Invoke(playerId, perfect);
        bool fromAlly = OwnerTeam == team && OwnerPlayerId >= 0 && OwnerPlayerId != playerId;
        CatchFx(team, playerId, perfect);
        int next = ChargeOnCatch(Charge, fromAlly, OwnerTeam != team, perfect, IsPass);
        if (next != Charge) { ResetCharge(); for (int i = 0; i < next; i++) AddCharge(); }
        EndArc();
        SpeedCap = 0;
        OwnerPlayerId = playerId;
        OwnerTeam = team;
        LastTeam = team;
        IsHeld = true;
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        Freeze = true;
        FreezeMode = FreezeModeEnum.Kinematic;
        Reparent(hand, false);
        Position = Vector3.Zero;
        bouncePop = 0f;
        visualPivot.Basis = Basis.Identity;
        UpdateLook();
    }

    public void Release(Vector3 velocity, float spin, int mode = 0)
    {
        var world = GetTree().CurrentScene;
        var xf = GlobalTransform;
        Reparent(world, false);
        GlobalTransform = xf.Orthonormalized();   // la main du joueur PC est réduite : la balle lâchée reprend sa taille
        IsHeld = false;
        Freeze = false;
        curveSpin = spin;
        LinearVelocity = velocity;
        flightTime = 0;
        sinceRelease = 0;
        ThrowMode = mode;
        arcTime = 0;
        LinearDampMode = mode == 0 ? DampMode.Combine : DampMode.Replace;   // en cloche : aucun frottement (le défaut du projet s'ajouterait sinon)
        LinearDamp = mode == 0 ? 0.1f : 0f;
        GravityScale = mode == 0 ? GravityFactor : 1f;   // cloche : gravité pleine (9,8 m/s², voir ArcGravity)
        if (kind == KindBomb && velocity.Length() < LobHitMinSpeed) Spent();   // lâchée sans élan (tacle, KO) : bombe neutre, pas d'explosion aux pieds
        bouncePop = 0.20f;
        Released?.Invoke(this);
        Visual.BallFx.Thrown(this, GlobalPosition, velocity, OwnerTeam, Charge, mode);   // lâcher sans élan (KO, bot) : rien
    }

    /// <summary>Effet de prise (BallFx), avant que la balle ne passe dans la main : tir adverse, passe d'un allié ou ramassage.</summary>
    void CatchFx(int team, int playerId, bool perfect)
    {
        if (!IsInsideTree()) return;
        bool steal = OwnerTeam >= 0 && OwnerTeam != team && LinearVelocity.Length() >= HitMinSpeed;
        bool pass = !steal && OwnerTeam == team && OwnerPlayerId >= 0 && OwnerPlayerId != playerId && LinearVelocity.Length() > 1f;
        var how = steal ? Visual.BallFx.Catch.Steal : pass ? Visual.BallFx.Catch.Pass : Visual.BallFx.Catch.Pickup;
        Visual.BallFx.Caught(this, GlobalPosition, LinearVelocity, team, how, perfect);
    }

    /// <summary>La balle a touché : elle devient neutre (plus personne n'est blessé tant qu'elle n'est pas reprise).</summary>
    void EndArc()
    {
        ThrowMode = 0;
        LinearDampMode = DampMode.Combine;
        LinearDamp = 0.1f;
        GravityScale = GravityFactor;
    }

    /// <summary>Test headless : fait passer la balle pour un tir de ce joueur.</summary>
    public void MarkThrown(int team, int playerId)
    {
        OwnerTeam = team;
        OwnerPlayerId = playerId;
        LastTeam = team;
        sinceRelease = 1;
        UpdateLook();
    }

    ulong lastBounceMs;

    void OnContact(Node body)
    {
        // son de rebond au contact du décor (hôte seulement : les clients n'ont pas la physique) ; aucune incidence sur la trajectoire
        if (!IsHeld && kind != KindBomb && body is not Ball && body is not Hurtbox && LinearVelocity.Length() is float v && v > 1.5f && Time.GetTicksMsec() - lastBounceMs > 110)
        {
            lastBounceMs = Time.GetTicksMsec();
            bouncePop = Mathf.Clamp(v / 14f, 0.14f, 0.34f);
            Audio.Sfx.Play(this, Audio.SfxKind.Bounce, GlobalPosition, 1.05f - Mathf.Min(v, 20f) * 0.008f, Mathf.Clamp(-16f + v * 1.1f, -16f, 0f));
        }
        if (exploded || kind != KindBomb || IsHeld || body is Ball || body is Hurtbox || OwnerTeam < 0 || IsPass) return;
        if (sinceRelease < 0.12) return;   // pas dans la main qui la lâche
        Explode(-1, OwnerTeam, OwnerPlayerId);
    }

    /// <summary>Explosion de la bombe : la balle est consommée, le MatchController applique les dégâts autour d'elle.</summary>
    public void Explode(int exceptId, int team, int shooter)
    {
        if (exploded || IsPuppet) return;
        exploded = true;
        Spent();
        kind = KindExploded;
        RemoveFromGroup("balls");   // plus ramassable ni comptée ; le snapshot l'envoie encore via le groupe « exploded_balls »
        AddToGroup("exploded_balls");
        SetDeferred(RigidBody3D.PropertyName.Freeze, true);   // différé : on est dans un callback physique
        Visible = false;
        SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject3D.PropertyName.CollisionMask, 0u);
        Exploded?.Invoke(GlobalPosition, team, shooter, exceptId);
    }

    public void Spent()
    {
        EndArc();
        OwnerPlayerId = -1;
        OwnerTeam = -1;
        ResetCharge();
        UpdateLook();
    }

    public void AddCharge()
    {
        Charge = Mathf.Min(Charge + 1, MaxCharge);
        UpdateLook();
    }

    public void ResetCharge()
    {
        Charge = 0;
        UpdateLook();
    }

    void UpdateLook()
    {
        if (PhysicsMaterialOverride != null) PhysicsMaterialOverride.Bounce = kind == KindBounce && OwnerTeam >= 0 ? 0.95f : 0.55f;   // rebond seulement une fois lancée : neutre, elle reste sur la plaque
        var c = OwnerTeam < 0 && KindColor() is Color kc ? kc : Palette.Team(OwnerTeam);
        if (seamMaterial != null)
        {
            seamMaterial.AlbedoColor = c;
            seamMaterial.Emission = c;
            seamMaterial.EmissionEnergyMultiplier = 1.6f + 0.9f * Charge;   // couture plus vive à chaque palier
        }
        c.A = HaloAlpha[Charge] * (modeled && Charge < 2 ? 0.45f : 1f);   // modèle : la couture porte la couleur, halo discret aux bas paliers
        haloMaterial.AlbedoColor = c;
        var c2 = c; c2.A = 0.3f;
        halo2Material.AlbedoColor = c2;
        halo2.Visible = Charge >= 2;
        orbit.Visible = Charge >= 2;
    }

    public override void _Process(double delta)
    {
        visualTime += delta;
        if (IsPuppet && IsHeld && LocalHoldOverride != null && IsInstanceValid(LocalHoldOverride))
        {
            GlobalTransform = LocalHoldOverride.GlobalTransform;
            Visible = true;
            netTarget = GlobalPosition;
            overridden = true;
        }
        else if (IsPuppet && Shown)
        {
            if (overridden) { Scale = Vector3.One; GlobalTransform = new Transform3D(GlobalTransform.Basis.Orthonormalized(), GlobalPosition); overridden = false; }
            GlobalPosition = ShownAt!.GlobalPosition;   // netTarget garde la position de jeu (NetPosition) : le lâcher en repart
            Visible = true;
        }
        else if (IsPuppet)
        {
            if (kind == KindExploded) Visible = false;
            else if (!Visible) Visible = true;      // masquée à l'envoi d'un lancer, visible dès que l'hôte l'a lâchée
            if (overridden) { Scale = Vector3.One; GlobalTransform = new Transform3D(GlobalTransform.Basis.Orthonormalized(), GlobalPosition); overridden = false; }
            // Extrapolation entre deux snapshots (vitesse reçue), puis lissage vers la cible.
            netTarget += LinearVelocity * (float)delta;
            GlobalPosition = GlobalPosition.Lerp(netTarget, 1f - Mathf.Exp(-22f * (float)delta));
        }
        ShiftVisuals((float)delta);
        float dt = (float)delta;
        bouncePop = Mathf.MoveToward(bouncePop, 0f, dt * 2.8f);
        float spd = LinearVelocity.Length();
        float stretch = !IsHeld && spd > 6f ? Mathf.Clamp((spd - 6f) / 28f, 0f, 0.20f) : 0f;
        float pop = bouncePop > 0.001f ? Mathf.Sin(bouncePop * 18f) * bouncePop * 0.45f : 0f;
        if (!IsHeld && spd > 6f)
        {
            var dir = LinearVelocity / spd;
            var b = Basis.LookingAt(dir, Mathf.Abs(dir.Y) > 0.95f ? Vector3.Right : Vector3.Up);
            var inv = GlobalTransform.Basis.Orthonormalized().Inverse() * b;
            var diag = new Basis(new Vector3(1f - stretch * 0.45f + pop, 0, 0), new Vector3(0, 1f - stretch * 0.45f - pop, 0), new Vector3(0, 0, 1f + stretch));
            visualPivot.Basis = inv * diag * inv.Transposed();
        }
        else if (bouncePop > 0.001f)
            visualPivot.Basis = Basis.Identity.Scaled(new Vector3(1f + pop, 1f - pop, 1f + pop));
        else
            visualPivot.Basis = Basis.Identity;

        if (bombSpark != null && IsInstanceValid(bombSpark) && kind == KindBomb && !exploded)
        {
            bombSpark.Scale = Vector3.One * (0.85f + 0.35f * Mathf.Sin((float)visualTime * 28f) + 0.18f * Mathf.Cos((float)visualTime * 47f));
            bombSpark.RotateY(dt * 10f);
        }

        float pulse = PulseHz[Charge] > 0f ? 1f + 0.08f * Mathf.Sin((float)visualTime * PulseHz[Charge] * Mathf.Tau) : 1f;
        halo.Scale = Vector3.One * HaloScale[Charge] * pulse;
        if (Charge >= 2)
        {
            halo2.Scale = Vector3.One * (1.0f + 0.1f * Mathf.Sin((float)visualTime * 2.5f * Mathf.Tau + 1f));
            orbit.Rotation = new Vector3(Mathf.Pi / 2 + 0.5f * Mathf.Sin((float)visualTime), (float)visualTime * 3f, 0);   // anneau qui tourne : lisible de loin
        }
        UpdateAlertAndRing();
        UpdateFlightLook(dt);
        float sOut = 1f + 0.14f * flightLit;   // liseré de 1,8 cm au repos, ~4 cm en vol, calé sur la déformation
        outline.Basis = new Basis(visualPivot.Basis.Column0 * sOut, visualPivot.Basis.Column1 * sOut, visualPivot.Basis.Column2 * sOut);

        var p = ShownPosition;
        shadow.GlobalTransform = new Transform3D(Basis.Identity, new Vector3(p.X, 0.025f, p.Z));
        float h = Mathf.Clamp(1f - p.Y / 4.5f, 0.18f, 1f);
        shadow.Scale = new Vector3(0.7f + 0.55f * h, 1f, 0.7f + 0.55f * h);
        if (shadow.MaterialOverride is StandardMaterial3D sm) sm.AlbedoColor = new Color(0.04f, 0.06f, 0.12f, 0.48f * h);

        UpdateTrail(p);
        SpinDecor(dt);
    }

    /// <summary>Roulis visuel en vol : la couture tourne autour de l'axe perpendiculaire à la trajectoire (la physique, elle, amortit la rotation).</summary>
    void SpinDecor(float dt)
    {
        if (!modeled || IsHeld) return;
        var v = LinearVelocity;
        float speed = v.Length();
        if (speed < 1f) return;
        var axis = v.Cross(Vector3.Up);
        if (axis.LengthSquared() < 1e-4f) axis = Vector3.Right;
        var localAxis = GlobalTransform.Basis.Orthonormalized().Inverse() * axis.Normalized();
        float rate = Mathf.Min(speed / 0.15f, 40f) * 0.6f * dt;
        var rot = new Basis(localAxis.Normalized(), -rate);
        foreach (var d in decor) if (d != null && d.Visible) d.Basis = (rot * d.Basis).Orthonormalized();
    }

    /// <summary>
    /// Balle lancée (en vol, avec un lanceur) : le contour sombre devient un liseré épais et lumineux à la couleur de l'équipe,
    /// doublé d'un halo additif, pour lire d'un coup d'œil qui a tiré. Le noyau jaune reste l'identité de la balle.
    /// S'allume vite au lâcher, s'éteint en douceur quand la balle ralentit, retombe ou est rattrapée.
    /// </summary>
    void UpdateFlightLook(float dt)
    {
        bool flying = !IsHeld && OwnerTeam >= 0 && kind != KindExploded && LinearVelocity.Length() > 3f;
        float target = flying ? 1f : 0f;
        flightLit = Mathf.MoveToward(flightLit, target, dt * (flying ? 12f : 4f));
        var team = Palette.Team(OwnerTeam);
        outlineMaterial.AlbedoColor = Palette.Panel.Lerp(team, flightLit);
        outlineMaterial.Emission = team;
        outlineMaterial.EmissionEnergyMultiplier = 1.2f * flightLit;   // assez pour briller, pas au point de blanchir la couleur d'équipe
        flightHalo.Visible = flightLit > 0.01f;
        if (flightHalo.Visible) flightMaterial.AlbedoColor = new Color(team, 0.4f * flightLit);
    }

    /// <summary>Marque d'alerte sur la balle (menace imminente pour le joueur local): éclat pulsant à 2,5 Hz, dans la couleur de l'équipe lanceuse.</summary>
    public void SetAlert(bool on, Color color)
    {
        alert = on;
        alertColor = color;
        if (on && alertMarker == null)
        {
            alertMarker = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 16, Rings = 8 },
                MaterialOverride = Materials.Additive(color), TopLevel = false,
            };
            AddChild(alertMarker);
        }
        if (alertMarker != null) alertMarker.Visible = on;
    }

    void UpdateAlertAndRing()
    {
        if (alert && alertMarker != null)
        {
            float s = 1.2f + 0.5f * Mathf.Abs(Mathf.Sin((float)visualTime * 2.5f * Mathf.Pi));
            alertMarker.Scale = Vector3.One * s;
            var c = alertColor; c.A = 0.45f;
            ((StandardMaterial3D)alertMarker.MaterialOverride!).AlbedoColor = c;
        }
        // Bombe lancée : anneau de sa zone d'effet au sol (rayon BombRadius), pour voir qui sera pris dans le souffle.
        bool ring = kind == KindBomb && !IsHeld && OwnerTeam >= 0 && !exploded;
        if (ring && bombRing == null)
        {
            var m = Materials.Additive(new Color(BombColor, 0.55f));
            bombRing = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = BombRadius - 0.06f, OuterRadius = BombRadius, Rings = 48, RingSegments = 4 }, MaterialOverride = m, TopLevel = true, Scale = new Vector3(1, 0.05f, 1) };
            AddChild(bombRing);
        }
        if (bombRing != null)
        {
            bombRing.Visible = ring;
            var p = GlobalPosition;
            bombRing.GlobalTransform = new Transform3D(Basis.Identity.Scaled(new Vector3(1, 0.05f, 1)), new Vector3(p.X, 0.05f, p.Z));
        }
    }

    /// <summary>Parade de la paume : une balle de palier 0 est déviée et devient neutre (les chargées ne se parent pas).</summary>
    public bool Deflect(Vector3 palmNormal)
    {
        if (Charge > 0 || IsHeld || exploded || IsPass) return false;
        LinearVelocity = LinearVelocity.Bounce(palmNormal.Normalized()) * 0.6f;
        Spent();
        return true;
    }

    /// <summary>Traînée en ruban continu : points datés (toutes les 15 ms, sur 0,18 s), largeur 12 à 25 cm selon la vitesse,
    /// opaque près de la balle, effilée et transparente en queue. Aucune sous le seuil de blessure.</summary>
    void UpdateTrail(Vector3 p)
    {
        float speed = LinearVelocity.Length();
        bool fast = !IsHeld && speed >= TrailMinSpeed;
        if (IsHeld) trailPoints.Clear();
        else if (fast && (trailPoints.Count == 0 || visualTime - trailPoints[^1].Time >= TrailStep)) trailPoints.Add((p, visualTime));
        // Les points vieillissent seuls : la queue se résorbe en 0,18 s quand la balle ralentit, sans coupure nette.
        while (trailPoints.Count > 0 && visualTime - trailPoints[0].Time > TrailSeconds) trailPoints.RemoveAt(0);
        bool hadTrail = trailMesh.GetSurfaceCount() > 0;
        if (!hadTrail && trailPoints.Count == 0) return;
        trailMesh.ClearSurfaces();
        var cam = GetViewport().GetCamera3D();
        if (trailPoints.Count == 0 || cam == null) return;
        // La tête du ruban suit la balle à chaque image (pas de saut entre deux échantillons).
        var pts = new List<(Vector3 Pos, double Time)>(trailPoints);
        if (pts[^1].Pos.DistanceSquaredTo(p) > 1e-6f) pts.Add((p, visualTime));
        if (pts.Count < 2) return;
        float width = Mathf.Lerp(TrailWidthMin, TrailWidthMax, Mathf.Clamp((speed - TrailMinSpeed) / (TrailWideSpeed - TrailMinSpeed), 0f, 1f));
        var color = OwnerTeam < 0 && KindColor() is Color kc ? kc : Palette.Team(OwnerTeam);   // balles spéciales : leur couleur
        trailMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < pts.Count; i++)
        {
            // t = fraîcheur du point : 1 à la balle, 0 en bout de queue (au temps, pas à l'indice).
            float t = Mathf.Clamp(1f - (float)((visualTime - pts[i].Time) / TrailSeconds), 0f, 1f);
            var a = pts[i].Pos;
            var next = pts[Mathf.Min(i + 1, pts.Count - 1)].Pos;
            var prev = pts[Mathf.Max(i - 1, 0)].Pos;
            var dir = (next - prev).Normalized();
            // Près de la caméra le ruban s'efface : sinon il barre l'écran quand une balle passe à côté de la tête.
            float nearCam = Mathf.Clamp((cam.GlobalPosition.DistanceTo(a) - 0.8f) / 1.5f, 0f, 1f);
            float taper = Mathf.Sqrt(t);   // s'effile vers la queue, reste large près de la balle
            var side = dir.Cross((cam.GlobalPosition - a).Normalized()).Normalized() * 0.5f * width * taper * nearCam;
            var vc = new Color(color, 0.75f * t * t * nearCam);
            trailMesh.SurfaceSetColor(vc); trailMesh.SurfaceAddVertex(a + side);
            trailMesh.SurfaceSetColor(vc); trailMesh.SurfaceAddVertex(a - side);
        }
    }

    /// <summary>Hôte : durée (s) de trajectoire gardée pour juger une prise déclarée par un client (sa latence + l'interpolation).</summary>
    public const double PathSeconds = 0.4;
    readonly List<Vector3> pathPoints = new();
    readonly List<ulong> pathFrames = new();

    /// <summary>
    /// Hôte : distance minimale entre <paramref name="point"/> et la trajectoire réelle des <see cref="PathSeconds"/> dernières
    /// secondes, rebonds compris, jusqu'à la position actuelle (le dernier pas de physique n'est pas encore enregistré).
    /// </summary>
    public float PathDistanceTo(Vector3 point)
    {
        float toNow = pathPoints.Count == 0 ? GlobalPosition.DistanceTo(point) : Assist.SweepDistance(pathPoints[^1], GlobalPosition, point);
        return pathPoints.Count == 0 ? toNow : Mathf.Min(toNow, Assist.PathDistance(pathPoints, point));
    }

    /// <summary>Enregistre la position à chaque pas de physique, datée en pas (indépendant de --fixed-fps et de l'horloge murale).</summary>
    void RecordPath()
    {
        if (IsHeld) { pathPoints.Clear(); pathFrames.Clear(); return; }
        ulong frame = Engine.GetPhysicsFrames();
        ulong keep = (ulong)Mathf.CeilToInt((float)PathSeconds * Engine.PhysicsTicksPerSecond);
        pathPoints.Add(GlobalPosition);
        pathFrames.Add(frame);
        while (pathFrames.Count > 2 && frame - pathFrames[0] > keep) { pathPoints.RemoveAt(0); pathFrames.RemoveAt(0); }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsPuppet) return;
        if (exploded) { if ((explodedFor += delta) > 0.15) QueueFree(); return; }
        RecordPath();
        sinceRelease += delta;
        if (kind == KindBomb && !IsHeld && OwnerTeam >= 0 && !IsPass && sinceRelease > 0.12)
            foreach (var b in GetCollidingBodies()) if (b is not Ball) { Explode(-1, OwnerTeam, OwnerPlayerId); return; }   // déjà au contact au lâcher
        // Vol plafonné : au-delà de MaxFlightSeconds la balle devient neutre et retombe.
        if (ThrowMode != 0 && !IsHeld && ((arcTime += delta) > ArcMaxSeconds || (arcTime > 0.3 && GlobalPosition.Y < 0.25f))) Spent();   // fin de l'arc : au sol la balle redevient une balle neutre ramassable par tous   // une cloche qui n'a touché personne devient neutre
        if (!IsHeld && ThrowMode == 0 && OwnerTeam >= 0 && MaxFlightSeconds > 0f && (flightTime += delta) > MaxFlightSeconds * (kind == KindBounce ? 2.5f : 1f)) Spent();
        RestTime = !IsHeld && LinearVelocity.Length() < 0.4f ? RestTime + delta : 0;
        if (IsHeld || curveSpin == 0f || ThrowMode != 0) return;
        // Force latérale (Magnus façon Knockout City) : courbe franche pour contourner un pilier et revenir sur la cible.
        var v = LinearVelocity;
        if (v.LengthSquared() < 1f) return;
        var side = v.Cross(Vector3.Up).Normalized();
        ApplyCentralForce(side * curveSpin * v.Length() * 0.13f);
        curveSpin = Mathf.MoveToward(curveSpin, 0f, (float)delta * 1.8f);
    }
}
