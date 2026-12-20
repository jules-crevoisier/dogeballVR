using Godot;

namespace EvaArene;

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
        string[] trackers = { "left_hand", "right_hand" };
        for (int i = 0; i < 2; i++)
        {
            var c = new XRController3D { Name = i == 0 ? "ManetteGauche" : "ManetteDroite", Tracker = trackers[i], Pose = "aim" };
            Origin.AddChild(c);
            Controllers[i] = c;
            var h = new VrHand { Name = "Main", Side = (HandSide)i, Controller = c, Origin = Origin, Simulated = Simulated };
            c.AddChild(h);
            Hands[i] = h;
        }
        WristAnchor = new Node3D { Name = "PoignetGauche", Position = new Vector3(0.0f, 0.03f, 0.1f) };
        Controllers[0].AddChild(WristAnchor);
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

    /// <summary>Pose l'origine XR sur la carte (chaque image, avant de lire les poses).</summary>
    public void PlaceOrigin(float floorY) => Origin.Transform = OriginTransform(floorY);

    /// <summary>Tête en repère tracking (salle) : sert au recalage.</summary>
    public Transform3D HeadLocal => Camera.Transform;
}
