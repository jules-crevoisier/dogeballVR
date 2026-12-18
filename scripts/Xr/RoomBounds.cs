using System.Collections.Generic;
using Godot;

namespace DogeballVR.Xr;

/// <summary>
/// Essai maison : la vraie piÃ¨ce du joueur dans le jeu (<c>--essai-maison</c>).
/// 1. Lit la limite tracÃ©e dans le casque (Guardian en Â« Ã©chelle de la piÃ¨ce Â» : rectangle de l'espace Stage OpenXR).
/// 2. Cale le terrain sur la piÃ¨ce, une fois au dÃ©marrage : le point de dÃ©part (pad du lift, sinon centre de la zone) tombe au centre de la
///    piÃ¨ce, le grand cÃ´tÃ© de la piÃ¨ce suit la largeur du terrain (on esquive de cÃ´tÃ©), et l'on fait face au terrain adverse du cÃ´tÃ© oÃ¹ le
///    joueur regardait au calage. PiÃ¨ce presque carrÃ©e : les quatre orientations sont permises, la plus proche du regard l'emporte.
/// 3. Trace la limite au sol (ligne lumineuse et poteaux aux coins), visible par-dessus tout le dÃ©cor.
/// 4. Passthrough : la tÃªte ou une main trop prÃ¨s du bord, le dÃ©cor disparaÃ®t et l'on voit la vraie piÃ¨ce (camÃ©ras du casque) avec la
///    ligne ; on revient dans le jeu en reculant (hystÃ©rÃ©sis, pas de clignotement). Sans passthrough possible, la ligne passe au rouge.
/// Le Quest 2 ne voit pas les meubles : seule la limite tracÃ©e compte, il faut donc la tracer en contournant les obstacles.
/// Sans rectangle lisible (limite Â« stationnaire Â»), repli sur le recentrage sur la tÃªte (<see cref="HomeTestRecenter"/>).
/// </summary>
public partial class RoomBounds : Node3D
{
    /// <summary>Calque de la ligne : le seul que la camÃ©ra garde en passthrough.</summary>
    public const int Layer = 20;
    const uint LayerBit = 1u << (Layer - 1);

    // Distances au bord (m) : la tÃªte bascule plus tÃ´t que les mains, qui s'approchent du bord Ã  chaque lancer.
    public const float HeadEnter = 0.35f, HeadExit = 0.6f;
    public const float HandEnter = 0.12f, HandExit = 0.3f;

    /// <summary>Point de dÃ©part voulu au centre de la piÃ¨ce, en coordonnÃ©es du monde.</summary>
    public Vector3 Start { get; set; }
    /// <summary>Orientation de la zone (vers le terrain adverse), en degrÃ©s.</summary>
    public float FacingDegrees { get; set; }

    XROrigin3D origin = null!;
    XRCamera3D? camera;
    OpenXRInterface? xr;
    bool focused, fitted, fallback;

    // Rectangle de la piÃ¨ce dans le repÃ¨re de l'origine XR (sol Ã  0).
    Vector3 center, axisX, axisZ;
    float halfX, halfZ;
    bool hasRect;

    readonly List<MeshInstance3D> parts = new();
    StandardMaterial3D lineMat = null!, postMat = null!;

    // Passthrough
    enum Pass { None, BlendMode, Legacy }
    Pass passMode;
    bool passOn;
    uint savedMask;
    Environment? savedEnv;
    bool savedTransparent;
    Environment clearEnv = null!;
    double lastLog = -10;

    static readonly Color LineColor = new(0.2f, 0.9f, 1f);
    static readonly Color WarnColor = new(1f, 0.25f, 0.15f);

    public override void _Ready()
    {
        origin = GetParent<XROrigin3D>();
        camera = origin.GetNodeOrNull<XRCamera3D>("XRCamera3D");
        lineMat = Glow(LineColor, 1f);
        postMat = Glow(LineColor, 0.45f);
        clearEnv = new Environment { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = Colors.White };
        xr = XRServer.FindInterface("OpenXR") as OpenXRInterface;
        if (xr == null) return;
        xr.SessionFocussed += OnFocus;
        xr.PoseRecentered += OnRecentered;
        xr.PlayAreaChanged += OnAreaChanged;
        After(1.0, () => Attempt(false));
        After(5.0, () => Attempt(true));   // aucun focus reÃ§u : on ne reste pas sans calage
    }

    public override void _ExitTree()
    {
        if (xr == null) return;
        xr.SessionFocussed -= OnFocus;
        xr.PoseRecentered -= OnRecentered;
        xr.PlayAreaChanged -= OnAreaChanged;
        if (passOn) SetPassthrough(false);
    }

    void After(double seconds, System.Action action) =>
        GetTree().CreateTimer(seconds).Timeout += () => { if (IsInstanceValid(this) && IsInsideTree()) action(); };

    void OnFocus()
    {
        if (focused) return;
        focused = true;
        After(1.0, () => Attempt(true));
    }

    // La limite est fixÃ©e Ã  la piÃ¨ce : un recentrage ou une nouvelle limite ne dÃ©placent pas le terrain en pleine partie, seule la ligne est retracÃ©e.
    void OnRecentered() { if (fitted && ReadRect()) BuildLine(); }
    void OnAreaChanged(long mode) { if (fitted && ReadRect()) BuildLine(); }

    void Attempt(bool final)
    {
        if (fitted || fallback) return;
        if (ReadRect()) { Fit(); return; }
        if (!final) return;
        fallback = true;
        GD.Print("[PiÃ¨ce] Pas de limite Â« Ã©chelle de la piÃ¨ce Â» lisible : jeu recentrÃ© sur la tÃªte (trace la limite dans le casque pour voir ta piÃ¨ce dans le jeu)");
        origin.AddChild(new HomeTestRecenter { Name = "HomeTestRecenter" });
    }

    /// <summary>Lit le rectangle de la limite (4 coins, repÃ¨re de l'origine XR). Faux si le casque n'en donne pas.</summary>
    bool ReadRect()
    {
        if (xr == null) return false;
        var pts = xr.GetPlayArea();
        if (pts == null || pts.Length < 4) return false;
        var a = Flat(pts[0]); var b = Flat(pts[1]); var c = Flat(pts[2]); var d = Flat(pts[3]);
        float lx = a.DistanceTo(b), lz = b.DistanceTo(c);
        if (lx < 0.5f || lz < 0.5f) return false;
        center = (a + b + c + d) / 4f;
        axisX = (b - a) / lx;
        axisZ = (c - b) / lz;
        halfX = lx / 2f;
        halfZ = lz / 2f;
        hasRect = true;
        return true;
    }

    static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

    /// <summary>Cale le terrain sur la piÃ¨ce (une seule fois) puis trace la ligne et prÃ©pare le passthrough.</summary>
    void Fit()
    {
        fitted = true;
        // Directions possibles pour Â« face au terrain adverse Â» : perpendiculaires au grand cÃ´tÃ© (on esquive le long du grand cÃ´tÃ©).
        var longAxis = halfX >= halfZ ? axisX : axisZ;
        var shortAxis = halfX >= halfZ ? axisZ : axisX;
        bool square = Mathf.Max(halfX, halfZ) / Mathf.Min(halfX, halfZ) < 1.15f;
        var candidates = new List<Vector3> { shortAxis, -shortAxis };
        if (square) { candidates.Add(longAxis); candidates.Add(-longAxis); }
        var gaze = camera != null ? Flat(-camera.Transform.Basis.Z) : Vector3.Forward;
        if (gaze.LengthSquared() < 1e-4f) gaze = Vector3.Forward;
        gaze = gaze.Normalized();
        var forward = candidates[0];
        foreach (var cand in candidates) if (cand.Dot(gaze) > forward.Dot(gaze)) forward = cand;

        // Lacet de l'origine : son Â« forward Â» local (repÃ¨re de la piÃ¨ce) doit pointer vers le terrain adverse dans le monde.
        float yaw = Mathf.DegToRad(FacingDegrees) - Mathf.Atan2(-forward.X, -forward.Z);
        var basis = new Basis(Vector3.Up, yaw);
        var pos = Start - basis * center;
        origin.GlobalTransform = new Transform3D(basis, new Vector3(pos.X, Start.Y, pos.Z));

        passMode = DetectPassthrough();
        BuildLine();
        GD.Print($"[PiÃ¨ce] Limite {halfX * 2:0.0} Ã— {halfZ * 2:0.0} m : dÃ©part au centre, grand cÃ´tÃ© le long du terrain, face au terrain adverse ; passthrough : {PassLabel(passMode)}");
    }

    static string PassLabel(Pass p) => p switch { Pass.BlendMode => "oui", Pass.Legacy => "oui (ancienne API)", _ => "non disponible (la ligne rougit prÃ¨s du bord)" };

    Pass DetectPassthrough()
    {
        if (xr == null) return Pass.None;
        foreach (var m in xr.GetSupportedEnvironmentBlendModes())
            if (m.AsInt32() == (int)XRInterface.EnvironmentBlendModeEnum.AlphaBlend) return Pass.BlendMode;
        if (xr.HasMethod("is_passthrough_supported") && xr.Call("is_passthrough_supported").AsBool()) return Pass.Legacy;
        return Pass.None;
    }

    static StandardMaterial3D Glow(Color color, float alpha) => new()
    {
        AlbedoColor = new Color(color, alpha),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        NoDepthTest = true,   // la limite reste visible Ã  travers le dÃ©cor : c'est la vraie piÃ¨ce qui compte
        RenderPriority = 90,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    void BuildLine()
    {
        foreach (var p in parts) p.QueueFree();
        parts.Clear();
        if (!hasRect) return;
        var corners = new[]
        {
            center - axisX * halfX - axisZ * halfZ, center + axisX * halfX - axisZ * halfZ,
            center + axisX * halfX + axisZ * halfZ, center - axisX * halfX + axisZ * halfZ,
        };
        for (int i = 0; i < 4; i++)
        {
            var a = corners[i]; var b = corners[(i + 1) % 4];
            var dir = b - a;
            var seg = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.01f, dir.Length()) },
                MaterialOverride = lineMat,
                Layers = LayerBit,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            seg.Transform = new Transform3D(Basis.LookingAt(dir.Normalized(), Vector3.Up), (a + b) / 2f + new Vector3(0, 0.02f, 0));
            AddChild(seg);
            parts.Add(seg);
            var post = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = 1.2f, RadialSegments = 8, Rings = 1 },
                MaterialOverride = postMat,
                Layers = LayerBit,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = a + new Vector3(0, 0.6f, 0),
            };
            AddChild(post);
            parts.Add(post);
        }
    }

    /// <summary>Distance signÃ©e au bord (positive dedans), point dans le repÃ¨re de l'origine.</summary>
    float Inside(Vector3 local)
    {
        var d = Flat(local) - center;
        return Mathf.Min(halfX - Mathf.Abs(d.Dot(axisX)), halfZ - Mathf.Abs(d.Dot(axisZ)));
    }

    public override void _Process(double delta)
    {
        if (!fitted || !hasRect || camera == null) return;
        float head = Inside(camera.Position);
        float hand = float.MaxValue;
        foreach (var c in origin.GetChildren())
            if (c is XRController3D ctrl && ctrl.GetIsActive()) hand = Mathf.Min(hand, Inside(ctrl.Position));
        bool near = passOn
            ? head < HeadExit || hand < HandExit
            : head < HeadEnter || hand < HandEnter;
        // Sans passthrough : la ligne rougit Ã  l'approche (pleine intensitÃ© au contact).
        float warn = 1f - Mathf.Clamp((Mathf.Min(head, hand + 0.2f) - 0.05f) / 0.6f, 0f, 1f);
        lineMat.AlbedoColor = new Color(LineColor.Lerp(WarnColor, warn), 1f);
        postMat.AlbedoColor = new Color(LineColor.Lerp(WarnColor, warn), Mathf.Lerp(0.45f, 0.9f, warn));
        if (near != passOn && passMode != Pass.None) SetPassthrough(near);
        double now = Time.GetTicksMsec() / 1000.0;
        if (near && now - lastLog > 3.0)
        {
            lastLog = now;
            GD.Print($"[PiÃ¨ce] PrÃ¨s du bord : tÃªte Ã  {head:0.00} m, main Ã  {Mathf.Min(hand, 99f):0.00} m{(passOn ? ", passthrough" : "")}");
        }
    }

    void SetPassthrough(bool on)
    {
        if (on == passOn || camera == null || xr == null) return;
        passOn = on;
        var vp = GetViewport();
        if (on)
        {
            savedMask = camera.CullMask;
            savedEnv = camera.Environment;
            savedTransparent = vp.TransparentBg;
            camera.CullMask = LayerBit;   // dÃ©cor masquÃ©, seule la ligne reste
            camera.Environment = clearEnv;
            vp.TransparentBg = true;
            if (passMode == Pass.BlendMode) xr.EnvironmentBlendMode = XRInterface.EnvironmentBlendModeEnum.AlphaBlend;
            else xr.Call("start_passthrough");
        }
        else
        {
            if (passMode == Pass.BlendMode) xr.EnvironmentBlendMode = XRInterface.EnvironmentBlendModeEnum.Opaque;
            else xr.Call("stop_passthrough");
            vp.TransparentBg = savedTransparent;
            camera.Environment = savedEnv;
            camera.CullMask = savedMask;
        }
        GD.Print(on ? "[PiÃ¨ce] Bord proche : passthrough (vraie piÃ¨ce)" : "[PiÃ¨ce] Retour dans le jeu");
    }
}
