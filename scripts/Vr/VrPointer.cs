using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Pointeur laser : rayon fin depuis un nœud d'origine (main droite VR) ou depuis la souris (mode PC).
/// Survole (Hover) et presse (Press, sur front montant de la gâchette) les Area3D de la couche 64 qui implémentent <see cref="IVrPressable"/>.
/// </summary>
public partial class VrPointer : Node3D
{
    public const uint PressLayer = 64;

    Node3D? _origin;
    Camera3D? _cam;
    Func<bool>? _trigger;
    bool _prevTrigger;
    IVrPressable? _hover;
    MeshInstance3D? _beam, _cursor, _centre;

    /// <summary>Élément survolé (null si aucun).</summary>
    public IVrPressable? Hovered => _hover;
    /// <summary>Le rayon est affiché seulement quand il est actif.</summary>
    public bool Active = true;

    /// <summary>Mode VR : rayon le long de −Z de <paramref name="origin"/>, gâchette fournie par l'appelant.</summary>
    public void Init(Node3D origin, Func<bool> trigger) { _origin = origin; _cam = null; _trigger = trigger; MakeBeam(); }

    /// <summary>Mode PC : rayon caméra → curseur (centre de l'écran si la souris est capturée), clic gauche.</summary>
    public void InitMouse(Camera3D cam, Func<bool>? trigger = null)
    {
        _cam = cam; _origin = null;
        _trigger = trigger ?? (() => Input.IsMouseButtonPressed(MouseButton.Left));
        MakeBeam();
    }

    void MakeBeam()
    {
        if (_beam != null) return;
        _beam = new MeshInstance3D
        {
            Name = "Rayon", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh { TopRadius = .00135f, BottomRadius = .0022f, Height = 1f, RadialSegments = 6, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ArenaUi.Gold },
            Visible = false,
        };
        AddChild(_beam);
        _cursor = new MeshInstance3D
        {
            Name = "Point", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = .013f, Height = .026f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ArenaUi.Ink },
            Visible = false
        };
        AddChild(_cursor);
        _centre = new MeshInstance3D
        {
            Name="Centre",CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius=.0087f, Height=.0174f, RadialSegments=12, Rings=6 },
            MaterialOverride = new StandardMaterial3D { ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor=Colors.White },
        };
        _cursor.AddChild(_centre);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Active) { SetHover(null); ShowBeam(false, default, default); return; }
        Vector3 from, dir;
        if (_origin != null && GodotObject.IsInstanceValid(_origin) && _origin.IsInsideTree())
        {
            from = _origin.GlobalPosition; dir = -_origin.GlobalTransform.Basis.Z;
        }
        else if (_cam != null && GodotObject.IsInstanceValid(_cam) && _cam.IsInsideTree())
        {
            var vp = _cam.GetViewport();
            var pos = Input.MouseMode == Input.MouseModeEnum.Captured ? vp.GetVisibleRect().Size / 2 : vp.GetMousePosition();
            from = _cam.ProjectRayOrigin(pos); dir = _cam.ProjectRayNormal(pos);
        }
        else return;
        Update(from, dir, _trigger != null && _trigger());
    }

    /// <summary>Un pas de pointage (public pour les tests) : lance le rayon, gère survol et front montant de la gâchette.</summary>
    public void Update(Vector3 from, Vector3 dir, bool trigger)
    {
        float range = Tuning.C.Pc.PointerRange;
        var q = PhysicsRayQueryParameters3D.Create(from, from + dir.Normalized() * range, PressLayer);
        q.CollideWithAreas = true; q.CollideWithBodies = false;
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        IVrPressable? target = null;
        float len = range;
        if (hit.Count > 0)
        {
            target = hit["collider"].AsGodotObject() as IVrPressable;
            len = from.DistanceTo(hit["position"].AsVector3());
        }
        SetHover(target);
        if (trigger && !_prevTrigger) target?.Press();
        _prevTrigger = trigger;
        ShowBeam(true, from, from + dir.Normalized() * len);
    }

    void SetHover(IVrPressable? t)
    {
        if (ReferenceEquals(t, _hover)) return;
        if (_hover is GodotObject o && GodotObject.IsInstanceValid(o)) _hover.Hover(false);
        _hover = t;
        _hover?.Hover(true);
    }

    void ShowBeam(bool on, Vector3 a, Vector3 b)
    {
        if (_beam == null) return;
        on &= _cam == null;
        _beam.Visible = on;
        if (_cursor != null)
        {
            _cursor.Visible = on && _hover != null;
            if (_cursor.Visible)
            {
                _cursor.GlobalPosition = b;
                var eye=GetViewport().GetCamera3D();
                if (_centre!=null) _centre.GlobalPosition=b+((eye?.GlobalPosition??a)-b).Normalized()*.011f;
            }
        }
        if (!on || !_beam.IsInsideTree()) return;
        float l = Mathf.Max(a.DistanceTo(b), 0.01f);
        var dir = (b - a) / l;
        var up = Mathf.Abs(dir.Y) > 0.99f ? Vector3.Right : Vector3.Up;
        var basis = Basis.LookingAt(dir, up) * new Basis(Vector3.Right, Mathf.Pi / 2f); // le cylindre est orienté selon Y
        _beam.GlobalTransform = new Transform3D(basis * Basis.FromScale(new Vector3(1, l, 1)), (a + b) / 2f);
    }
}
