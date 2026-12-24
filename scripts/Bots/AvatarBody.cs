using Godot;

namespace EvaArene;

/// <summary>
/// Le casque et les deux contrôleurs sont les seules mesures. Le squelette
/// est reconstruit autour de ces trois ancrages, sans mouvements déclenchés
/// par le lancer, les impacts, la réception ou le chronomètre. Un bot fournit
/// lui-même ses trois poses par son pilote.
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
    /// <summary>Échelle de l'os de la tête (1 = normale). Écrite par les gags (tête-baudruche au K.O.), jamais par les règles.</summary>
    public float HeadInflate { get; set; } = 1f;
    float headScaleApplied = 1f;
    /// <summary>Garde le corps opaque même si le joueur est déjà fantôme (gag du K.O. lisible), écrit par les gags.</summary>
    public bool HoldSolid { get; set; }

    Node3D? model;
    bool athlete, interceptor;
    InterceptorHands? mechanical;
    static readonly Basis StudioFront = new(Vector3.Up,Mathf.Pi);
    readonly GlovePose?[] gloves = new GlovePose?[2];
    readonly float[] holding = new float[2];
    ShaderMaterial? raceSuit;
    MeshInstance3D? shadow;
    readonly SoleContact?[] marks = new SoleContact?[2];
    Node3D? gear;
    MeshInstance3D? mesh;
    StandardMaterial3D[] solidMats = new StandardMaterial3D[0];
    StandardMaterial3D[] ghostMats = new StandardMaterial3D[0];

    int bPelvis, bNeck, bHead, bChest;
    Transform3D restChest;
    float twist, squat, stagger, reachTurn;
    readonly Vector3[] elbowPlane = new Vector3[2], shoulderRest = new Vector3[2];
    readonly float[] fist = new float[2], indexCurl = new float[2];
    readonly float[] armRoll = new float[2];
    readonly Vector3[] armSide = new Vector3[2];
    readonly bool[] measuredHand = new bool[2];
    readonly Transform3D[] lastContact = new Transform3D[2];
    internal Vector3 ElbowPosition(int i) => Skel == null ? Vector3.Zero :
        Skel.GlobalTransform * Skel.GetBoneGlobalPose(bLower[i]).Origin;
    internal Vector3 ShoulderPosition(int i) => Skel == null ? Vector3.Zero :
        Skel.GlobalTransform * Skel.GetBoneGlobalPose(bUpper[i]).Origin;
    Vector3 lastRoot;
    bool placed;
    readonly Vector3[] plants = new Vector3[2], fromFoot = new Vector3[2], swingTo = new Vector3[2];
    int stepping = -1;
    float stepProgress;

    readonly int[] bUpper = new int[2], bLower = new int[2], bHand = new int[2], bThigh = new int[2], bCalf = new int[2], bFoot = new int[2];
    Transform3D restPelvis, restNeck, restHead;
    readonly Transform3D[] restUpper = new Transform3D[2], restLower = new Transform3D[2], restHand = new Transform3D[2];
    readonly Transform3D[] restThigh = new Transform3D[2], restCalf = new Transform3D[2], restFoot = new Transform3D[2];
    float restArmA, restArmB, restLegA, restLegB, baseScale = 0.95f, headRestY;

    float bodyYaw, speedSmooth;
    Vector3 velSmooth;
    float appliedScale = -1f;

    /// <summary>Crée le corps de <paramref name="p"/> (orange/bleu, variante « 2 » pour le 2e joueur de l'équipe) et l'attache au joueur. Null si le glb manque.</summary>
    public static AvatarBody? Create(Player p)
    {
        const string asset = "res://assets/studio/Intercepteur.glb";
        var scene = GD.Load<PackedScene>(asset);
        if (scene == null) { GD.PushError($"[Intercepteur] modèle absent : {asset}"); return null; }
        // Le même squelette demeure en place quand un casque reprend le rôle
        // d'un bot ou qu'un joueur quitte la salle. Lecture réseau au rang 5.
        var a = new AvatarBody
        {
            Name = "Avatar", ProcessPhysicsPriority = 8, Subject = p,
            athlete = Arena.Current?.Station == true, interceptor = true
        };
        p.AddChild(a);
        a.model=scene.Instantiate<Node3D>();
        a.AddChild(a.model);
        a.Setup();
        GD.Print("[Intercepteur] suivi actif, joueur ",p.Id," / ",p.Team," / ",p.Slot);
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
        bPelvis = Skel.FindBone("pelvis"); bNeck = Skel.FindBone("neck_01"); bHead = Skel.FindBone("Head");
        string[] sides = { "l", "r" };
        for (int i = 0; i < 2; i++)
        {
            string s = sides[i];
            bUpper[i] = Skel.FindBone("upperarm_" + s); bLower[i] = Skel.FindBone("lowerarm_" + s); bHand[i] = Skel.FindBone("hand_" + s);
            bThigh[i] = Skel.FindBone("thigh_" + s); bCalf[i] = Skel.FindBone("calf_" + s); bFoot[i] = Skel.FindBone("foot_" + s);
            restUpper[i] = Skel.GetBoneGlobalRest(bUpper[i]); restLower[i] = Skel.GetBoneGlobalRest(bLower[i]); restHand[i] = Skel.GetBoneGlobalRest(bHand[i]);
            shoulderRest[i] = Skel.GetBoneRest(bUpper[i]).Origin;
            if (athlete && !interceptor) gloves[i] = new GlovePose(Skel, i == 0 ? -1 : 1);
            restThigh[i] = Skel.GetBoneGlobalRest(bThigh[i]); restCalf[i] = Skel.GetBoneGlobalRest(bCalf[i]); restFoot[i] = Skel.GetBoneGlobalRest(bFoot[i]);
        }
        restPelvis = Skel.GetBoneGlobalRest(bPelvis); restNeck = Skel.GetBoneGlobalRest(bNeck); restHead = Skel.GetBoneGlobalRest(bHead);
        if (interceptor)
        {
            // Le GLB de studio regarde +Z. Convertir ses repères de repos
            // une seule fois, sans retourner les deux paumes OpenXR.
            var front=new Transform3D(StudioFront,Vector3.Zero);
            restChest=front*restChest; restHead=front*restHead;
            restPelvis=front*restPelvis; restNeck=front*restNeck;
            for (int i=0;i<2;i++)
            {
                restUpper[i]=front*restUpper[i]; restLower[i]=front*restLower[i];
                restHand[i]=front*restHand[i]; restThigh[i]=front*restThigh[i];
                restCalf[i]=front*restCalf[i]; restFoot[i]=front*restFoot[i];
            }
            mechanical=new InterceptorHands(Skel);
        }
        restArmA = (restLower[0].Origin - restUpper[0].Origin).Length(); restArmB = (restHand[0].Origin - restLower[0].Origin).Length();
        restLegA = (restCalf[0].Origin - restThigh[0].Origin).Length(); restLegB = (restFoot[0].Origin - restCalf[0].Origin).Length();
        baseScale = Skel.GlobalTransform.Basis.Scale.X / Mathf.Max(Scale.X, 1e-3f);
        headRestY = restHead.Origin.Y;

        BuildMaterials();
        ApplyLayers();
        if (interceptor && mesh != null)
        {
            shadow=Halle.Shadow(this,appliedLayer);
            for (int i=0;i<2;i++) marks[i]=new SoleContact(this,Skel,bFoot[i],appliedLayer);
        }
        else if (athlete && mesh != null && Subject != null)
        {
            raceSuit=Halle.Finish(false,Subject.Team);
            mesh.MaterialOverride=raceSuit;
            shadow=Halle.Shadow(this,appliedLayer);
            for (int i=0;i<2;i++) marks[i]=new SoleContact(this,Skel,bFoot[i],appliedLayer);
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

    /// <summary>Peinture commune au corps, aux gants et aux modèles en vitrine.</summary>
    public static StandardMaterial3D RobotMaterial(StandardMaterial3D src, Team team, int slot = 0)
    {
        var mat=(StandardMaterial3D)src.Duplicate();
        var stripe=TeamColor(team);
        var baseColor=src.AlbedoColor;
        string name=src.ResourceName;
        bool second=slot==1;
        // La couleur d'origine identifie aussi les inserts sur les imports
        // Android qui raccourcissent le nom du matériau.
        if (name.Contains("Mandarine") || (baseColor.R>.90f && baseColor.G<.60f && baseColor.B<.30f))
        {
            mat.AlbedoColor=stripe;
            mat.EmissionEnabled=true;
            mat.Emission=stripe;
            mat.EmissionEnergyMultiplier=Tuning.C.Feel.TeamInsertGlow;
        }
        else if (name.Contains("Porcelaine") || (baseColor.R>.84f && baseColor.B>.78f))
        {
            // La coque porte la couleur d'équipe en grands aplats : on reconnaît le camp à 15 m.
            var feel=Tuning.C.Feel;
            // Le bleu d'équipe est clair : la coque prend un bleu plus profond et saturé, sinon le robot se perd au fond.
            bool bleu=team==Team.Bleu;
            var shell=bleu ? new Color(feel.BlueShellColor) : stripe;
            float tint=second ? feel.TeamShellTintSecond : feel.TeamShellTint;
            // Au casque, 25 % de blanc suffisaient à rendre le bleu lavande : la coque bleue reste presque pure.
            if (bleu) tint=Mathf.Max(tint,feel.BlueShellTint);
            mat.AlbedoColor=baseColor.Lerp(shell,tint);
            if (bleu && feel.BlueShellGlow>0f)
            {
                mat.EmissionEnabled=true;
                mat.Emission=shell;
                mat.EmissionEnergyMultiplier=feel.BlueShellGlow;
            }
            mat.Metallic=Mathf.Min(mat.Metallic,.1f);
            // Liseré de contre-jour teinté par la coque : le robot se détache du fond, même loin et pâle.
            mat.RimEnabled=true;
            mat.Rim=feel.TeamRim;
            mat.RimTint=1f;
            // Liseré émissif en deuxième passe (fresnel additif) : lisible sur un décor saturé, même dans l'ombre.
            if (feel.TeamFresnel>0f)
            {
                var lisere=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/lisere_equipe.gdshader") };
                lisere.SetShaderParameter("couleur",shell);
                lisere.SetShaderParameter("force",feel.TeamFresnel);
                lisere.SetShaderParameter("puissance",feel.TeamFresnelPower);
                mat.NextPass=lisere;
            }
        }
        else if (name.Contains("Aluminium") || (baseColor.R>.60f && baseColor.B>.68f))
        {
            // Le deuxième partenaire porte aussi les panneaux métalliques
            // teintés, repérables de dos et au niveau des avant-bras.
            mat.AlbedoColor=baseColor.Lerp(stripe,second ? .76f : .18f);
        }
        return mat;
    }

    void BuildMaterials()
    {
        if (mesh?.Mesh == null || Subject == null) return;
        int n = mesh.Mesh.GetSurfaceCount();
        solidMats = new StandardMaterial3D[n]; ghostMats = new StandardMaterial3D[n];
        for (int i = 0; i < n; i++)
        {
            var src = mesh.Mesh.SurfaceGetMaterial(i) as StandardMaterial3D;
            var solid=RobotMaterial(src ?? new StandardMaterial3D(),Subject.Team,Subject.Slot);
            solid.DistanceFadeMode=BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
            solid.DistanceFadeMinDistance=.25f;
            solid.DistanceFadeMaxDistance=Tuning.C.Remap.AvatarFadeDistance;
            var ghost = (StandardMaterial3D)solid.Duplicate();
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
        if (want == appliedLayer) return;
        mesh.CastShadow = (athlete || interceptor) && !Main.VrActive ? GeometryInstance3D.ShadowCastingSetting.On
            : GeometryInstance3D.ShadowCastingSetting.Off;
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
        if (athlete && !interceptor) mesh.MaterialOverride=ghost ? null : raceSuit;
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
        SetGhost(p.IsGhost && !HoldSolid);

        // Échelle : la tête (os) à hauteur des yeux moins l'écart yeux-os, pour la taille debout mesurée.
        // Réserve de flexion au genou, même debout. La position des yeux reste exacte.
        float s = (p.StandingHeight - EyeUp) / (headRestY * baseScale) * (athlete ? 1.029f : 1f);
        if (Mathf.Abs(s - appliedScale) > 1e-3f) { appliedScale = s; Scale = Vector3.One * s; }
        GlobalPosition = new Vector3(p.Head.Origin.X, p.FloorY, p.Head.Origin.Z);
        var skT = Skel.GlobalTransform;
        float S = skT.Basis.Scale.X;
        Vector3 ToSk(Vector3 w) => (w - skT.Origin) / S;

        var headYaw = YawOf(p.Head.Basis);
        var hv = new Vector3(p.HeadVelocity.X,0,p.HeadVelocity.Z);
        bool warped = !placed || lastRoot.DistanceSquaredTo(GlobalPosition) > .36f;
        lastRoot=GlobalPosition;
        if (warped)
        {
            placed=false;
            bodyYaw=headYaw;
            velSmooth=Vector3.Zero;
            elbowPlane[0]=elbowPlane[1]=armSide[0]=armSide[1]=Vector3.Zero;
            armRoll[0]=armRoll[1]=twist=reachTurn=0;
            measuredHand[0]=measuredHand[1]=false;
        }
        else velSmooth=velSmooth.Lerp(hv.LimitLength(4f),1f-Mathf.Exp(-dt*12f));
        speedSmooth=velSmooth.Length();

        // Les deux mains écartées donnent une estimation du cap des épaules.
        // On peut regarder de côté sans que les pieds pivotent avec le casque.
        var axis=p.Hands[1].Origin-p.Hands[0].Origin;
        var standing=new Basis(Vector3.Up,bodyYaw);
        float span=axis.Dot(standing.X);
        float trust=p.HandTracked[0] && p.HandTracked[1]
            ? Mathf.SmoothStep(.11f,.38f,span) : 0f;
        float heading=Mathf.Atan2(-axis.Z,axis.X);
        float facing=headYaw+Mathf.Clamp(Mathf.AngleDifference(headYaw,heading),-1f,1f)*.60f*trust;
        float lag=Mathf.AngleDifference(bodyYaw,facing);
        float gap=Mathf.AngleDifference(bodyYaw,headYaw);
        float run=Mathf.SmoothStep(.06f,1.9f,speedSmooth);
        float still=Mathf.Lerp(.30f,.03f,run);
        if (Mathf.Abs(gap)>1.12f) bodyYaw+=gap-Mathf.Sign(gap)*1.12f;
        else if (Mathf.Abs(lag)>still)
            bodyYaw+=(lag-Mathf.Sign(lag)*still)*(1f-Mathf.Exp(-dt*(3.25f+3.1f*run)));
        var yawB=new Basis(Vector3.Up,bodyYaw);

        float h=p.Head.Origin.Y-p.FloorY;
        squat=Mathf.Clamp((p.StandingHeight-h)/(p.StandingHeight*.46f),0f,1f);
        float look=Mathf.Clamp(Mathf.AngleDifference(bodyYaw,headYaw),-1.08f,1.08f);
        float shoulders=Mathf.Clamp(Mathf.AngleDifference(bodyYaw,heading),-.94f,.94f)*trust;
        float rotation=look*(.42f-.19f*trust)+.55f*shoulders;
        twist=Mathf.Lerp(twist,rotation,1f-Mathf.Exp(-dt*24f));
        float bend=-.08f-.98f*squat-.075f*run+.14f*Mathf.Clamp(p.Gaze.Y,-.72f,.42f);
        float lean=.12f*p.Head.Basis.X.Y+.047f*velSmooth.Dot(yawB.X)
                  +.09f*Mathf.Clamp(axis.Y,-.75f,.75f)*trust;
        float torsoTurn=twist;
        if ((p.IsHuman || p.RemoteHuman) && p.Driver is not BotDriver)
        {
            // Estimer le pivot des épaules à partir des deux poignets.
            // La tête garde sa pose OpenXR. Pas de geste déclenché par le tir.
            var upper=yawB*Rot(Vector3.Up,twist)*Rot(Vector3.Right,bend)*Rot(Vector3.Back,lean);
            var head=p.Head.Basis.Orthonormalized();
            var neck=ToSk(p.HeadPos-head*new Vector3(0,EyeUp,-.075f))
                     -upper.Slerp(head,.54f)*(restHead.Origin-restNeck.Origin);
            float turn=0;
            for(int i=0;i<2;i++)
            {
                if (!p.HandTracked[i]) continue;
                var wrist=ToSk(GlovePose.TrackedWrist(p.Hands[i],i==0?-1:1).Origin);
                var offset=upper*(restUpper[i].Origin-restNeck.Origin);
                var delta=wrist-neck-offset;
                float pressure=Mathf.SmoothStep(restArmA+restArmB-.012f,restArmA+restArmB+.195f,delta.Length());
                float lever=Vector3.Up.Cross(offset).Dot(delta.Normalized());
                turn+=.71f*pressure*Mathf.Clamp(lever/.146f,-1,1);
            }
            turn=Mathf.Clamp(turn,-.71f,.71f);
            reachTurn=Mathf.Lerp(reachTurn,turn,warped ? 1f : 1f-Mathf.Exp(-dt*30f));
            torsoTurn+=reachTurn;
        }
        var hips=yawB*Rot(Vector3.Up,torsoTurn*.33f)*Rot(Vector3.Right,bend*.51f);
        var rb=yawB*Rot(Vector3.Up,torsoTurn)*Rot(Vector3.Right,bend)*Rot(Vector3.Back,lean);

        // Le choc électrique est un effet de matière, jamais une pose imposée.
        if (raceSuit!=null)
        {
            stagger=Mathf.MoveToward(stagger,p.HandsState == HandsState.Stunned ? 1:0,dt*6.8f);
            float left=p.StunLeft/Mathf.Max(.01f,p.StunDuration);
            raceSuit.SetShaderParameter("discharge",new Vector3(stagger*FxKit.Flash,left,p.HeadPos.Y));
        }
        if (bChest < 0) hips = rb;

        // Remonter de l'œil au bassin en tenant compte de la rotation effective du cou.
        // Aucun filtre ne retarde les trois ancrages mesurés (tête, main G, main D).
        var headB = p.Head.Basis.Orthonormalized();
        var headBone = p.Head.Origin - headB * new Vector3(0, EyeUp, interceptor ? -.075f : -EyeForward);
        var neckB = rb.Slerp(headB, .54f);
        Vector3 waist = bChest < 0 ? Vector3.Zero : restChest.Origin - restPelvis.Origin;
        var pelvisSk = ToSk(headBone) - hips*waist - rb*(restNeck.Origin-restPelvis.Origin-waist)
                       - neckB*(restHead.Origin-restNeck.Origin);
        var rootGlobal = Skel.GetBoneGlobalPose(Skel.GetBoneParent(bPelvis));
        Skel.SetBonePosePosition(bPelvis, rootGlobal.AffineInverse() * pelvisSk);
        SetRot(bPelvis, hips * restPelvis.Basis);
        if (bChest >= 0) SetRot(bChest, rb * restChest.Basis);

        var headWant = headB * restHead.Basis;
        SetRot(bNeck, neckB * restNeck.Basis);
        SetRot(bHead, headWant);
        if (headScaleApplied != HeadInflate) { headScaleApplied = HeadInflate; Skel.SetBonePoseScale(bHead, Vector3.One * HeadInflate); }

        // --- Bras ---
        for (int i = 0; i < 2; i++) ArmIk(i, rb, dt);

        // --- Jambes ---
        LegsIk(dt, yawB);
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

    void ArmIk(int i, Basis rb, float dt)
    {
        var p = Subject!;
        var skT = Skel!.GlobalTransform;
        float S = skT.Basis.Scale.X;
        int sign=i==0?-1:1;
        bool measured=(p.IsHuman || p.RemoteHuman) && p.Driver is not BotDriver;
        var hand=p.Hands[i];
        if (measured)
        {
            // Si une manette est masquée, conserver sa dernière position par
            // rapport au joueur. Ne pas envoyer le coude vers l'origine du suivi.
            if (p.HandTracked[i])
            {
                lastContact[i]=hand.Translated(-p.HeadPos);
                measuredHand[i]=true;
            }
            else hand=measuredHand[i] ? lastContact[i].Translated(p.HeadPos)
                : new Transform3D(rb,p.HeadPos+rb*new Vector3(.28f*sign,-.56f,-.21f));
        }
        else measuredHand[i]=false;
        var fingers=-hand.Basis.Z.Normalized();
        var handFrame=HandBasis(i,hand);
        var target=hand.Origin-fingers*PalmOffset;
        if (gloves[i] != null || mechanical != null)
        {
            bool held=p.HeldBall!=null && (int)p.HeldHand==i;
            holding[i]=held ? 1f : Mathf.MoveToward(holding[i],0,dt*10.5f);
            float radius=Tuning.C.Throw.BallRadius;
            if (measured)
            {
                // Rigide comme le gant de la vue casque. La taille du joueur
                // s'applique au corps, pas à l'écart physique paume / manette.
                var wrist=GlovePose.TrackedWrist(hand,sign);
                target=wrist.Origin;
                handFrame=wrist.Basis;
            }
            else
            {
                // Le pilote du bot donne le centre de prise, sans contrôleur.
                radius/=S;
                handFrame*=Basis.Identity.Slerp(GlovePose.InHand(sign),holding[i]);
                var centre=hand.Origin+fingers*Tuning.C.Throw.HoldForward;
                target=target.Lerp(centre-handFrame*GlovePose.Centre(sign,radius)*S,holding[i]);
            }
            Skel.SetBonePoseScale(bHand[i],measured ? Vector3.One/S : Vector3.One);
            float grip=measured?p.GripPressure[i]:(p.Grab[i] || p.Modifier[i] ? .92f : .07f);
            float trigger=measured?p.IndexPressure[i]:(p.Grab[i]?1:.05f);
            fist[i]=Mathf.Lerp(fist[i],grip,Mathf.Min(1,dt*20));
            indexCurl[i]=Mathf.Lerp(indexCurl[i],trigger,Mathf.Min(1,dt*20));
            gloves[i]?.Apply(holding[i],radius,fist[i],indexCurl[i]);
            mechanical?.Apply(i,holding[i],fist[i],indexCurl[i]);
        }
        var wristTarget = (target - skT.Origin) / S;
        var parent = Skel.GetBoneGlobalPose(Skel.GetBoneParent(bUpper[i]));
        var shoulder = parent * shoulderRest[i];
        var reach = wristTarget - shoulder;
        // Translation bornée de l'omoplate, toujours depuis le repos. Cela évite de
        // détacher un gant à bout de bras ou de rallonger les os en cas de perte de suivi.
        if (athlete || interceptor)
        {
            float lift=Mathf.SmoothStep(.04f,.47f,reach.Y);
            float across=Mathf.SmoothStep(.035f,.38f,-sign*reach.Dot(rb.X));
            float forward=Mathf.SmoothStep(.07f,.535f,reach.Dot(-rb.Z));
            // La clavicule avance pour une portée devant le corps ou croisée.
            var glide=Vector3.Up*(.043f*lift)-rb.Z*(.033f*forward+.036f*across)
                     -rb.X*(.031f*across*sign);
            var excess=reach-glide;
            glide+=excess.Normalized()*Mathf.Clamp(excess.Length()-restArmA-restArmB+.027f,0,.089f);
            shoulder+=glide.LimitLength(.095f);
            Skel.SetBonePosePosition(bUpper[i],parent.AffineInverse()*shoulder);
        }

        var toT=wristTarget-shoulder;
        float d=toT.Length();
        var u=d<1e-5f ? Vector3.Down : toT/d;
        float a=restArmA,b=restArmB;
        if (athlete || interceptor)
        {
            // La portée du modèle de base n'est pas celle de tous les joueurs.
            // Garder de la flexion près de l'extension. Au-delà de la portée
            // humaine, borner la correction pour résister aux pertes de suivi.
            float k=measured ? Mathf.Clamp((d+.002f)/(a+b),1,1.235f) : 1f;
            a*=k; b*=k;
            if (d<Mathf.Abs(a-b)+.002f)
            {
                float half=(a+b)*.5f;
                a=b=half;
            }
            Skel.SetBonePosePosition(bLower[i],new Vector3(0,a,0));
            Skel.SetBonePosePosition(bHand[i],new Vector3(0,b,0));
        }
        float dd=Mathf.Clamp(d,.0001f,a+b-.002f);
        float cosA = Mathf.Clamp((a * a + dd * dd - b * b) / (2f * a * dd), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);
        float side = i == 0 ? -1f : 1f;
        // Un bras armé s'ouvre latéralement. En garde, le coude redescend devant les
        // côtes. Projeter le plan précédent évite une inversion au passage de la verticale.
        float elevated = Mathf.SmoothStep(-.21f,.31f,toT.Y);
        float aft = Mathf.SmoothStep(.02f,.26f,toT.Dot(rb.Z));
        // Une paume levée au-dessus de l'épaule peut rouler de 180° sans
        // déplacer le coude. Ouvrir le bras vers l'extérieur et garder le
        // coude sous le poignet, y compris au retour devant la visière.
        float raised=Mathf.SmoothStep(-.16f,.19f,toT.Y);
        var lateral=rb.X*side;
        var pole = measured && interceptor
            ? lateral*(.43f+.59f*raised) - Vector3.Up*(1.12f+.40f*raised)
                + rb.Z*(.51f-.64f*raised-.40f*aft)
            : rb * new Vector3(side*(.49f+.91f*elevated), -1f+.93f*elevated,
                                      .54f+.31f*elevated-.66f*aft);
        pole -= u*pole.Dot(u);
        var last = elbowPlane[i] - u*elbowPlane[i].Dot(u);
        if (pole.LengthSquared() < .008f) pole = last;
        if (pole.LengthSquared() < .0001f)
        {
            pole = u.Cross(rb.X*side);
            if (pole.LengthSquared() < .0001f) pole = u.Cross(rb.Z);
        }
        pole = pole.Normalized();
        if (measured && (gloves[i]!=null || interceptor))
        {
            // Le plan de flexion suit aussi la direction des doigts mesurée.
            // À longueur de bras constante le coude est sur un cercle. Choisir
            // la zone où l'avant-bras rejoint naturellement la paume.
            var wristBack=(-handFrame.Y).Slide(u);
            float confidence=Mathf.SmoothStep(.075f,.46f,wristBack.Length());
            if (confidence>.001f)
            {
                float shift=pole.SignedAngleTo(wristBack.Normalized(),u);
                float support=Mathf.SmoothStep(.03f,.20f,a*sinA);
                float weight=confidence*(.72f+.24f*support);
                if (interceptor) weight*=Mathf.Lerp(.76f,.27f,raised);
                // Lorsque la paume est opposée au pôle de repos, les deux
                // sens sont presque équivalents. Garder le plus proche du
                // coude précédent au lieu de changer de côté en une image.
                float limit=1.73f+.56f*Mathf.SmoothStep(-.18f,.18f,toT.Y);
                if (Mathf.Abs(shift)>2.94f && last.LengthSquared()>.01f)
                {
                    var alt=pole.Rotated(u,-Mathf.Sign(shift)*limit*weight);
                    var same=pole.Rotated(u,Mathf.Sign(shift)*limit*weight);
                    if (last.Dot(alt)>last.Dot(same)) shift=-shift;
                }
                var adjusted=pole.Rotated(u,Mathf.Clamp(shift,-limit,limit)*weight);
                // Limiter la rotation interne qui ferait traverser la poitrine.
                float inward=-sign*adjusted.Dot(rb.X);
                float close=1f-Mathf.SmoothStep(.08f,.35f,-toT.Dot(rb.Z));
                pole=pole.Slerp(adjusted,1f-.76f*close*Mathf.SmoothStep(.07f,.76f,inward)).Normalized();
            }
        }
        if (measured && interceptor && raised>0 && a*sinA>.001f)
        {
            // Sur le cercle des coudes possibles, limiter la montée du
            // bras avant que la main ne soit vraiment au-dessus de la tête.
            // Respecter la hauteur minimale imposée par les longueurs des os.
            var down=Vector3.Down.Slide(u);
            float span=down.Length();
            if (span>.01f)
            {
                down/=span;
                float ceiling=.061f+.16f*Mathf.SmoothStep(.35f,.64f,toT.Y);
                float c=(u.Y*a*cosA-ceiling)/(a*sinA*span);
                float limit=Mathf.Acos(Mathf.Clamp(c,-1f,.985f));
                float angle=down.SignedAngleTo(pole,u);
                if (Mathf.Abs(angle)>limit)
                    pole=down.Rotated(u,Mathf.Lerp(angle,Mathf.Clamp(angle,-limit,limit),raised)).Normalized();
            }
            // Une main à la verticale de la visière ne doit pas rabattre le
            // coude vers le nez. Laisser en revanche croiser une vraie passe.
            float outside=raised*Mathf.SmoothStep(-.30f,-.09f,toT.Dot(lateral));
            var outAxis=lateral.Slide(u);
            float room=outAxis.Length()*a*sinA;
            if (outside>.01f && room>.01f)
            {
                var axis=outAxis.Normalized();
                float minOut=.046f;
                float limit=Mathf.Acos(Mathf.Clamp((minOut-u.Dot(lateral)*a*cosA)/room,-1f,.96f));
                float angle=axis.SignedAngleTo(pole,u);
                if (Mathf.Abs(angle)>limit)
                    pole=axis.Rotated(u,Mathf.Lerp(angle,Mathf.Clamp(angle,-limit,limit),outside)).Normalized();
            }
        }
        // Lisser la direction après les contraintes anatomiques : limiter
        // uniquement la rotation du coude, jamais la pose de la manette.
        if (last.LengthSquared() > .001f)
        {
            last=last.Normalized();
            float angle=last.SignedAngleTo(pole,u);
            float speed=Mathf.Lerp(6.7f,measured && interceptor ? 13f : 25f,Mathf.SmoothStep(.6f,4f,p.HandVelocity[i].Length()));
            pole=last.Rotated(u,Mathf.Clamp(angle,-dt*speed,dt*speed));
        }
        elbowPlane[i] = pole;
        var elbow = shoulder + u*(a*cosA) + pole*(a*sinA);
        var upperDir = (elbow - shoulder).Normalized();
        var lowerDir = (shoulder + u*dd - elbow).Normalized();
        Basis upperNew;
        if (athlete && !interceptor)
        {
            // Transporter le plan de flexion autour de l'humérus. Une rotation
            // du bas vers le haut ne doit pas faire vriller toute la manche.
            var hinge=pole.Cross(u).Normalized();
            var x=armSide[i]-upperDir*armSide[i].Dot(upperDir);
            if (x.LengthSquared()<.0001f) x=hinge;
            else
            {
                x=x.Normalized();
                float turn=x.SignedAngleTo(hinge,upperDir);
                x=x.Rotated(upperDir,Mathf.Clamp(turn,-dt*15,dt*15));
            }
            armSide[i]=x;
            upperNew=new Basis(x,upperDir,x.Cross(upperDir)).Orthonormalized();
        }
        else upperNew=new Basis(new Quaternion(rb * restUpper[i].Basis.Y,upperDir))*rb*restUpper[i].Basis;
        SetRot(bUpper[i], upperNew);
        var straight = upperNew * (restUpper[i].Basis.Inverse() * restLower[i].Basis);
        // L'Intercepteur a déjà le coude légèrement fléchi au repos. Faire
        // coïncider l'axe du segment réel avec la direction calculée par l'IK.
        var lowerNew = new Basis(new Quaternion(interceptor ? straight.Y.Normalized() : upperDir,lowerDir)) * straight;
        // Répartir la pronation sur l'avant-bras sans modifier la cible de la paume.
        var thumb = handFrame.Z - lowerDir * handFrame.Z.Dot(lowerDir);
        if (interceptor)
        {
            // Le moyeu transversal du coude reste normal au plan de flexion.
            var hinge=lowerDir.Cross(upperDir);
            if (hinge.LengthSquared()>.0001f)
            {
                var restAxis=restLower[i].Basis.Y.Normalized();
                var mount=new Basis(new Quaternion(Vector3.Down,restAxis)) * Vector3.Right;
                var actual=lowerNew*(restLower[i].Basis.Inverse()*mount);
                float turn=actual.SignedAngleTo(-hinge.Normalized(),lowerDir);
                lowerNew=Rot(lowerDir,turn)*lowerNew;
            }
        }
        else if (athlete)
        {
            if (thumb.LengthSquared()>.06f)
            {
                float turn=lowerNew.Z.SignedAngleTo(thumb.Normalized(),lowerDir);
                float desired=.46f*Mathf.Clamp(turn,-1.62f,1.62f);
                armRoll[i]=Mathf.MoveToward(armRoll[i],desired,dt*9.5f);
            }
            lowerNew=Rot(lowerDir,armRoll[i])*lowerNew;
        }
        SetRot(bLower[i], lowerNew);
        SetRot(bHand[i], handFrame);
    }

    void LegsIk(float dt, Basis yawB)
    {
        var skT = Skel!.GlobalTransform;
        float S = skT.Basis.Scale.X;
        Vector3 ankleBase = skT.Origin + Vector3.Up*restFoot[0].Origin.Y*S;
        Vector3 Stance(int i)
        {
            float s = i == 0 ? -1 : 1;
            // Les pieds restent plantés lors d'une flexion sur place.
            var plant = new Vector3(s*.163f,0,.074f+s*.039f);
            return ankleBase + yawB * plant;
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
            var pole = yawB * new Vector3(side * (.15f+.28f*squat), 0f, -1f);       // genoux vers l'avant
            pole -= u * pole.Dot(u);
            pole = pole.LengthSquared() < 1e-6f ? Vector3.Forward : pole.Normalized();
            var knee = hip + u * (a * cosA) + pole * (a * sinA);
            var thighDir = (knee - hip).Normalized();
            var calfDir = (hip + u * dd - knee).Normalized();
            if (d > a + b) calfDir = (hip + u * (a + b) - knee).Normalized();

            var thighNew = new Basis(new Quaternion(yawB * restThigh[i].Basis.Y, thighDir)) * yawB * restThigh[i].Basis;
            SetRot(bThigh[i], thighNew);
            var straight = thighNew * (restThigh[i].Basis.Inverse() * restCalf[i].Basis);
            // Le genou de l'Intercepteur est déjà fléchi au repos. Aligner
            // l'axe du mollet sur la cheville sans ajouter deux fois cet angle.
            var calfNew = interceptor
                ? new Basis(new Quaternion(straight.Y.Normalized(), calfDir)) * straight
                : Rot(thighDir.Cross(calfDir), Mathf.Acos(Mathf.Clamp(thighDir.Dot(calfDir), -1f, 1f))) * straight;
            SetRot(bCalf[i], calfNew);
            float roll = moving ? -.23f * Mathf.Sin(stepProgress*Mathf.Tau) : 0;
            SetRot(bFoot[i], yawB * Rot(Vector3.Up,interceptor ? 0f : -side*.142f) * Rot(Vector3.Right, roll) * restFoot[i].Basis);
            marks[i]?.Update(!Ghosted,appliedLayer);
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
