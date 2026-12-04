using Godot;

namespace DogeballVR.Visual;

/// <summary>
/// Avatar de la DA v3 : combinaison unie à la couleur de l'équipe, jambes sombres, épaules marquées, tête sphérique avec
/// visière sombre, grandes mains blanches, disque blanc (équipe 1) ou losange blanc (équipe 2) sur le torse.
/// Sert pour les bots et (réseau) pour les joueurs distants.
/// Personnage riggé : touché = animation « Recul » (tirée de « Touche », bras baissés, voir AddRecoil) + recul court à l'opposé du tireur + éclat blanc de 0,1 s ; KO = animation « KO »,
/// jouée par une copie du modèle laissée sur place quand le joueur disparaît aussitôt (bot ou joueur distant masqué au KO).
/// </summary>
public partial class Avatar : Node3D
{
    public Node3D Head { get; private set; } = null!;
    public Node3D LeftHand { get; private set; } = null!;
    public Node3D RightHand { get; private set; } = null!;
    Node3D torso = null!;

    // Personnage riggé (assets/models/avatar_<équipe>_rig.glb) : un seul maillage animé, piloté par le déplacement et les événements de jeu.
    Node3D? body;
    AnimationPlayer? anim;
    int playerId = -1;
    Vector3 lastHead;
    float speed;
    double actionLeft;
    readonly System.Collections.Generic.Dictionary<Gameplay.Ball, (bool held, int owner, float speed)> seenBalls = new();
    readonly System.Collections.Generic.List<Gameplay.Ball> goneBalls = new();
    float climb;   // vitesse verticale de la tête (saut)
    bool dash;
    /// <summary>Le joueur charge un tir (clic maintenu) : pose « Armer » tenue jusqu'au lâcher, qui enchaîne sur « Lancer ».</summary>
    public bool Charging { get; set; }     // pointe de vitesse horizontale vue depuis la dernière image (dash ou esquive)
    /// <summary>Centre de la tête du modèle au-dessus des pieds, à l'échelle 1 : lu sur le repos du squelette (os Tete + 13 cm,
    /// voir <see cref="RestHeadHeight"/>), car chaque perso a sa taille. 1,62 m sans squelette (avatar de secours).</summary>
    float headHeight = DefaultHeadHeight;
    const float DefaultHeadHeight = 1.62f;
    /// <summary>De l'os Tete (base du crâne) au centre de la tête, mètres du modèle.</summary>
    public const float HeadAboveBone = 0.13f;

    static readonly System.Collections.Generic.List<Avatar> all = new();
    string modelName = "";
    Vector3 bodyBase;            // position du corps posée par Pose (sans le recul)
    ulong lastPoseFrame;         // les bots n'appellent pas Pose : leur vitesse se déduit alors du déplacement du corps
    Vector3 lastBodyGlobal;
    Vector3 kickDir;             // recul de touche (monde, horizontal), amorti par kickAge
    double kickAge = 99;
    ulong flashUntil;            // éclat blanc (temps réel : il reste visible pendant l'arrêt sur image)
    StandardMaterial3D? flashMat;
    MeshInstance3D[] meshes = System.Array.Empty<MeshInstance3D>();
    double ghostWindow;          // KO à l'instant : si l'avatar est masqué dans ce délai, une copie joue la chute
    Transform3D koTransform;

    // IK (AvatarIk) : bras d'un joueur VR sur ses mains réseau, pose d'armé balle en main, accroupi sans traverser le sol.
    /// <summary>Témoin (--ik-off) : comportement d'avant l'IK, pour les captures avant/après et les tests.</summary>
    public static bool IkEnabled = true;
    AvatarIk? ik;
    bool trackable;              // joueur humain (pas un bot) : ses mains réseau sont celles d'un casque s'il joue en VR
    Vector3 netLeft, netRight;   // mains reçues par Pose (monde)
    float trackBlend, armedBlend;
    Gameplay.Ball? heldBall;
    float floorY;                // sol sous les pieds (altitude réseau : terrasse ou lift), passé par Pose
    float lastYaw;
    float standing = DefaultHeadHeight; // hauteur de tête debout mesurée du joueur (au-dessus du sol)
    bool standingMeasured;
    float steadyHead;
    double steadyFor;
    float crouchDrop;            // descente de la tête du modèle (m, monde) : accroupi
    float modelScale = 1f;       // modèle à la taille du joueur (0,8 à 1,2)
    Vector3 lastBallAt;          // dernière position de la balle tenue (fondu de l'armé après le lâcher)
    float headFix;               // correction du bassin qui ramène la tête du modèle sur la vraie tête (accroupi)
    float trackL = 1f, trackR = 1f;   // bras suivis (0 : manette perdue)
    bool airborne;               // tête au-dessus de la taille debout : saut
    float steadyFloor;
    float punchT = 99f;          // temps depuis le lâcher (coup de bras des avatars sans mains suivies)
    Vector3 punchFrom;
    float windup;                // élan du bot balle en main (0 à 1)
    float bodyYaw;               // cap du corps : suit le casque avec une zone morte (coup d'œil sans tourner les pieds)
    bool bodyYawSet;
    float turnedFor;             // tête tournée de plus de 20° par rapport au corps depuis… (s)
    Node3D? shownHold;           // balle d'un joueur distant chez un client : affichée ici (main armée, ou main réseau en VR)
    bool? heldLeft;              // joueur VR : la balle est dans sa main gauche (null : pas encore vu)
    Gameplay.Ball? shownBall;
    bool showing;                // la balle tenue s'affiche dans la main de cet avatar
    float catchBlend;            // balle du bot dans la main animée pendant l'attrape ou le ramassage
    bool pcHands;                // sans salle : mains factices d'un joueur PC reconnues (TrackPcHands)
    float pcFor;
    static System.Collections.Generic.List<Gameplay.Ball> frameBalls = new();
    static ulong frameBallsAt = ulong.MaxValue;

    MeshInstance3D? blob;
    float blobGround, dynRoll, dynPitch, squashPop;
    bool wasAirborneAvatar;
    static StandardMaterial3D? blobMat;

    public static void ClearCache() => blobMat = null;

    /// <summary>Ombre portée simple : disque au dégradé radial sombre, posé à plat sous les pieds.</summary>
    static MeshInstance3D BlobShadow(bool quest)
    {
        blobMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.05f, 0.06f, 0.14f, quest ? 0.55f : 0.24f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoTexture = new GradientTexture2D
            {
                Gradient = new Gradient { Offsets = new[] { 0f, 0.5f, 1f }, Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0) } },
                Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64,
            },
        };
        return new MeshInstance3D
        {
            Name = "OmbreSimple", Mesh = new PlaneMesh { Size = new Vector2(0.85f, 0.85f) }, MaterialOverride = blobMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true,
        };
    }

    /// <summary>
    /// Hauteur du centre de la tête au repos, dans l'espace du modèle (pieds à 0) : os Tete du squelette + <see cref="HeadAboveBone"/>.
    /// Les persos n'ont pas tous la même taille (Tete entre 1,44 et 1,52 m) : une constante commune posait la tête d'un perso
    /// plus petit sous celle du joueur.
    /// </summary>
    static float RestHeadHeight(Node3D model, Skeleton3D skel)
    {
        int bone = skel.FindBone("Tete");
        if (bone < 0) bone = skel.FindBone("Head");   // mannequin type Unreal (tools/blender/mannequin.py), même repère : base du crâne
        if (bone < 0) return DefaultHeadHeight;
        var toModel = skel.Transform;
        for (var n = skel.GetParent(); n != null && n != model; n = n.GetParent())
            if (n is Node3D n3) toModel = n3.Transform * toModel;
        float y = (toModel * skel.GetBoneGlobalRest(bone).Origin).Y + HeadAboveBone;
        return y > 1.2f && y < 2.1f ? y : DefaultHeadHeight;   // rig inattendu : on garde la valeur historique
    }

    /// <summary>
    /// Préserve les matériaux PBR texturés / peints des nouveaux héros sculptés (pattern 8/9 ou AlbedoTexture) ;
    /// ne teinte plus par-dessus qu'en dernier recours sur un mannequin gris brut non texturé.
    /// </summary>
    static void TintRiggedAvatar(Node3D rigged, int team, bool bot)
    {
        var teamCol = Palette.Team(team);
        var jerseyCol = team == 0
            ? new Color("d94f14").Lerp(new Color("3a3f50"), bot ? 0.28f : 0.16f)
            : new Color("1678d6").Lerp(new Color("2e3c54"), bot ? 0.28f : 0.16f);
        StandardMaterial3D? jersey = null, accent = null;
        foreach (var n in rigged.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi || mi.Mesh == null) continue;
            int count = mi.Mesh.GetSurfaceCount();
            for (int i = 0; i < count; i++)
            {
                var mat = mi.GetActiveMaterial(i);
                if (mat is ShaderMaterial sm)
                {
                    int pat = sm.GetShaderParameter("pattern").AsInt32();
                    if (pat is 8 or 9) continue;   // héros PBR sculptés & texturés : on garde toutes leurs matières intactes !
                }
                if (mat is BaseMaterial3D bm && bm.AlbedoTexture != null) continue;

                jersey ??= new StandardMaterial3D
                {
                    AlbedoColor = jerseyCol, Roughness = 0.52f, Metallic = 0.12f,
                    RimEnabled = true, Rim = 0.45f, RimTint = 0.65f,
                };
                accent ??= new StandardMaterial3D
                {
                    AlbedoColor = teamCol.Lerp(Colors.White, 0.25f), EmissionEnabled = true, Emission = teamCol,
                    EmissionEnergyMultiplier = 1.6f, Roughness = 0.35f,
                };
                string name = (mat?.ResourceName ?? "").ToLowerInvariant();
                mi.SetSurfaceOverrideMaterial(i, name.Contains("neon") || name.Contains("equipe") || name.Contains("accent") ? accent : jersey);
            }
        }
    }

    public static Avatar Create(int team, bool bot, int playerId = -1)
    {
        var avatar = new Avatar { Name = "Avatar", playerId = playerId };
        string teamName = team == 0 ? "orange" : "bleu";
        // deux persos par équipe (Riko/Bo, Nova/Kai) : le second joueur de chaque équipe prend la variante
        var rigged = (playerId >= 0 && playerId / 2 % 2 == 1 ? ModelLibrary.Instance($"avatar_{teamName}2_rig") : null)
                     ?? ModelLibrary.Instance($"avatar_{teamName}_rig");
        if (rigged != null)
        {
            avatar.body = rigged;
            avatar.modelName = $"avatar_{teamName}_rig";
            avatar.anim = rigged.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            avatar.AddChild(rigged);
            TintRiggedAvatar(rigged, team, bot);
            foreach (var loop in new[] { "Repos", "Course", "Armer" })
                if (avatar.anim?.HasAnimation(loop) == true) avatar.anim.GetAnimation(loop).LoopMode = Animation.LoopModeEnum.Linear;
            if (avatar.anim != null) AddRecoil(avatar.anim);
            avatar.anim?.Play("Repos");
            if (rigged.FindChildren("*", "Skeleton3D", true, false) is { Count: > 0 } skels && skels[0] is Skeleton3D skel)
            {
                avatar.ik = new AvatarIk { Name = "AvatarIk" };
                skel.AddChild(avatar.ik);
                avatar.headHeight = avatar.standing = RestHeadHeight(rigged, skel);
            }
            avatar.trackable = !bot && playerId >= 0;
            // Nœuds attendus par les appelants (tête, mains) : vides, le modèle animé porte le rendu.
            avatar.Head = new Node3D { Name = "Head" };
            avatar.LeftHand = new Node3D { Name = "LeftHand" };
            avatar.RightHand = new Node3D { Name = "RightHand" };
            avatar.torso = new Node3D { Name = "Torso" };
            foreach (var n in new[] { avatar.Head, avatar.LeftHand, avatar.RightHand, avatar.torso }) avatar.AddChild(n);
            avatar.AddChild(avatar.blob = BlobShadow(ModelLibrary.Quest));
            avatar.Pose(new Vector3(0, 1.6f, 0), 0f, new Vector3(-0.35f, 1.0f, -0.2f), new Vector3(0.35f, 1.0f, -0.2f));
            return avatar;
        }
        var color = bot ? Palette.BotTeam(team) : Palette.Team(team);
        var suit = Materials.Flat(color);
        var dark = Materials.Flat(Palette.Panel);
        var white = Materials.Flat(Palette.Lines);

        // Modèles Blender (assets/models) pour tout le monde, bots compris ; fichiers absents : formes simples ci-dessous.
        string team_ = team == 0 ? "orange" : "bleu";
        var bodyModel = ModelLibrary.Instance($"avatar_{team_}_corps");
        var headModel = ModelLibrary.Instance($"avatar_{team_}_tete");
        var gloveModel = ModelLibrary.Instance("main");

        avatar.torso = new Node3D { Name = "Torso" };
        if (bodyModel != null) avatar.torso.AddChild(bodyModel);
        else
        {
            avatar.torso.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.22f, Height = 0.75f }, MaterialOverride = suit });
            // Épaules marquées.
            foreach (float side in new[] { -1f, 1f })
                avatar.torso.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f }, Position = new Vector3(0.24f * side, 0.2f, 0), MaterialOverride = suit });
            // Jambes sombres sous le torse.
            foreach (float side in new[] { -1f, 1f })
                avatar.torso.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.09f, Height = 0.7f }, Position = new Vector3(0.11f * side, -0.6f, 0), MaterialOverride = dark });
            // Emblème blanc sur le torse (face avant = -Z) : disque pour l'équipe 1, losange pour l'équipe 2.
            avatar.torso.AddChild(team == 0
                ? new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.085f, BottomRadius = 0.085f, Height = 0.02f }, Position = new Vector3(0, 0.1f, -0.215f), RotationDegrees = new Vector3(90, 0, 0), MaterialOverride = white }
                : new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.02f) }, Position = new Vector3(0, 0.1f, -0.215f), RotationDegrees = new Vector3(0, 0, 45), MaterialOverride = white });
        }
        avatar.AddChild(avatar.torso);

        avatar.Head = new Node3D { Name = "Head" };
        if (headModel != null) avatar.Head.AddChild(headModel);
        else
        {
            avatar.Head.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.13f, Height = 0.26f }, MaterialOverride = suit });
            // Visière sombre, pas de visage.
            avatar.Head.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.2f, 0.07f, 0.06f) }, Position = new Vector3(0, 0.01f, -0.1f), MaterialOverride = dark,
            });
        }
        avatar.AddChild(avatar.Head);

        avatar.LeftHand = MakeGlove(white, gloveModel);
        avatar.RightHand = MakeGlove(white, ModelLibrary.Instance("main"));
        avatar.AddChild(avatar.LeftHand);
        avatar.AddChild(avatar.RightHand);
        avatar.Pose(new Vector3(0, 1.6f, 0), 0f, new Vector3(-0.35f, 1.0f, -0.2f), new Vector3(0.35f, 1.0f, -0.2f));
        return avatar;
    }

    /// <summary>
    /// Réaction de touche « Recul », fabriquée à l'exécution (le modèle n'est pas modifié) : le clip « Touche » du modèle lève les deux
    /// bras à l'horizontale pendant 0,45 s, ce qui se lit comme une pose en T. On garde son buste et sa tête rejetés en arrière et son
    /// recul de bassin, avec les bras du repos (le long du corps). Ajouté une fois à la bibliothèque partagée du modèle.
    /// </summary>
    static void AddRecoil(AnimationPlayer ap)
    {
        if (ap.HasAnimation(RecoilName) || !ap.HasAnimation("Touche") || !ap.HasAnimation("Repos")) return;
        var hit = (Animation)ap.GetAnimation("Touche").Duplicate();
        var idle = ap.GetAnimation("Repos");
        for (int t = 0; t < hit.GetTrackCount(); t++)
        {
            string path = hit.TrackGetPath(t).ToString();
            if (hit.TrackGetType(t) != Animation.TrackType.Rotation3D || !System.Array.Exists(AvatarIk.ArmBones, b => path.EndsWith(":" + b))) continue;
            int i = idle.FindTrack(hit.TrackGetPath(t), Animation.TrackType.Rotation3D);
            if (i < 0 || idle.TrackGetKeyCount(i) == 0) continue;
            var down = (Quaternion)idle.TrackGetKeyValue(i, 0);
            while (hit.TrackGetKeyCount(t) > 0) hit.TrackRemoveKey(t, 0);
            hit.RotationTrackInsertKey(t, 0, down);
        }
        if (ap.HasAnimationLibrary("")) ap.GetAnimationLibrary("").AddAnimation(RecoilName, hit);
    }

    const string RecoilName = "Recul";

    /// <summary>Gant seul (modèle <c>main</c>, sphère blanche à défaut), doigts vers -Z : mains du joueur VR local.</summary>
    public static Node3D Glove() => MakeGlove(Materials.Flat(Palette.Lines), ModelLibrary.Instance("main"));

    static Node3D MakeGlove(Material white, Node3D? model)
    {
        var glove = new Node3D { Name = "Glove" };
        if (model != null)
        {
            model.RotationDegrees = new Vector3(-90, 0, 0);   // doigts vers l'avant (-Z)
            glove.AddChild(model);
        }
        else glove.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.11f, Height = 0.22f }, MaterialOverride = white });
        return glove;
    }

    public override void _EnterTree()
    {
        if (body == null) return;
        Gameplay.MatchController.HitScored += OnHit;
        all.Add(this);
    }

    public override void _ExitTree()
    {
        if (body == null) return;
        Gameplay.MatchController.HitScored -= OnHit;
        all.Remove(this);
        frameBalls.Clear();   // aucune balle gardée d'une scène à l'autre (ni à la fermeture)
        frameBallsAt = ulong.MaxValue;
    }

    /// <summary>Fait réagir l'avatar de la cible comme sur une touche validée (utilisé par --impact-test).</summary>
    public static void React(int shooterId, int targetId, bool kill)
    {
        foreach (var a in all.ToArray()) if (IsInstanceValid(a)) a.OnHit(shooterId, targetId, kill);
    }

    void OnHit(int shooterId, int targetId, bool kill)
    {
        if (targetId != playerId || playerId < 0 || body == null) return;
        PlayAction(kill ? "KO" : anim?.HasAnimation(RecoilName) == true ? RecoilName : "Repos", kill ? 3.0 : 0.45);
        Flash();
        if (kill) { ghostWindow = 0.25; koTransform = body.GlobalTransform; return; }
        // Recul : à l'opposé du tireur (sinon vers l'arrière du personnage, +Z : il regarde vers -Z).
        Vector3 dir = body.GlobalTransform.Basis.Z;
        foreach (var n in GetTree().GetNodesInGroup("hurtboxes"))
            if (n is Gameplay.Hurtbox h && h.PlayerId == shooterId) dir = body.GlobalPosition - h.GlobalPosition;
        dir.Y = 0;
        kickDir = dir.LengthSquared() > 1e-4f ? dir.Normalized() : Vector3.Back;
        kickAge = 0;
    }

    /// <summary>Éclat blanc sur tout le modèle (calque par-dessus les matériaux, le modèle n'est pas modifié).</summary>
    void Flash()
    {
        if (body == null || DisplayServer.GetName() == "headless") return;
        if (meshes.Length == 0)
        {
            var found = new System.Collections.Generic.List<MeshInstance3D>();
            foreach (var n in body.FindChildren("*", "MeshInstance3D", true, false)) if (n is MeshInstance3D mi) found.Add(mi);
            meshes = found.ToArray();
        }
        flashMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1, 1, 1, 0.85f),
        };
        foreach (var mi in meshes) if (IsInstanceValid(mi)) mi.MaterialOverlay = flashMat;
        flashUntil = Time.GetTicksMsec() + FlashMs;
    }

    const ulong FlashMs = 110;
    const double KickTime = 0.3;
    const float KickDistance = 0.28f;

    /// <summary>Recul (mètres) à l'instant t : sortie vive en 0,05 s puis retour amorti.</summary>
    static float KickAmount(double t) =>
        t >= KickTime ? 0f : t < 0.05 ? KickDistance * (float)(t / 0.05) : KickDistance * Mathf.Pow(1f - (float)((t - 0.05) / (KickTime - 0.05)), 2f);

    Vector3 KickLocal()
    {
        float k = KickAmount(kickAge);
        if (k <= 0f) return Vector3.Zero;
        return GlobalTransform.Basis.Inverse() * (kickDir * k);
    }

    /// <summary>Copie du modèle laissée sur place, qui joue « KO » puis rétrécit : le joueur, lui, est déjà masqué.</summary>
    void SpawnKoGhost()
    {
        var scene = GetTree()?.CurrentScene;
        if (scene == null || modelName == "" || DisplayServer.GetName() == "headless") return;
        var ghost = ModelLibrary.Instance(modelName);
        if (ghost == null) return;
        scene.AddChild(ghost);
        ghost.GlobalTransform = koTransform;
        GD.Print($"[Avatar] KO du joueur {playerId} : chute jouée par une copie (joueur masqué)");
        if (ghost.FindChild("AnimationPlayer", true, false) is AnimationPlayer ap && ap.HasAnimation("KO")) ap.Play("KO");
        var tw = ghost.CreateTween();
        tw.TweenInterval(0.95);
        tw.TweenProperty(ghost, "scale", new Vector3(0.05f, 0.05f, 0.05f), 0.22).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
        tw.TweenCallback(Callable.From(ghost.QueueFree));
    }

    /// <summary>Joue une animation ponctuelle (lancer, attrape, esquive, touché, KO) puis revient à la course ou au repos.</summary>
    public void PlayAction(string name, double seconds)
    {
        if (anim == null || !anim.HasAnimation(name)) return;
        // Même geste déjà en cours (élan du bot puis lâcher de la balle) : on le prolonge au lieu de le reprendre au début.
        if (actionLeft > 0 && anim.CurrentAnimation == name) { actionLeft = Mathf.Max(actionLeft, seconds); return; }
        anim.Play(name, 0.08);
        anim.SpeedScale = 1f;
        actionLeft = seconds;
    }

    public override void _Process(double delta)
    {
        if (body == null || anim == null || delta <= 0) return;
        if (flashUntil != 0 && Time.GetTicksMsec() >= flashUntil)
        {
            flashUntil = 0;
            foreach (var mi in meshes) if (IsInstanceValid(mi)) mi.MaterialOverlay = null;
        }
        else if (flashUntil != 0 && flashMat != null)
            flashMat.AlbedoColor = new Color(1, 1, 1, 0.85f * (flashUntil - Time.GetTicksMsec()) / FlashMs);
        if (ghostWindow > 0)
        {
            ghostWindow -= delta;
            if (!IsVisibleInTree()) { ghostWindow = 0; SpawnKoGhost(); }
        }
        if (kickAge < KickTime + 0.1)
        {
            kickAge += delta;
            body.Position = bodyBase + KickLocal();
        }
        // Bot : pas d'appel à Pose, la vitesse (course ou repos) se lit sur le déplacement du corps.
        var bodyGlobal = body.GlobalPosition;
        if (Engine.GetProcessFrames() - lastPoseFrame > 2 && lastBodyGlobal != Vector3.Zero)
        {
            var flat = bodyGlobal - lastBodyGlobal;
            flat.Y = 0;
            speed = Mathf.Lerp(speed, Mathf.Min(flat.Length() / (float)delta, 12f), 0.25f);
        }
        lastBodyGlobal = bodyGlobal;
        // Événements de balle déduits de l'état visible (hôte et clients) : prise puis lâcher par ce joueur.
        heldBall = null;
        if (playerId >= 0)
        {
            // joueur VR suivi : ses vrais bras font déjà le geste, les clips du corps entier le contrediraient
            bool vrArms = HandsTracked && Engine.GetProcessFrames() - lastPoseFrame <= 10 && IkEnabled;
            foreach (var ball in Balls(GetTree()))
            {
                if (!IsInstanceValid(ball)) continue;
                var cur = (held: ball.IsHeld, owner: ball.OwnerPlayerId, speed: ball.LinearVelocity.Length());
                if (cur.held && cur.owner == playerId) heldBall = ball;
                if (seenBalls.TryGetValue(ball, out var prev))
                {
                    // balle lente = ramassée au sol, balle rapide = attrapée au vol
                    if (!prev.held && cur.held && cur.owner == playerId && !vrArms)
                        PlayAction(prev.speed < 3f ? "Ramasser" : "Attrape", prev.speed < 3f ? 0.4 : 0.5);
                    else if (prev.held && !cur.held && prev.owner == playerId)
                    {
                        StartPunch();
                        if (!vrArms) PlayAction(ball.IsPass ? "Passe" : "Lancer", ball.IsPass ? 0.45 : 0.65);
                    }
                }
                seenBalls[ball] = cur;
            }
            // Main qui tient la balle (VR) : la plus proche de la balle à la prise, ou à l'arrivée d'un avatar qui la voit déjà tenue.
            // Elle change de main quand l'autre main est plus près de 15 cm (position de jeu de la balle, pas celle affichée).
            if (heldBall != shownBall) { shownBall = heldBall; heldLeft = null; }
            if (heldBall != null)
            {
                var at = heldBall.NetPosition;
                float toL = netLeft.DistanceTo(at), toR = netRight.DistanceTo(at);
                if (heldLeft == null) heldLeft = toL < toR;
                else if (heldLeft == true ? toR < toL - 0.15f : toL < toR - 0.15f) heldLeft = !heldLeft;
            }
            // La balle tenue se voit dans la main de l'avatar (UpdateIk place shownHold) : chez un client la marionnette y va, sur
            // l'hôte seuls ses visuels s'y décalent (point de lâcher inchangé). Sauf la balle du joueur local (son point de visée).
            showing = ShowsHeldBall && heldBall != null && heldBall.LocalHoldOverride == null && IkEnabled && ik != null;
            if (showing)
            {
                shownHold ??= new Node3D { Name = "ShownHold", TopLevel = true };
                if (shownHold.GetParent() == null) AddChild(shownHold);
                heldBall!.ShownAt = shownHold;
                heldBall.ShownFor = playerId;
            }
        }
        // Balles supprimées (manche finie, bombe explosée) : on les oublie, sinon chaque avatar les garde en mémoire avec leur traînée.
        if (seenBalls.Count > 0 && Engine.GetProcessFrames() % 30 == 0)
        {
            goneBalls.Clear();
            foreach (var b in seenBalls.Keys) if (!IsInstanceValid(b)) goneBalls.Add(b);
            foreach (var b in goneBalls) seenBalls.Remove(b);
        }
        if (actionLeft <= 0 && climb > 2.2f && (airborne || ik == null || !IkEnabled)) PlayAction("Saut", 0.7);   // pas en se relevant vite
        dash = false;
        UpdateIk((float)delta);
        if (actionLeft > 0) { actionLeft -= delta; return; }
        // Course dès 0,35 m/s (même en chargeant une balle : les jambes courent, l'IK du bras garde l'armé) pour éviter tout patinage.
        string loop = speed > 0.35f ? "Course" : Charging && anim.HasAnimation("Armer") ? "Armer" : "Repos";
        if (anim.CurrentAnimation != loop) anim.Play(loop, 0.12);
        anim.SpeedScale = loop == "Course" ? Mathf.Clamp(speed / 3.8f, 0.55f, 2.1f) : 1f;
    }

    /// <summary>Place l'avatar dans le monde (positions globales : le parent doit être à l'origine, sans rotation).</summary>
    /// <param name="floor">Hauteur du sol sous le joueur (altitude de la pose : terrasse, lift), 0 par défaut.</param>
    public void Pose(Vector3 head, float yaw, Vector3 left, Vector3 right, float floor = 0f)
    {
        if (body != null)
        {
            float dt = (float)GetProcessDeltaTime();
            var flat = new Vector3(head.X - lastHead.X, 0, head.Z - lastHead.Z);
            if (dt > 0 && lastHead != Vector3.Zero)
            {
                speed = Mathf.Lerp(speed, Mathf.Min(flat.Length() / dt, 12f), 0.25f);
                if (flat.Length() / dt > 13f && flat.Length() < 1.5f) dash = true;   // pas une téléportation (réapparition)
                climb = (head.Y - lastHead.Y) / dt;
            }
            lastHead = head;
            lastPoseFrame = Engine.GetProcessFrames();
            netLeft = left;
            netRight = right;
            floorY = floor;
            lastYaw = yaw;
            UpdateBodyYaw(yaw, left, right, head, dt);
            Vector3 flatVel = dt > 1e-4f && lastHead != Vector3.Zero ? flat / dt : Vector3.Zero;
            if (flatVel.LengthSquared() > 144f) flatVel = flatVel.Normalized() * 12f;
            var localVel = new Basis(Vector3.Up, -bodyYaw) * flatVel;
            bool canTilt = speed > 0.45f && !KoPlaying && !airborne && IkEnabled;
            float tRoll = canTilt ? Mathf.Clamp(-localVel.X * 0.018f, -0.09f, 0.09f) : 0f;
            float tPitch = canTilt ? Mathf.Clamp(localVel.Z * 0.012f, -0.06f, 0.06f) : 0f;
            float tiltLerp = dt > 0f ? 1f - Mathf.Exp(-10f * dt) : 1f;
            dynRoll = Mathf.Lerp(dynRoll, tRoll, tiltLerp);
            dynPitch = Mathf.Lerp(dynPitch, tPitch, tiltLerp);
            if (!canTilt)
            {
                if (Mathf.Abs(dynRoll) < 1e-4f) dynRoll = 0f;
                if (Mathf.Abs(dynPitch) < 1e-4f) dynPitch = 0f;
            }
            body.Rotation = new Vector3(dynPitch, bodyYaw, dynRoll);
            if (IkEnabled && ik != null) bodyBase = PlaceFeet(head, dt);
            else
            {
                // pieds au sol même pour un grand joueur (écart de taille), mais le corps suit un vrai saut
                float y = head.Y - headHeight;
                bodyBase = new Vector3(head.X, y < 0.25f ? Mathf.Min(0f, y) : y, head.Z);
            }
            body.Position = bodyBase + (IsInsideTree() ? KickLocal() : Vector3.Zero);
            if (blob != null)
            {
                // reste au sol pendant un saut : plus petite et plus pâle quand le corps monte
                if (head.Y - floorY - headHeight < 0.25f || Mathf.Abs(climb) < 0.5f) blobGround = bodyBase.Y;
                float lift = Mathf.Clamp((bodyBase.Y - blobGround) / 1.5f, 0f, 0.7f);
                blob.Position = new Vector3(head.X, blobGround + 0.015f, head.Z);
                blob.Scale = Vector3.One * (1f - lift);
            }
        }
        Head.Position = head;
        Head.Rotation = new Vector3(0, yaw, 0);
        torso.Position = head - new Vector3(0, 0.5f, 0);
        torso.Rotation = new Vector3(0, yaw, 0);
        LeftHand.Position = left;
        RightHand.Position = right;
    }

    /// <summary>
    /// Pieds du modèle, mis à l'échelle de la taille debout mesurée du joueur (comme VRIK : tête du modèle à hauteur de la vraie
    /// tête, enfant compris). Pieds au sol tant que la tête ne dépasse pas cette taille (un saut soulève le corps) ; une tête plus
    /// basse devient un accroupi (bassin, genoux, buste) sans que le corps passe sous le sol. Au-delà de ce que l'accroupi sait
    /// montrer (chute dans la fosse), le corps suit la tête.
    /// </summary>
    Vector3 PlaceFeet(Vector3 head, float dt)
    {
        float above = head.Y - floorY;
        if (playerId >= 0) MeasureStanding(above, dt);   // menu et podium : personnages à la taille du modèle
        modelScale = Mathf.MoveToward(modelScale, Mathf.Clamp(standing / headHeight, MinScale, MaxScale), dt * 0.5f);
        float rise = above - standing;
        float fall = -rise - CrouchDeadZone;
        float range = MaxCrouchDrop * standing / headHeight;   // descente de tête que l'accroupi du modèle sait montrer
        crouchDrop = fall > 0f ? Mathf.Min(fall, range) * headHeight * modelScale / standing : 0f;
        airborne = rise > 0.04f;
        if (wasAirborneAvatar && !airborne && climb < -0.5f && IkEnabled && !KoPlaying)
            squashPop = Mathf.Clamp(-climb * 0.045f, 0.06f, 0.15f);
        wasAirborneAvatar = airborne;
        squashPop = KoPlaying || !IkEnabled ? 0f : Mathf.MoveToward(squashPop, 0f, dt * 1.1f);
        float sq = squashPop > 0.001f ? Mathf.Sin(squashPop * 18f) * squashPop * 0.6f : 0f;
        body!.Scale = sq != 0f
            ? new Vector3(modelScale * (1f + sq * 0.55f), modelScale * (1f - sq), modelScale * (1f + sq * 0.55f))
            : Vector3.One * modelScale;
        float feet = floorY + (airborne ? rise - 0.04f : fall > range ? range - fall : 0f);
        // Buste penché (valeur lissée de l'IK) : la tête du modèle avance, le corps recule de la moitié pour la garder au-dessus
        // de la vraie tête sans éloigner les mains réseau.
        float back = 0.5f * TorsoLength * modelScale * Mathf.Sin(ik!.Lean);
        return new Vector3(head.X, feet, head.Z) + new Basis(Vector3.Up, bodyYaw) * new Vector3(0, 0, back);
    }

    const float CrouchDeadZone = 0.03f;
    const float MaxCrouchDrop = 0.95f;
    const float TorsoLength = 0.69f;   // du bassin au centre de la tête (rig.py)
    const float MinScale = 0.8f, MaxScale = 1.2f;

    bool KoPlaying => actionLeft > 0 && anim?.CurrentAnimation == "KO";

    /// <summary>Part de la descente prise par le bassin (genoux pliés), plafonnée au squat profond du modèle (mètres à l'échelle 1).</summary>
    static float HipDropFor(float drop) => Mathf.Min(drop * 0.9f, AvatarIk.MaxCrouch);

    /// <summary>Buste penché (radians) : ce que le bassin ne descend pas, plus une légère inclinaison naturelle de l'accroupi.</summary>
    static float LeanFor(float drop)
    {
        float rest = drop - HipDropFor(drop);
        return Mathf.Acos(Mathf.Clamp(1f - rest / TorsoLength, Mathf.Cos(1f), 1f)) + 0.25f * Mathf.Min(drop, 0.5f);
    }

    /// <summary>
    /// Taille debout : hauteur de tête stable 1 s, la plus haute vue (comme LiftController) ; 1,62 m avant la première mesure.
    /// Une mesure plus haute la remplace (joueur qui attendait genoux fléchis ; un saut ne dure jamais 1 s), jusqu'à 2,1 m ;
    /// un changement de sol (lift, terrasse) relance l'attente.
    /// </summary>
    void MeasureStanding(float above, float dt)
    {
        if (Mathf.Abs(above - steadyHead) > 0.03f || floorY != steadyFloor) { steadyHead = above; steadyFloor = floorY; steadyFor = 0; return; }
        steadyFor += dt;
        // Première mesure à 1,25 m au moins : un adulte qui arrive accroupi n'est pas pris pour un enfant debout.
        if (steadyFor < 1.0 || above < (standingMeasured ? 1.1f : 1.25f) || (standingMeasured && above <= standing)) return;
        standing = Mathf.Min(above, 2.1f);
        standingMeasured = true;
        steadyFor = 0;
    }

    /// <summary>
    /// Mains suivies : joueur humain en casque. La salle en ligne sait qui est en VR ; sans salle (partie LAN, test), on suppose
    /// que tout le monde joue comme la machine locale. <see cref="TrackHands"/> force la réponse (tests).
    /// </summary>
    bool HandsTracked => TrackHands ?? (trackable && (Online.OnlineLobby.Instance?.IsVrInZone(playerId) ?? !pcHands));

    /// <summary>
    /// Sans salle (LAN), la seule trace d'un joueur PC est sa paire de mains factices, fixée à la tête (DesktopPlayer.Pose) :
    /// gauche à 0,3 m à gauche et 0,72 m de la tête, droite (point de tenue) à 0,3 m à droite et 0,99 m, et l'angle entre
    /// les deux ne dépend pas du tangage. Les deux à 3 cm de cette place pendant 1 s : joueur PC. Il ne redevient joueur VR
    /// que si sa main gauche s'en écarte de plus de 10 cm pendant 1 s (un coup de souris rapide, interpolé, l'écarte un instant ;
    /// une attrape tend la main droite).
    /// </summary>
    void TrackPcHands(Vector3 head, Vector3 left, Vector3 right, float dt)
    {
        var inv = new Basis(Vector3.Up, lastYaw).Inverse();
        var l = inv * (left - head);
        var r = inv * (right - head);
        float offL = Mathf.Max(Mathf.Abs(l.Length() - PcLeft.Length()), Mathf.Abs(l.X - PcLeft.X));
        float offR = Mathf.Max(Mathf.Abs(r.Length() - PcRight.Length()), Mathf.Abs(r.X - PcRight.X));
        float pair = Mathf.Abs(l.Y * r.Y + l.Z * r.Z - (PcLeft.Y * PcRight.Y + PcLeft.Z * PcRight.Z));
        if (!pcHands)
        {
            pcFor = offL < 0.03f && offR < 0.03f && pair < 0.03f ? pcFor + dt : 0f;
            if (pcFor >= 1f) { pcHands = true; pcFor = 0f; }
        }
        else
        {
            pcFor = offL > 0.1f ? pcFor + dt : 0f;
            if (pcFor >= 1f) { pcHands = false; pcFor = 0f; }
        }
    }

    static readonly Vector3 PcLeft = new(-0.3f, -0.25f, -0.6f), PcRight = new(0.3f, -0.3f, -0.9f);   // DesktopPlayer.Pose et son point de tenue

    /// <summary>
    /// Cap du corps (comme VRIK ou Rec Room) : un joueur VR qui jette un coup d'œil derrière lui tourne la tête, pas les pieds.
    /// Au-delà de 50° le corps est entraîné ; il rattrape le casque en marchant, ou lentement s'il reste tourné. Sans mains
    /// suivies (PC, bots), le corps suit le cap reçu.
    /// </summary>
    void UpdateBodyYaw(float yaw, Vector3 left, Vector3 right, Vector3 head, float dt)
    {
        TrackPcHands(head, left, right, dt);
        bool free = IkEnabled && ik != null && HandsTracked;
        if (!free || !bodyYawSet) { bodyYaw = yaw; bodyYawSet = true; return; }
        float diff = Mathf.Wrap(yaw - bodyYaw, -Mathf.Pi, Mathf.Pi);
        if (Mathf.Abs(diff) > BodyYawLimit) bodyYaw = yaw - Mathf.Sign(diff) * BodyYawLimit;
        diff = Mathf.Wrap(yaw - bodyYaw, -Mathf.Pi, Mathf.Pi);
        turnedFor = Mathf.Abs(diff) > 0.35f ? turnedFor + dt : 0f;
        float rate = speed > 0.6f ? 5f : turnedFor > 1.5f ? 0.8f : 0f;
        bodyYaw = Mathf.Wrap(bodyYaw + Mathf.Clamp(diff, -rate * dt, rate * dt), -Mathf.Pi, Mathf.Pi);
    }

    const float BodyYawLimit = 0.87f;   // 50°

    /// <summary>
    /// Montre la balle tenue dans la main (faux pour l'avatar du joueur PC local : sa balle reste à son point de visée).
    /// </summary>
    public bool ShowsHeldBall { get; set; } = true;

    /// <summary>Bras pilotés par les mains réseau (joueur VR).</summary>
    public bool ArmsTracked => HandsTracked;

    /// <summary>Cap du corps (radians) : celui du casque, à 50° près pour un joueur VR.</summary>
    public float BodyYaw => bodyYaw;

    /// <summary>Échelle du modèle (taille debout mesurée du joueur / 1,62 m, bornée).</summary>
    public float ModelScale => modelScale;

    /// <summary>Force le suivi des mains réseau (null : automatique).</summary>
    public bool? TrackHands { get; set; }

    /// <summary>La zone est tenue par un bot (client : un joueur peut prendre la place d'un bot, ou l'inverse, en cours de partie).</summary>
    public bool IsBot
    {
        set
        {
            bool human = !value && playerId >= 0;
            if (human == trackable) return;
            trackable = human;
            // Autre occupant de la zone : sa taille se mesure de nouveau (un bot a la taille du modèle).
            standing = headHeight;
            standingMeasured = false;
            steadyFor = 0;
            modelScale = 1f;
            pcHands = false;
            pcFor = 0;
        }
    }

    /// <summary>Balles de la scène, lues une fois par image pour tous les avatars.</summary>
    static System.Collections.Generic.List<Gameplay.Ball> Balls(SceneTree tree)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frameBallsAt == frame) return frameBalls;
        frameBallsAt = frame;
        frameBalls.Clear();
        foreach (var n in tree.GetNodesInGroup("balls")) if (n is Gameplay.Ball b) frameBalls.Add(b);
        return frameBalls;
    }

    /// <summary>
    /// Cibles de l'IK à chaque image. Joueur VR : poignets sur ses mains réseau (armé, feinte, parade, main levée), coude qui
    /// s'ouvre quand la main passe au-dessus de l'épaule, buste tourné vers les mains. Sans mains suivies (PC, bots), balle en
    /// main : la main droite tient la balle là où elle est (près de l'oreille pour un bot, qui la tire en arrière pendant l'élan),
    /// l'autre bras en garde ; au lâcher, un coup de bras vers l'avant. L'attrape et le ramassage gardent leur animation.
    /// </summary>
    void UpdateIk(float dt)
    {
        if (ik == null || body == null || anim == null) return;
        bool ko = KoPlaying;
        bool posed = Engine.GetProcessFrames() - lastPoseFrame <= 10;
        bool holding = heldBall != null && IsInstanceValid(heldBall);
        bool windingUp = holding && actionLeft > 0 && anim.CurrentAnimation is "Lancer" or "Passe";
        windup = Mathf.MoveToward(windup, windingUp ? 1f : 0f, dt * (windingUp ? 6f : 10f));
        punchT += dt;
        if (!IkEnabled)
        {
            ik.LeftWeight = ik.RightWeight = ik.Crouch = ik.Lean = ik.Twist = ik.Look = 0f;
            return;
        }
        bool tracked = posed && HandsTracked;
        bool catching = actionLeft > 0 && anim.CurrentAnimation is "Attrape" or "Ramasser" or "Esquive" or RecoilName;
        bool armed = !tracked && holding && !catching;
        bool punching = !tracked && punchT < PunchTime + PunchFade;
        trackBlend = Mathf.MoveToward(trackBlend, tracked && !ko ? 1f : 0f, dt * (ko ? 20f : 8f));
        armedBlend = Mathf.MoveToward(armedBlend, armed && !ko ? 1f : 0f, dt * 12f);

        // Accroupi : suit la tête vite (un baissé d'esquive se voit tout de suite), plus doucement au KO. La tête du modèle est
        // ramenée sur la vraie tête par une petite correction du bassin (boucle sur la pose de l'image précédente).
        float s = modelScale;
        var modelHeadY = bodyBase.Y + headHeight * s - crouchDrop;
        if (posed && !ko && crouchDrop > 0f) headFix = Mathf.Clamp(headFix + (ik.FinalHead.Y + HeadAboveBone * s - modelHeadY) * 6f * dt, -0.08f, 0.25f);
        else headFix = Mathf.MoveToward(headFix, 0f, dt);
        float crouchRate = ko ? 2.5f : 10f, leanRate = ko ? 4f : 12f;
        // Bassin au plus bas (squat profond) : le reste de la correction penche le buste.
        float hipWant = HipDropFor(crouchDrop / s) * s + headFix;
        float over = Mathf.Max(0f, hipWant - AvatarIk.MaxCrouch * s);
        ik.Grounded = !airborne && !ko && bodyBase.Y >= floorY - 0.08f;
        ik.FloorY = floorY;
        ik.Idle = speed < 0.35f;
        float runLean = !airborne && !ko && speed > 0.6f ? Mathf.Clamp(speed / 7.5f, 0f, 1f) * 0.14f : 0f;
        ik.Crouch = Mathf.MoveToward(ik.Crouch, ko || !posed ? 0f : hipWant - over, dt * crouchRate);
        ik.Lean = Mathf.MoveToward(ik.Lean, ko || !posed ? 0f : LeanFor(crouchDrop / s) + over / (TorsoLength * s) + runLean, dt * leanRate);

        var basis = new Basis(Vector3.Up, posed ? bodyYaw : body.GlobalRotation.Y);
        var feet = body.GlobalPosition;
        var headPos = feet + basis * new Vector3(0, headHeight * s - crouchDrop, 0);
        Vector3 Shoulder(Vector3 headAt, float side) => headAt + basis * (new Vector3(0.19f * side, -0.24f, 0f) * s);
        Vector3 Local(Vector3 v) => feet + basis * (v * s - new Vector3(0, crouchDrop, 0));
        // Balle tenue sans mains suivies : dans la main armée (et dans la main animée pendant l'attrape ou le ramassage).
        catchBlend = Mathf.MoveToward(catchBlend, catching && holding && !tracked ? 1f : 0f, dt * 10f);
        var grip = Local(ArmedBall + WindupOffset * windup);
        if (catchBlend > 0f)
        {
            grip = grip.Lerp(ik.FinalWristR + ik.FinalHandDirR * BallGrip * s, catchBlend);
        }
        // Mains réseau relatives à la vraie tête, ramenées à la taille du modèle.
        float k = headHeight * s / standing;
        var modelHead = new Vector3(lastHead.X, modelHeadY, lastHead.Z);
        Vector3 Scaled(Vector3 hand) => modelHead + (hand - lastHead) * k;
        if (shownHold != null) shownHold.GlobalPosition = tracked && trackBlend > 0.5f ? Scaled(heldLeft == true ? netLeft : netRight) : grip;
        // Coup d'œil : la tête tourne par rapport au buste (le corps garde son cap, voir UpdateBodyYaw).
        ik.Look = posed && !ko ? Mathf.Wrap(lastYaw - bodyYaw, -Mathf.Pi, Mathf.Pi) : 0f;

        float twist = 0f;
        if (trackBlend >= Mathf.Max(armedBlend, punching ? 1f : 0f) && trackBlend > 0f)
        {
            Vector3 Wrist(Vector3 hand, float side, out float elbowOut)
            {
                var t = Scaled(hand);
                var shoulder = Shoulder(modelHead, side);
                elbowOut = Mathf.SmoothStep(0f, 0.25f * s, t.Y - shoulder.Y);
                var dir = t - shoulder;
                return dir.LengthSquared() > 1e-4f ? t - dir.Normalized() * WristToGrip * s : t;   // la manette est dans la paume
            }
            ik.LeftTarget = Wrist(netLeft, -1f, out float outL);
            ik.RightTarget = Wrist(netRight, 1f, out float outR);
            ik.LeftElbowOut = outL;
            ik.RightElbowOut = outR;
            // Manette perdue (main à plus de 1,15 m de la tête, ou à l'origine) : ce bras rend la main à l'animation.
            trackL = Mathf.MoveToward(trackL, netLeft.DistanceTo(lastHead) < LostHand ? 1f : 0f, dt * 8f);
            trackR = Mathf.MoveToward(trackR, netRight.DistanceTo(lastHead) < LostHand ? 1f : 0f, dt * 8f);
            ik.LeftWeight = trackBlend * trackL;
            ik.RightWeight = trackBlend * trackR;
            // Buste tourné d'un tiers vers les mains (±35°), comme Echo VR ; rien quand les mains passent derrière la tête.
            var mid = (netLeft + netRight) * 0.5f - lastHead;
            mid.Y = 0;
            var fwd = basis * Vector3.Forward;
            if (mid.Length() > 0.12f && fwd.Dot(mid) > 0.05f) twist = Mathf.Clamp(fwd.SignedAngleTo(mid, Vector3.Up) * 0.33f, -0.6f, 0.6f) * trackBlend;
        }
        else if (punching)
        {
            // Coup de bras au lâcher : de l'armé vers l'avant en 0,16 s, buste qui pivote, puis l'animation reprend la fin du geste.
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Min(punchT / PunchTime, 1f));
            float w = punchT < PunchTime ? 1f : 1f - (punchT - PunchTime) / PunchFade;
            ik.RightTarget = Local(punchFrom.Lerp(PunchEnd, u));
            ik.LeftTarget = Local(GuardWrist.Lerp(new Vector3(-0.24f, 1.08f, -0.05f), u));
            ik.RightElbowOut = 1f - u;
            ik.LeftElbowOut = 0f;
            ik.RightWeight = ik.LeftWeight = Mathf.Max(w, 0f);
            twist = Mathf.Lerp(-WindupTwist, WindupTwist, u) * Mathf.Max(w, 0f);
        }
        else if (armedBlend > 0f)
        {
            // La main droite tient la balle là où elle est (bot : près de l'oreille ; joueur PC : point de visée de DesktopPlayer).
            var shoulder = Shoulder(headPos, 1f);
            // Balle partie (fondu de sortie de l'armé, sans coup de bras) : dernière position tenue.
            if (holding) lastBallAt = showing ? grip : heldBall!.GlobalPosition;   // balle montrée dans la main armée, ou point de visée du joueur local
            var ball = lastBallAt;
            var toBall = ball - shoulder;
            ik.RightTarget = ball - (toBall.LengthSquared() > 1e-4f ? toBall.Normalized() * BallGrip * s : Vector3.Zero);
            ik.RightElbowOut = Mathf.SmoothStep(-0.05f * s, 0.2f * s, ball.Y - shoulder.Y);
            ik.LeftTarget = Local(GuardWrist);   // bras de garde tendu vers la cible
            ik.LeftElbowOut = 0f;
            ik.RightWeight = ik.LeftWeight = armedBlend;
            twist = -WindupTwist * windup * armedBlend;   // élan : épaule lanceuse tirée en arrière
        }
        else ik.LeftWeight = ik.RightWeight = 0f;
        ik.Twist = Mathf.Lerp(ik.Twist, twist, 1f - Mathf.Exp(-14f * dt));
    }

    /// <summary>Lâcher de balle d'un avatar sans mains suivies : coup de bras vers l'avant, depuis la pose d'armé du moment.</summary>
    void StartPunch()
    {
        if (ik == null || !IkEnabled || HandsTracked && Engine.GetProcessFrames() - lastPoseFrame <= 10) return;
        punchT = 0f;
        punchFrom = ArmedWrist + WindupOffset * windup;
    }

    const float WristToGrip = 0.06f;
    const float BallGrip = 0.13f;   // du centre de la balle (rayon 0,15) au poignet
    const float LostHand = 1.15f;
    const float PunchTime = 0.16f, PunchFade = 0.08f;
    const float WindupTwist = 0.3f;
    static readonly Vector3 ArmedWrist = new(0.31f, 1.5f, 0.15f);
    static readonly Vector3 GuardWrist = new(-0.12f, 1.22f, -0.4f);
    static readonly Vector3 PunchEnd = new(0.16f, 1.3f, -0.55f);
    static readonly Vector3 WindupOffset = new(0.05f, 0.1f, 0.28f);   // élan : la balle recule et monte

    /// <summary>Centre de la balle dans la main armée (repère de l'avatar, pieds à l'origine).</summary>
    public static readonly Vector3 ArmedBall = ArmedWrist + new Vector3(0.05f, 0.12f, 0.02f);
}
