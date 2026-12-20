using Godot;

namespace EvaArene;

/// <summary>
/// Colle du casque (intégration) : recalage aux deux gâchettes, pointeur laser des menus (main droite), téléportation volontaire au sol, et montre ancrée au poignet gauche du rig.
/// </summary>
public partial class VrGlue : Node3D
{
    public VrRig Rig = null!;
    public Player Wearer = null!;
    bool aiming, ready;
    MeshInstance3D marker = null!;
    int pointerHand = 1;
    VrPointer? pointer;


    public override void _Ready()
    {
        VrDriver.CalibrationHook = (p, both, head, facing) => Calibration.TryCalibrate(p, both, head, facing);
        pointer = new VrPointer { Name = "Pointeur" };
        AddChild(pointer);
        pointer.Init(Rig.Controllers[1], () => VrDriver.RightTrigger);

        marker = new MeshInstance3D
        {
            Name = "Destination", Visible = false,
            Mesh = new TorusMesh { InnerRadius = .19f, OuterRadius = .225f, Rings = 28, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("27ffd2"),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(marker);
    }

    public static bool Landing(Arena arena, Vector3 head, Vector3 from, Vector3 ray, out Vector3 end)
    {
        end = Vector3.Zero;
        if (ray.Y > -.15f || from.Y <= 0) return false;
        end = from - ray * (from.Y / ray.Y);
        var c = Tuning.C.Salon;
        if (Mathf.Abs(end.X) > c.BoundX || Mathf.Abs(end.Z) > c.BoundZ) return false;
        Vector3 dest = new(end.X, head.Y, end.Z);
        float distance = head.DistanceTo(dest);
        if (distance < .35f || distance > 4f) return false;
        // Interdit aussi de traverser un obstacle bas ou un angle de mur.
        int n = Mathf.CeilToInt(distance / .1f);
        for (int i = 1; i <= n; i++)
            if (arena.ColumnInSolid(head.Lerp(dest, (float)i / n), 0, Tuning.C.Safety.BodyColumnRadius)) return false;
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        int hand = ShowcaseSettings.LeftHanded ? 0 : 1;
        if (pointer != null && hand != pointerHand)
        {
            pointerHand = hand;
            pointer.Init(Rig.Controllers[hand], () => Rig.Hands[hand].TriggerValue >= Tuning.C.Vr.GrabOn);
        }
        if (pointer != null) pointer.Active = MatchDirector.Current == null || MatchDirector.Current.Phase is not (MatchPhase.Playing or MatchPhase.Overtime);
        marker.Visible = false;
        var left = Rig.Controllers[0];
        if (!Main.Salon || !ShowcaseSettings.Blink || !IsInstanceValid(Wearer) || !Wearer.IsHuman ||
            Wearer.Position == PositionState.TrackingLost || !left.GetHasTrackingData() ||
            ShowcaseDirector.Instance?.Menu != null || Arena.Current == null || Wearer.Level != 0)
        {
            aiming = ready = false;
            return;
        }
        bool held = left.IsButtonPressed("ax_button");
        if (!ready) { ready = !held; return; }
        if (!held && !aiming) return;
        bool valid = Landing(Arena.Current, Wearer.HeadPos, left.GlobalPosition, -left.GlobalBasis.Z, out var end);
        if (held && valid)
        {
            marker.GlobalPosition = end + Vector3.Up * .035f;
            marker.Visible = true;
        }
        if (!held && aiming && valid)
        {
            var offset = new Vector3(end.X - Wearer.HeadPos.X, 0, end.Z - Wearer.HeadPos.Z);
            PlayArea.Translate(offset);
            Wearer.Teleport(Wearer.HeadPos + offset);
            Haptics.Sink?.Invoke(0, .22f, .04f);
        }
        aiming = held && valid;
    }
}
