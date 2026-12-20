using Godot;

namespace EvaArene;

/// <summary>
/// Montre au poignet gauche (GDD § UI) : cœurs, anneau de fenêtre d'attrape (<see cref="Player.CatchReady01"/>), objet en attente,
/// chrono de manche, score en manches, et « On marche ! » quand la course est coupée. Suit <c>Wearer.Hands[0]</c>, tournée vers la tête.
/// Lit seulement l'état public du joueur et du match.
/// </summary>
public partial class WatchHud : Node3D
{
    public Player? Wearer;
    /// <summary>Ancre de poignet du rig VR (VrRig.WristAnchor) : prioritaire sur la main logique quand elle existe.</summary>
    public Node3D? Anchor;
    public Label3D TimeLabel = null!, ScoreLabel = null!, ItemLabel = null!, WalkLabel = null!;
    public readonly MeshInstance3D[] Hearts = new MeshInstance3D[3];
    readonly StandardMaterial3D[] heartMats = new StandardMaterial3D[3];
    MeshInstance3D catchRing = null!;
    ShaderMaterial catchMat = null!;
    Node3D face = null!;

    /// <summary>Nombre de cœurs pleins affichés.</summary>
    public int HeartsFilled
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Hearts.Length; i++) if (Hearts[i].Visible && heartMats[i].AlbedoColor.A > 0.9f && heartMats[i].AlbedoColor != Dim) n++;
            return n;
        }
    }
    public bool WalkVisible => WalkLabel.Visible;
    static readonly Color Dim = new Color(0.25f, 0.26f, 0.3f, 1f);

    public override void _Ready()
    {
        face = new Node3D { Name = "Face", Scale = Vector3.One * 1.5f };   // montre plus grosse (lisibilité)
        AddChild(face);
        face.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.118f, 0.082f) }, Position = new Vector3(0, 0, -0.001f), MaterialOverride = FxKit.Flat(FxKit.Lime), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var panel = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.11f, 0.075f) }, MaterialOverride = FxKit.Flat(new Color(0.01f, 0.01f, 0.02f, 1f), false), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        face.AddChild(panel);
        for (int i = 0; i < Hearts.Length; i++)
        {
            heartMats[i] = FxKit.Flat(Dim);
            Hearts[i] = new MeshInstance3D { Mesh = FxKit.Heart(), MaterialOverride = heartMats[i], Scale = Vector3.One * 0.0085f, Position = new Vector3(-0.036f + i * 0.02f, 0.024f, 0.002f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            face.AddChild(Hearts[i]);
        }
        catchMat = FxKit.Ring(FxKit.Lime, 1f, 0.5f, 0f, false, false, false);
        catchRing = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.034f, 0.034f) }, MaterialOverride = catchMat, Position = new Vector3(0.037f, 0.01f, 0.003f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        face.AddChild(catchRing);
        TimeLabel = Lbl("2:00", FxKit.Lime, 0.0005f, new Vector3(-0.012f, 0.003f, 0.004f));
        ScoreLabel = Lbl("0 - 0", FxKit.Neutral, 0.0004f, new Vector3(-0.012f, -0.023f, 0.004f));
        ItemLabel = Lbl("", FxKit.Neutral, 0.00032f, new Vector3(0.037f, -0.025f, 0.004f));
        WalkLabel = Lbl("On marche !", FxKit.Lime, 0.0005f, new Vector3(0, 0.058f, 0.004f));
        WalkLabel.Visible = false;
    }

    Label3D Lbl(string text, Color c, float px, Vector3 pos)
    {
        var l = FxKit.MakeLabel(text, c, 64, px * 1.15f, 16);
        l.Position = pos;
        face.AddChild(l);
        return l;
    }

    public override void _Process(double delta)
    {
        if (Wearer == null || !IsInstanceValid(Wearer)) { Visible = false; return; }
        var p = Wearer;
        Visible = p.HandTracked[0];

        var h = p.Hands[0];
        var wrist = Anchor ?? (Main.VrActive && p.IsHuman ? VrRig.Current?.WristAnchor : null);
        var pos = wrist != null && wrist.IsInsideTree() ? wrist.GlobalPosition : h.Origin + h.Basis.Y * 0.06f;
        var away = pos - p.HeadPos;
        if (away.LengthSquared() > 0.0001f)
            GlobalTransform = new Transform3D(Basis.LookingAt(away.Normalized(), Vector3.Up), pos);

        int max = Mathf.Clamp(Mathf.Max(p.Hearts, Tuning.C.Match.Hearts), 1, Hearts.Length);
        var tc = TeamColors.Of(p.Team);
        for (int i = 0; i < Hearts.Length; i++)
        {
            Hearts[i].Visible = i < max;
            heartMats[i].AlbedoColor = i < p.Hearts ? tc : Dim;
        }
        catchMat.SetShaderParameter("fill", Mathf.Clamp(p.CatchReady01, 0f, 1f));
        catchMat.SetShaderParameter("color", p.CatchReady01 >= 0.99f ? FxKit.Lime : FxKit.ForbiddenGrey);
        ItemLabel.Text = p.WatchItem switch { ItemKind.Bomb => "BOMBE", ItemKind.Shield => "BOUCLIER", _ => "" };
        WalkLabel.Visible = p.RunningCut;

        var m = MatchDirector.Current;
        if (m != null)
        {
            TimeLabel.Text = Scoreboard.Clock(m.RoundTimeLeft);
            int mine = m.RoundsWon[(int)p.Team], theirs = m.RoundsWon[(int)TeamColors.Other(p.Team)];
            ScoreLabel.Text = $"{mine} - {theirs}";
        }
    }
}
