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
    bool lastX, lastY, lastA;
    int station;
    public static readonly Vector3[] Stations =
    {
        new(-5.9f,0,-2.2f), new(-4.25f,0,1.98f), new(-2.45f,0,.1f),
        new(-.55f,0,-1.15f), new(.55f,0,1.15f), new(2.45f,0,-.1f), new(4.25f,0,-1.98f)
    };

    public static readonly Vector3[] HalleStations =
    {
        new(-5.9f,0,-2.2f), new(-5.85f,0,1.63f), new(-3.23f,0,-2.16f),
        new(-1.84f,0,.91f), new(0,0,-.86f), new(2.48f,0,1.03f), new(4.77f,0,-2.2f)
    };
    public static Vector3[] Route(Arena arena) => arena.Station ? HalleStations : Stations;

    public static int NextStation(Arena arena, int current, int direction, float height)
    {
        var route=Route(arena);
        for (int i=1; i<route.Length; i++)
        {
            int index = (current + direction*i + route.Length) % route.Length;
            var point = route[index] + Vector3.Up * height;
            if (!arena.ColumnInSolid(point, 0, Tuning.C.Safety.BodyColumnRadius)) return index;
        }
        return current;
    }

    void Jump(Vector3 end)
    {
        var offset = new Vector3(end.X - Wearer.HeadPos.X, 0, end.Z - Wearer.HeadPos.Z);
        PlayArea.Translate(offset);
        Wearer.Teleport(Wearer.HeadPos + offset);
        Rig.PlaceOrigin(Wearer.FloorY);
        foreach (var h in Rig.Hands) h.ResetMotion();
        Haptics.Sink?.Invoke(0, .22f, .04f);
    }

    void Shortcuts()
    {
        var l = Rig.Controllers[0]; var r = Rig.Controllers[1];
        bool x = l.IsButtonPressed("ax_button"), y = l.IsButtonPressed("by_button"), a = r.IsButtonPressed("ax_button");
        bool next = x && !lastX, prev = y && !lastY, home = a && !lastA;
        lastX = x; lastY = y; lastA = a;
        var show = ShowcaseDirector.Instance;
        if (MatchOverlay.BlockShortcuts) return;
        if (show == null || show.Menu != null) { station = 0; return; }
        if (show.Tuto != null)
        {
            if (home && show.Tuto.Step != 6 && r.GetHasTrackingData()) show.Tuto.Advance(true);
            else if (prev && l.GetHasTrackingData()) show.Tuto.Retry();
            return;
        }
        if (!ShowcaseSettings.Compact || !Wearer.IsHuman || Arena.Current == null ||
            Wearer.Position == PositionState.TrackingLost || show.Running != GameMode.Vitrine) return;
        if (home && (Wearer.HeldBall != null || Wearer.Driver is VrDriver { PassPressed: true })) return;
        if (home && r.GetHasTrackingData()) station = 0;
        else if ((next || prev) && l.GetHasTrackingData())
            station = NextStation(Arena.Current, station, next ? 1 : -1, Wearer.HeadPos.Y);
        else return;
        var dest = Route(Arena.Current)[station];
        if (RoomClient.Current != null)
        {
            if (Wearer.Slot == 1) dest.Z = -dest.Z;
            if (Wearer.Team == Team.Bleu) dest = -dest;
            if (station == 0) dest = Calibration.MarkOf(Wearer);
            if (Arena.Current.ColumnInSolid(dest, 0, Tuning.C.Safety.BodyColumnRadius)) return;
        }
        Jump(dest);
        MatchOverlay.Message($"POSTE   {station+1:00}",new Color("deff49"));
    }
    MeshInstance3D marker = null!;
    int pointerHand = 1;
    VrPointer? pointer;


    public override void _Ready()
    {
        VrDriver.CalibrationHook = (p, both, head, facing) => Calibration.TryCalibrate(p, both, head, facing);
        AddChild(new PlayTrace { Rig = Rig, Human = Wearer, AutoStart = Main.VrActive });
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
        Shortcuts();
        if (pointer != null) pointer.Active = ShowcaseDirector.Instance?.Menu != null;
        marker.Visible = false;
        var left = Rig.Controllers[0];
        if (!Main.Salon || ShowcaseSettings.Compact || ShowcaseDirector.Instance?.Tuto != null || !IsInstanceValid(Wearer) || !Wearer.IsHuman ||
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
            Jump(end);
        }
        aiming = held && valid;
    }
}
