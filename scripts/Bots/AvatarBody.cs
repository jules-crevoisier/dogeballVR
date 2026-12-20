using Godot;

namespace EvaArene;

/// <summary>
/// Corps visible d'un joueur (mannequin Quaternius, glb dans assets/models/avatars) : suit la tête (position + lacet),
/// bras en IK deux os vers les mains, jambes en IK deux os qui marchent selon la vitesse de la tête (balancement procédural,
/// pieds au sol virtuel), accroupi par flexion des genoux et buste penché. Aucune animation du glb n'est jouée : tout est posé
/// par code à chaque pas de physique (déterministe, testable sans rendu).
///
/// COUCHES DE RENDU (à connaître du lot VR) :
///  - les corps des autres joueurs sont sur la couche de rendu 1 (visibles de toutes les caméras) ;
///  - le corps du joueur HUMAIN est sur <see cref="HumanOwnLayer"/> (couche de rendu 20, bit 19) : visible des caméras TV / miroir
///    (masque par défaut 0xFFFFF) mais PAS de sa propre caméra : le lot VR (ou <see cref="HideOwnBodyFrom"/>) retire ce bit du
///    CullMask de la caméra du casque ;
///  - proche du casque (&lt; Remap.AvatarFadeDistance, 0,6 m) les corps passent en dithering (fondu par distance caméra) ;
///  - fantôme : matériau translucide.
/// </summary>
public partial class AvatarBody : Node3D
{
    /// <summary>Couche de rendu 20 : le corps du joueur humain n'est pas dessiné par sa propre caméra.</summary>
    public const uint HumanOwnLayer = 1u << 19;

    /// <summary>Retire le corps du joueur de ce que dessine cette caméra (caméra du casque, caméra PC du joueur).</summary>
    public static void HideOwnBodyFrom(Camera3D cam) => cam.CullMask &= ~HumanOwnLayer;

    // Constantes de géométrie du mannequin (visuel, pas de règle de jeu).
    const float EyeUp = 0.10f, EyeForward = 0.06f, PalmOffset = 0.07f;
    const float GhostAlpha = 0.32f;

    public Player? Subject { get; private set; }
    public Skeleton3D? Skel { get; private set; }
    public bool Ghosted { get; private set; }

    Node3D? model;
    bool athlete;
    ShaderMaterial? raceSuit;
    MeshInstance3D? shadow;
    Node3D? gear;
    MeshInstance3D? mesh;
    StandardMaterial3D[] solidMats = new StandardMaterial3D[0];
    StandardMaterial3D[] ghostMats = new StandardMaterial3D[0];

    int bPelvis, bNeck, bHead, bChest;
    Transform3D restChest;
    float wind, twist, recoil, brace;
    Vector3 lastRoot;
    bool placed;
    readonly Vector3[] plants = new Vector3[2], fromFoot = new Vector3[2], swingTo = new Vector3[2];
    int stepping = -1;
    float stepProgress;
    double thrownAt = -10;
    float thrownSide;

    void Thrown(Ball b, Player by, Player? target, int level, bool pass, bool counter)
    {
        if (by != Subject) return;
        thrownAt = GameClock.Now;
        thrownSide = by.HeldHand == HandSide.Right ? 1f : -1f;
        if (pass) thrownSide *= .55f;
    }
    void Hit(Player victim, Player? by, Ball ball, Vector3 at) { if (victim == Subject) recoil = 1; }
    void Caught(Player p, Player? by, Ball b, bool perfect, bool pass) { if (p == Subject) brace = 1; }
    public override void _ExitTree()
    {
        GameEvents.BallThrown -= Thrown;
        GameEvents.Hit -= Hit;
        GameEvents.Caught -= Caught;
    }
    readonly int[] bUpper = new int[2], bLower = new int[2], bHand = new int[2], bThigh = new int[2], bCalf = new int[2], bFoot = new int[2];
    Transform3D restPelvis, restNeck, restHead;
    readonly Transform3D[] restUpper = new Transform3D[2], restLower = new Transform3D[2], restHand = new Transform3D[2];
    readonly Transform3D[] restThigh = new Transform3D[2], restCalf = new Transform3D[2], restFoot = new Transform3D[2];
    float restArmA, restArmB, restLegA, restLegB, baseScale = 0.95f, headRestY;

    float bodyYaw, gaitPhase, speedSmooth;
    Vector3 velSmooth;
    float appliedScale = -1f;

    /// <summary>Crée le corps de <paramref name="p"/> (orange/bleu, variante « 2 » pour le 2e joueur de l'équipe) et l'attache au joueur. Null si le glb manque.</summary>
    public static AvatarBody? Create(Player p)
    {
        string team = p.Team == Team.Orange ? "orange" : "bleu";
        string suffix = p.Slot == 1 ? "2" : "";
        bool useAthlete = Arena.Current?.Station == true;
        var scene = GD.Load<PackedScene>(useAthlete ? Halle.Athlete(p.Slot) : $"res://assets/models/avatars/avatar_{team}{suffix}_rig_quest.glb");
        if (scene == null) { GD.PushWarning($"[Avatar] glb introuvable pour {p.DisplayName}"); return null; }
        var a = new AvatarBody { Name = "Avatar" };
        a.athlete=useAthlete;
        a.Subject = p;
        p.AddChild(a);
        a.model = scene.Instantiate<Node3D>();
        a.AddChild(a.model);
        a.Setup();
        return a;
    }

    void Setup()
    {
        var found = model!.FindChildren("*", "Skeleton3D", true, false);
        Skel = found.Count > 0 ? (Skeleton3D)found[0] : null;
        if (Skel == null) return;
        // Pas d'animation jouée : on pose les os à la main (l'AnimationPlayer du glb reste inerte).
        foreach (var n in model.FindChildren("*", "AnimationPlayer", true, false)) ((AnimationPlayer)n).Stop();
        var meshes = model.FindChildren("*", "MeshInstance3D", true, false);
        if (meshes.Count > 0) mesh = (MeshInstance3D)meshes[0];

        bChest = Skel.FindBone("chest");
        if (bChest >= 0) restChest = Skel.GetBoneGlobalRest(bChest);
        GameEvents.BallThrown += Thrown;
        GameEvents.Hit += Hit;
        GameEvents.Caught += Caught;
        bPelvis = Skel.FindBone("pelvis"); bNeck = Skel.FindBone("neck_01"); bHead = Skel.FindBone("Head");
        string[] sides = { "l", "r" };
        for (int i = 0; i < 2; i++)
        {
            string s = sides[i];
            bUpper[i] = Skel.FindBone("upperarm_" + s); bLower[i] = Skel.FindBone("lowerarm_" + s); bHand[i] = Skel.FindBone("hand_" + s);
            bThigh[i] = Skel.FindBone("thigh_" + s); bCalf[i] = Skel.FindBone("calf_" + s); bFoot[i] = Skel.FindBone("foot_" + s);
            restUpper[i] = Skel.GetBoneGlobalRest(bUpper[i]); restLower[i] = Skel.GetBoneGlobalRest(bLower[i]); restHand[i] = Skel.GetBoneGlobalRest(bHand[i]);
            restThigh[i] = Skel.GetBoneGlobalRest(bThigh[i]); restCalf[i] = Skel.GetBoneGlobalRest(bCalf[i]); restFoot[i] = Skel.GetBoneGlobalRest(bFoot[i]);
        }
        restPelvis = Skel.GetBoneGlobalRest(bPelvis); restNeck = Skel.GetBoneGlobalRest(bNeck); restHead = Skel.GetBoneGlobalRest(bHead);
        restArmA = (restLower[0].Origin - restUpper[0].Origin).Length(); restArmB = (restHand[0].Origin - restLower[0].Origin).Length();
        restLegA = (restCalf[0].Origin - restThigh[0].Origin).Length(); restLegB = (restFoot[0].Origin - restCalf[0].Origin).Length();
        baseScale = Skel.GlobalTransform.Basis.Scale.X / Mathf.Max(Scale.X, 1e-3f);
        headRestY = restHead.Origin.Y;

        BuildMaterials();
        ApplyLayers();
        if (athlete && mesh != null && Subject != null)
        {
            raceSuit=Halle.Finish(false,Subject.Team);
            mesh.MaterialOverride=raceSuit;
            shadow=Halle.Shadow(this,appliedLayer);
        }
        else if (Subject != null)
        {
            float unit = 1f / Mathf.Max(Skel.GlobalTransform.Basis.Scale.X, 1e-3f);
            gear = AvatarGear.Build(Skel, Subject.Team, Subject.Slot, mesh?.Layers ?? 1u, unit);
        }
        if (Subject != null) bodyYaw = YawOf(Subject.Head.Basis);
    }

    /// <summary>Couleur franche du corps (sRGB, comme la DA : orange #FF6A1A / bleu #2E9BFF).</summary>
    public static Color TeamColor(Team t) => t == Team.Orange ? new Color(1.0f, 0.4157f, 0.1020f) : new Color(0.1804f, 0.6078f, 1.0f);

    void BuildMaterials()
    {
        if (mesh?.Mesh == null || Subject == null) return;
        int n = mesh.Mesh.GetSurfaceCount();
        solidMats = new StandardMaterial3D[n]; ghostMats = new StandardMaterial3D[n];
        var team = TeamColor(Subject.Team);
        var neon = team.Lerp(Colors.White, 0.5f);
        for (int i = 0; i < n; i++)
        {
            var src = mesh.Mesh.SurfaceGetMaterial(i) as StandardMaterial3D;
            bool isNeon = src != null && (src.ResourceName.Contains("neon") || src.EmissionEnabled);
            // Corps : opaque, couleur d'équipe franche, léger auto-éclairage pour rester lisible de loin sous toutes les lumières.
            var solid = new StandardMaterial3D
            {
                AlbedoColor = isNeon ? neon : team,
                Roughness = isNeon ? 0.35f : 0.55f, Metallic = 0f,
                EmissionEnabled = true, Emission = isNeon ? neon : team,
                EmissionEnergyMultiplier = isNeon ? 1.3f : 0.15f,
                RimEnabled = true, Rim = 0.35f, RimTint = 0.6f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                // Fondu par distance caméra (dithering) : invisible sous 0,25 m, opaque dès Remap.AvatarFadeDistance (0,6 m).
                DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither,
                DistanceFadeMinDistance = 0.25f,
                DistanceFadeMaxDistance = Tuning.C.Remap.AvatarFadeDistance,
            };
            solid.NextPass = AvatarGear.SilhouetteMaterial(team);   // silhouette d'équipe vue à travers les décors
            var ghost = (StandardMaterial3D)solid.Duplicate();
            ghost.NextPass = null;
            ghost.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.Disabled;
            ghost.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            ghost.AlbedoColor = new Color(solid.AlbedoColor, GhostAlpha);
            ghost.EmissionEnergyMultiplier *= 0.5f;
            ghost.CullMode = BaseMaterial3D.CullModeEnum.Back;
            solidMats[i] = solid; ghostMats[i] = ghost;
            mesh.SetSurfaceOverrideMaterial(i, solid);
        }
    }

    uint appliedLayer;

    void ApplyLayers()
    {
        if (mesh == null || Subject == null) return;
        // Joueur casque, ou joueur filmé par la vue casque simulée (qui change après un KO) : corps ET tenue sur la couche que sa caméra ne voit pas.
        uint want = Subject.IsHuman || Subject == HeadsetCam.Viewer ? HumanOwnLayer : 1u;
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        if (want == appliedLayer) return;
        appliedLayer = want;
        mesh.Layers = want;
        if (shadow!=null) shadow.Layers=want;
        if (gear != null) foreach (var a in GearNodes()) SetLayers(a, want);
    }

    /// <summary>Nœuds de la tenue : AvatarGear accroche casque et maillot en BoneAttachment3D, frères du nœud « Tenue » sous le squelette.</summary>
    System.Collections.Generic.IEnumerable<Node3D> GearNodes()
    {
        if (gear != null) yield return gear;
        if (Skel == null) yield break;
        foreach (var c in Skel.GetChildren()) if (c is BoneAttachment3D ba) yield return ba;
    }

    static void SetLayers(Node n, uint layers)
    {
        if (n is VisualInstance3D vi) vi.Layers = layers;
        foreach (var c in n.GetChildren()) SetLayers(c, layers);
    }

    void SetGhost(bool ghost)
    {
        if (ghost == Ghosted || mesh == null) return;
        Ghosted = ghost;
        if (shadow!=null) shadow.Visible=!ghost;
        if (athlete) mesh.MaterialOverride=ghost ? null : raceSuit;
        if (gear != null) foreach (var a in GearNodes()) a.Visible = !ghost;
        for (int i = 0; i < solidMats.Length; i++)
            if (solidMats[i] != null) mesh.SetSurfaceOverrideMaterial(i, ghost ? ghostMats[i] : solidMats[i]);
    }

    /// <summary>Matériau d'une surface (tests : fondu de proximité, translucidité du fantôme).</summary>
    public StandardMaterial3D? SurfaceMaterial(int i) => mesh != null && i < solidMats.Length ? (Ghosted ? ghostMats[i] : solidMats[i]) : null;

    static float YawOf(Basis b)
    {
        var f = -b.Z; f.Y = 0;
        return f.LengthSquared() < 1e-6f ? 0f : Mathf.Atan2(-f.X, -f.Z);
    }

    static Basis Rot(Vector3 axis, float angle) => axis.LengthSquared() < 1e-10f ? Basis.Identity : new Basis(axis.Normalized(), angle);

    public override void _PhysicsProcess(double delta) => Refresh((float)delta);

    /// <summary>Recale le corps sur la pose du joueur (appelé à chaque pas de physique, public pour les tests).</summary>
    public void Refresh(float dt)
    {
        if (Subject == null || Skel == null) return;
        var p = Subject;
        ApplyLayers();
        SetGhost(p.IsGhost);

        // Échelle : la tête (os) à hauteur des yeux moins l'écart yeux-os, pour la taille debout mesurée.
        float s = p.StandingHeight / (headRestY * baseScale + EyeUp);
        if (Mathf.Abs(s - appliedScale) > 1e-3f) { appliedScale = s; Scale = Vector3.One * s; }
        GlobalPosition = new Vector3(p.Head.Origin.X, p.FloorY, p.Head.Origin.Z);
        var skT = Skel.GlobalTransform;
        float S = skT.Basis.Scale.X;
        Vector3 ToSk(Vector3 w) => (w - skT.Origin) / S;

        // --- Cap du corps : suit le lacet de la tête avec un écart de 40° au plus, et se recale doucement en marchant ---
        float headYaw = YawOf(p.Head.Basis);
        float diff = Mathf.AngleDifference(bodyYaw, headYaw);
        const float maxTwist = 0.7f;
        if (Mathf.Abs(diff) > maxTwist) bodyYaw += diff - Mathf.Sign(diff) * maxTwist;
        var hv = new Vector3(p.HeadVelocity.X, 0, p.HeadVelocity.Z);
        bool warped = !placed || lastRoot.DistanceSquaredTo(GlobalPosition) > .36f;
        lastRoot = GlobalPosition;
        if (warped) { placed = false; bodyYaw = headYaw; velSmooth = Vector3.Zero; }
        else velSmooth = velSmooth.Lerp(hv.LimitLength(4f), 1f-Mathf.Exp(-dt*12f));
        speedSmooth = velSmooth.Length();
        if (speedSmooth > 0.2f) bodyYaw += Mathf.AngleDifference(bodyYaw, headYaw) * Mathf.Min(1f, dt * 3f);
        var yawB = new Basis(Vector3.Up, bodyYaw);

        // --- Accroupi : buste penché, genoux fléchis (les pieds restent au sol) ---
        float h = p.Head.Origin.Y - p.FloorY;
        float crouch = Mathf.Clamp((p.StandingHeight - h) / (p.StandingHeight * 0.4f), 0f, 1f);
        // Les appuis et les épaules tournent séparément. La tête reste contrainte au casque.
        float run = Mathf.Clamp(speedSmooth / 2f, 0, 1);
        gaitPhase += dt * (1.3f + run * 7f);
        float side = p.HeldHand == HandSide.Right ? 1 : -1;
        float back = p.HeldBall == null ? 0 : (p.HeadPos - p.HandPos(p.HeldHand)).Dot(-yawB.Z);
        float windGoal = p.HeldBall == null ? 0 : side * Mathf.Clamp((back+.09f)*2.8f,0,1);
        wind = Mathf.Lerp(wind, windGoal, 1f-Mathf.Exp(-dt*17));
        float after = Mathf.Clamp((float)(GameClock.Now-thrownAt)/.39f,0,1);
        float follow = Mathf.Sin(Mathf.Pow(after,.65f)*Mathf.Pi);
        recoil = Mathf.MoveToward(recoil,0,dt*3.2f);
        brace = Mathf.MoveToward(brace,0,dt*4.5f);
        float rotation = -.48f*wind + .49f*thrownSide*follow + run*.09f*Mathf.Sin(gaitPhase);
        twist = Mathf.Lerp(twist,rotation,1f-Mathf.Exp(-dt*22));
        float bend = -.36f*crouch - .11f*run + .14f*recoil + .075f*brace - .135f*follow;
        bend += .012f*Mathf.Sin(gaitPhase + p.Id*1.7f);
        var hips = yawB * Rot(Vector3.Up,twist*.19f) * Rot(Vector3.Right,bend*.46f);
        var rb = yawB * Rot(Vector3.Up,twist) * Rot(Vector3.Right,bend) *
            Rot(Vector3.Back, .052f*velSmooth.Dot(yawB.X) + .075f*wind);
        if (bChest < 0) hips = rb;

        // --- Bassin : placé pour que l'os de la tête tombe sur la tête du casque ---
        var headB = p.Head.Basis;
        var headBone = p.Head.Origin - headB * new Vector3(0, EyeUp, -EyeForward);
        var v = restHead.Origin - restPelvis.Origin;
        Vector3 waist = bChest < 0 ? Vector3.Zero : restChest.Origin - restPelvis.Origin;
        var pelvisSk = ToSk(headBone) - hips * waist - rb * (v-waist);
        var rootGlobal = Skel.GetBoneGlobalPose(Skel.GetBoneParent(bPelvis));
        Skel.SetBonePosePosition(bPelvis, rootGlobal.AffineInverse() * pelvisSk);
        SetRot(bPelvis, hips * restPelvis.Basis);
        if (bChest >= 0) SetRot(bChest, rb * restChest.Basis);

        // --- Cou et tête : la tête suit le casque, le cou répartit la moitié ---
        var headWant = headB * restHead.Basis;
        SetRot(bNeck, (rb * restNeck.Basis).Slerp(headWant, 0.5f));
        SetRot(bHead, headWant);

        // --- Bras ---
        for (int i = 0; i < 2; i++) ArmIk(i, rb);

        // --- Jambes ---
        LegsIk(dt, yawB);
        Skel.ForceUpdateAllBoneTransforms();
    }

    /// <summary>Pose la rotation GLOBALE (repère squelette) d'un os en conservant son décalage de repos par rapport au parent.</summary>
    void SetRot(int bone, Basis globalWanted)
    {
        var parentB = Skel!.GetBoneGlobalPose(Skel.GetBoneParent(bone)).Basis.Orthonormalized();
        Skel.SetBonePoseRotation(bone, (parentB.Inverse() * globalWanted.Orthonormalized()).GetRotationQuaternion());
    }

    /// <summary>Position du poignet / de la paume désirée pour une main du joueur (repère carte).</summary>
    static Basis HandBasis(int side, Transform3D hand)
    {
        var f = -hand.Basis.Z.Normalized();
        var t = hand.Basis.Y;
        t = (t - f * t.Dot(f));
        if (t.LengthSquared() < 1e-6f) t = Vector3.Up;
        t = t.Normalized();
        var palm = f.Cross(t);
        if (side == 1) palm = -palm;       // main droite : la paume est sur −X de l'os
        // Colonnes de l'os : X = paume (gauche) / −paume (droite), Y = doigts, Z = pouce.
        var x = side == 0 ? palm : -palm;
        return new Basis(x, f, t);
    }

    void ArmIk(int i, Basis rb)
    {
        var p = Subject!;
        var skT = Skel!.GlobalTransform;
        float S = skT.Basis.Scale.X;
        var hand = p.Hands[i];
        var fingers = -hand.Basis.Z.Normalized();
        var wristTarget = (hand.Origin - fingers * PalmOffset - skT.Origin) / S;
        var shoulder = Skel.GetBoneGlobalPose(bUpper[i]).Origin;

        float a = restArmA, b = restArmB;
        var toT = wristTarget - shoulder;
        float d = toT.Length();
        var u = d < 1e-5f ? Vector3.Down : toT / d;
        float dd = Mathf.Clamp(d, 0.05f, a + b - 0.002f);
        float cosA = Mathf.Clamp((a * a + dd * dd - b * b) / (2f * a * dd), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);
        float side = i == 0 ? -1f : 1f;
        var pole = rb * new Vector3(side * 0.5f, -1f, 0.7f);   // coude vers le bas, un peu en arrière et vers l'extérieur
        pole -= u * pole.Dot(u);
        if (pole.LengthSquared() < 1e-6f) pole = rb * Vector3.Back;
        pole = pole.Normalized();
        var elbow = shoulder + u * (a * cosA) + pole * (a * sinA);
        var upperDir = (elbow - shoulder).Normalized();
        var wrist = shoulder + u * dd;   // si hors de portée, le poignet reste sur l'axe, à portée max
        if (d > a + b) wrist = shoulder + u * (a + b);
        var lowerDir = (wristTarget - elbow);
        lowerDir = (d > a + b ? (shoulder + u * (a + b) - elbow) : lowerDir).Normalized();

        var upperNew = new Basis(new Quaternion(rb * restUpper[i].Basis.Y, upperDir)) * rb * restUpper[i].Basis;
        SetRot(bUpper[i], upperNew);
        var relRest = restUpper[i].Basis.Inverse() * restLower[i].Basis;
        var straight = upperNew * relRest;
        float cosT = Mathf.Clamp(upperDir.Dot(lowerDir), -1f, 1f);
        var lowerNew = Rot(upperDir.Cross(lowerDir), Mathf.Acos(cosT)) * straight;
        SetRot(bLower[i], lowerNew);
        SetRot(bHand[i], HandBasis(i, hand) * Basis.Identity);
    }

    void LegsIk(float dt, Basis yawB)
    {
        var skT = Skel!.GlobalTransform;
        float S = skT.Basis.Scale.X;
        Vector3 ankleBase = skT.Origin + Vector3.Up*restFoot[0].Origin.Y*S;
        Vector3 Stance(int i)
        {
            float s = i == 0 ? -1 : 1;
            return ankleBase + yawB * new Vector3(s*(.139f+.034f*Mathf.Abs(wind)),0,s*(.042f+.078f*wind));
        }
        // Un pied reste au sol pendant que l'autre fait un pas. Recaler les deux sur un saut de poste.
        if (!placed)
        {
            for (int i=0;i<2;i++) plants[i] = Stance(i);
            placed = true; stepping = -1;
        }
        float duration = Mathf.Clamp(.295f-.062f*speedSmooth,.145f,.295f);
        if (stepping < 0)
        {
            float a = plants[0].DistanceTo(Stance(0)), b = plants[1].DistanceTo(Stance(1));
            if (Mathf.Max(a,b) > .095f)
            {
                stepping = a > b ? 0 : 1;
                fromFoot[stepping] = plants[stepping];
                swingTo[stepping] = Stance(stepping) + (velSmooth*duration*1.27f).LimitLength(.33f);
                Vector3 across = yawB.X * (stepping == 0 ? -1 : 1);
                float gap = (swingTo[stepping] - plants[1-stepping]).Dot(across);
                if (gap < .17f) swingTo[stepping] += across * (.17f-gap);
                stepProgress = 0;
            }
        }
        if (stepping >= 0)
        {
            int k = stepping;
            stepProgress = Mathf.Min(1f,stepProgress+dt/duration);
            float a = stepProgress;
            plants[k] = fromFoot[k].Lerp(swingTo[k], a*a*(3-2*a));
            plants[k].Y += Mathf.Sin(a*Mathf.Pi) * Mathf.Clamp(fromFoot[k].DistanceTo(swingTo[k])*.21f,.028f,.105f);
            if (a >= 1f) stepping = -1;
        }
        for (int i=0;i<2;i++)
        {
            float side = i == 0 ? -1 : 1;
            bool moving = stepping == i;
            if (!moving) plants[i].Y = ankleBase.Y;
            var target = (plants[i]-skT.Origin)/S;
            var hip = Skel.GetBoneGlobalPose(bThigh[i]).Origin;
            float a = restLegA, b = restLegB;
            var toT = target - hip;
            float d = toT.Length();
            var u = toT / Mathf.Max(d, 1e-5f);
            float dd = Mathf.Clamp(d, 0.05f, a + b - 0.002f);
            float cosA = Mathf.Clamp((a * a + dd * dd - b * b) / (2f * a * dd), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            var pole = yawB * new Vector3(side * 0.15f, 0f, -1f);       // genoux vers l'avant
            pole -= u * pole.Dot(u);
            pole = pole.LengthSquared() < 1e-6f ? Vector3.Forward : pole.Normalized();
            var knee = hip + u * (a * cosA) + pole * (a * sinA);
            var thighDir = (knee - hip).Normalized();
            var calfDir = (hip + u * dd - knee).Normalized();
            if (d > a + b) calfDir = (hip + u * (a + b) - knee).Normalized();

            var thighNew = new Basis(new Quaternion(yawB * restThigh[i].Basis.Y, thighDir)) * yawB * restThigh[i].Basis;
            SetRot(bThigh[i], thighNew);
            var straight = thighNew * (restThigh[i].Basis.Inverse() * restCalf[i].Basis);
            float cosT = Mathf.Clamp(thighDir.Dot(calfDir), -1f, 1f);
            var calfNew = Rot(thighDir.Cross(calfDir), Mathf.Acos(cosT)) * straight;
            SetRot(bCalf[i], calfNew);
            float roll = moving ? -.23f * Mathf.Sin(stepProgress*Mathf.Tau) : 0;
            SetRot(bFoot[i], yawB * Rot(Vector3.Up,-side*.1f) * Rot(Vector3.Right, roll) * restFoot[i].Basis);
        }
    }

    /// <summary>Position (repère carte) du poignet de l'avatar pour la main donnée, après Refresh.</summary>
    public Vector3 WristPosition(HandSide side)
    {
        if (Skel == null) return Vector3.Zero;
        return Skel.GlobalTransform * Skel.GetBoneGlobalPose(bHand[(int)side]).Origin;
    }

    /// <summary>Centre de la paume (poignet + 7 cm dans l'axe des doigts) : à comparer à la main du joueur.</summary>
    public Vector3 PalmPosition(HandSide side)
    {
        if (Skel == null) return Vector3.Zero;
        var g = Skel.GlobalTransform * Skel.GetBoneGlobalPose(bHand[(int)side]);
        return g.Origin + g.Basis.Y.Normalized() * PalmOffset;
    }

    /// <summary>Position (repère carte) de l'os de la tête.</summary>
    public Vector3 HeadBonePosition() => Skel == null ? Vector3.Zero : Skel.GlobalTransform * Skel.GetBoneGlobalPose(bHead).Origin;

    /// <summary>Position (repère carte) de la cheville gauche (0) ou droite (1).</summary>
    public Vector3 AnklePosition(int side) => Skel == null ? Vector3.Zero : Skel.GlobalTransform * Skel.GetBoneGlobalPose(bFoot[side]).Origin;
}
