using Godot;

namespace EvaArene;

// Conserver la plus haute position stable observée avant d'entrer en jeu.
// Un pas de chargement lent ne doit pas compter comme plusieurs mesures.
internal struct StableEyes
{
    float elapsed, mean, start;
    internal readonly float Seconds => elapsed;
    internal float Reference { get; private set; }

    internal bool Observe(float y, float dt, float duration = .45f)
    {
        if (!float.IsFinite(y) || y is <=.70f or >=2.30f)
        {
            elapsed=0;
            return false;
        }
        if (elapsed==0 || Mathf.Abs(y-start)>.05f)
        {
            start=mean=y;
            elapsed=0;
        }
        float weight=Mathf.Clamp(dt,0,.04f);
        if (weight<=0) return false;
        elapsed+=weight;
        mean+=(y-mean)*(weight/elapsed);
        if (elapsed<duration) return false;
        Reference=Mathf.Max(Reference,Mathf.Snapped(mean,.005f));
        return true;
    }
}

/// <summary>
/// Le rig XR du joueur local : XROrigin3D posé sur la carte (PlayArea.LocalToMap, décalé en Y de Player.FloorY chaque image),
/// XRCamera3D, deux XRController3D (pose « aim ») portant chacun une <see cref="VrHand"/>. Sans casque (tests, PC), le rig
/// reste en mode simulé : la caméra et les manettes se placent à la main.
/// </summary>
public partial class VrRig : Node3D
{
    public static VrRig? Current { get; private set; }
    public XROrigin3D Origin = null!;
    public XRCamera3D Camera = null!;
    public readonly XRController3D[] Controllers = new XRController3D[2];
    public readonly VrHand[] Hands = new VrHand[2];
    /// <summary>Point d'accroche de la montre (lot Fx) : enfant de la manette gauche.</summary>
    public Node3D WristAnchor = null!;
    /// <summary>Vrai sans casque : entrées simulées.</summary>
    public bool Simulated;

    public override void _EnterTree()
    {
        Current = this;
        Origin = new XROrigin3D { Name = "XROrigin3D" };
        AddChild(Origin);
        Camera = new XRCamera3D { Name = "XRCamera3D", Current = true };
        Origin.AddChild(Camera);
        Scoreboard.HideFrom(Camera);            // bandeau de score en haut de vue : pas de second tableau au casque
        string[] trackers = { "left_hand", "right_hand" };
        for (int i = 0; i < 2; i++)
        {
            var c = new XRController3D { Name = i == 0 ? "ManetteGauche" : "ManetteDroite", Tracker = trackers[i], Pose = "aim" };
            Origin.AddChild(c);
            Controllers[i] = c;
            var h = new VrHand { Name = "Main", Side = (HandSide)i, Controller = c, Origin = Origin, Simulated = Simulated };
            c.AddChild(h);
            if (!Simulated || Main.OfflineRig && Main.Flags.Contains("capteurs"))
            {
                h.Simulated=false;
                // Dans Godot 4.3 les noms de pose sont grip, aim et palm_pose.
                // Laisser le pointeur sur aim même quand la paume est décalée.
                h.PalmReference=new XRController3D { Name=i==0?"PaumeG":"PaumeD", Tracker=trackers[i], Pose="palm_pose" };
                h.GripReference=new XRController3D { Name=i==0?"PriseG":"PriseD", Tracker=trackers[i], Pose="grip" };
                Origin.AddChild(h.PalmReference);
                Origin.AddChild(h.GripReference);
            }
            Hands[i] = h;
        }
        WristAnchor = new Node3D { Name = "PoignetGauche",
            Position=GlovePose.TrackedWrist(new(Basis.Identity,VrHand.ContactOffset(true)),-1).Origin };
        Hands[0].AddChild(WristAnchor);
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    /// <summary>Transformation tracking → carte : LocalToMap décalée en Y de la hauteur du sol du joueur.</summary>
    public static Transform3D OriginTransform(float floorY)
    {
        var o = PlayArea.LocalToMap;
        o.Origin += new Vector3(0, floorY, 0);
        return o;
    }

    /// <summary>Pose d'un point du repère tracking en repère carte.</summary>
    public static Transform3D ToMap(Transform3D local, float floorY) => OriginTransform(floorY) * local;

    // En Test 2 m, relever une fois tout le repère conserve exactement
    // l'écart main-tête et la flexion réelle, même en changeant d'étage.
    public float TestHeightOffset { get; private set; }
    internal float ReferenceHeight { get; private set; }
    float initialEyes;
    bool configured, autoLift;
    StableEyes upright;
    const float Blink=.14f;
    internal static float HeightOffset(float eyes,bool compact,TestPosture posture)
    {
        if (!compact || !float.IsFinite(eyes) || eyes is <.70f or >2.3f ||
            posture==TestPosture.Standing) return 0f;
        // La transition s'applique à la mesure de départ, jamais à la vue en mouvement.
        float target=posture==TestPosture.Seated ? 1.65f :
            Mathf.Lerp(1.65f,1.48f,Mathf.SmoothStep(1.17f,1.48f,eyes));
        return Mathf.Clamp(target-eyes,0,.92f);
    }

    internal void BeginPlay() => SetStartHeight(HeadLocal.Origin.Y,false);

    internal void SetStartHeight(float eyes,bool stable=true)
    {
        bool valid=float.IsFinite(eyes) && eyes is >.7f and <2.3f;
        configured=valid || !ShowcaseSettings.Compact;
        TestHeightOffset=HeightOffset(eyes,ShowcaseSettings.Compact,ShowcaseSettings.Posture);
        initialEyes=eyes;
        ReferenceHeight=valid && (stable || TestHeightOffset>0)
            ? Mathf.Clamp(eyes+TestHeightOffset,EyeHeight.Min,EyeHeight.Max) : 0f;
        autoLift=TestHeightOffset>0 && ShowcaseSettings.Posture==TestPosture.Auto;
        upright=default;
        PlaceOrigin(0);
        foreach (var h in Hands) h.ResetMotion();
    }

    internal void EnsurePlayHeight(Player p, float dt)
    {
        if (!configured && HeadLocal.Origin.Y>.7f) BeginPlay();
        if (!autoLift) return;
        // Si le joueur se met debout après la connexion, retirer la compensation
        // une seule fois sous le fondu. Un saut ou une flexion ne suffit pas.
        float eyes=HeadLocal.Origin.Y;
        if ((!Simulated && !XrBoot.Focused) || eyes<Mathf.Max(1.48f,initialEyes+.09f) ||
            eyes>EyeHeight.Max || p.GateBusy)
        {
            upright=default;
            return;
        }
        bool fading=upright.Reference>0;
        if (!upright.Observe(eyes,dt,.66f))
        {
            if (fading) upright=default;
            return;
        }
        if (!fading) GameEvents.RaiseFadeRequested(p,Blink);
        if (upright.Seconds<.66f+Blink) return;
        p.Teleport(p.HeadPos-Vector3.Up*TestHeightOffset);
        SetStartHeight(upright.Reference);
    }

    public void PlaceOrigin(float floorY) => Origin.Transform = OriginTransform(floorY+TestHeightOffset);

    /// <summary>Tête en repère tracking (salle) : sert au recalage.</summary>
    public Transform3D HeadLocal => Camera.Transform;
}
