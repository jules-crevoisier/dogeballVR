using Godot;

namespace EvaArene;

/// <summary>Les cœurs seuls suivent le poignet. Les rappels contextuels restent en bord de vue.</summary>
public partial class WatchHud : Node3D
{
    public Player? Wearer;
    /// <summary>Ancre de poignet du rig VR (VrRig.WristAnchor) : prioritaire sur la main logique quand elle existe.</summary>
    public Node3D? Anchor;
    public Label3D TimeLabel = null!, ScoreLabel = null!, ItemLabel = null!, WalkLabel = null!;
    public readonly MeshInstance3D[] Hearts = new MeshInstance3D[3];
    readonly MeshInstance3D[] backs = new MeshInstance3D[3];
    readonly StandardMaterial3D[] heartMats = new StandardMaterial3D[3];
    MeshInstance3D catchRing = null!;
    ShaderMaterial catchMat = null!;
    Node3D face = null!, cues = null!;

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
        face = new Node3D { Name = "Vies" };
        AddChild(face);
        cues = new Node3D { Name = "Rappels", TopLevel = true };
        AddChild(cues);
        for (int i = 0; i < Hearts.Length; i++)
        {
            heartMats[i] = FxKit.Flat(Dim);
            var position = new Vector3((i - .5f) * .049f, 0, .002f);
            backs[i] = ArenaUi.Plate(face, new(.048f, .048f), position - Vector3.Back * .004f, ArenaUi.Ink, 3);
            Hearts[i] = new MeshInstance3D {
                Mesh = FxKit.Heart(), MaterialOverride = heartMats[i], Scale = Vector3.One * .0185f, Position = position,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            face.AddChild(Hearts[i]);
        }
        catchMat = FxKit.Ring(FxKit.Lime, 1f, 0.5f, 0f, false, false, false);
        catchRing = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(.078f, .078f) }, MaterialOverride = catchMat, Position = new Vector3(0, -.468f, -1.52f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        cues.AddChild(catchRing);
        TimeLabel = Lbl("2:00", Colors.White, new(.58f, .50f, -1.52f));
        ScoreLabel = Lbl("", ArenaUi.Soft, new(.58f, .408f, -1.52f));
        ItemLabel = Lbl("", ArenaUi.Lime, new(.51f, -.451f, -1.52f));
        WalkLabel = Lbl("MARCHE", ArenaUi.Orange, new(0, .281f, -1.52f));
        WalkLabel.Visible = false;
    }

    Label3D Lbl(string text, Color c, Vector3 pos)
    {
        var label = ArenaUi.Text(cues, text, pos, .068f, c, true, 80);
        label.NoDepthTest = true;
        label.OutlineModulate = ArenaUi.Ink;
        label.OutlineSize = 14;
        label.OutlineRenderPriority = 79;
        return label;
    }

    public override void _Process(double delta)
    {
        if (Wearer == null || !IsInstanceValid(Wearer)) { Visible = false; return; }
        var p = Wearer;
        Visible = ShowcaseDirector.Instance?.Menu == null && p.IsHuman;
        face.Visible = p.HandTracked[0];
        cues.GlobalTransform = p.Head;
        cues.Visible = Visible;
        bool playing = MatchDirector.Current?.Phase is MatchPhase.Playing or MatchPhase.Overtime;
        ScoreLabel.Visible = TimeLabel.Visible = playing && ShowcaseDirector.Instance?.Tuto == null;
        catchRing.Visible = !p.GuardOpen && p.CatchReady01 < .99f;


        var h = p.Hands[0];
        var wrist = Anchor ?? (Main.VrActive && p.IsHuman ? VrRig.Current?.WristAnchor : null);
        var pos = wrist != null && wrist.IsInsideTree() ? wrist.GlobalPosition : h.Origin + h.Basis.Y * 0.06f;
        var away = pos - p.HeadPos;
        if (away.LengthSquared() > 0.0001f)
            GlobalTransform = new Transform3D(Basis.LookingAt(away.Normalized(), Vector3.Up), pos);

        int max = Mathf.Clamp(Mathf.Max(p.Hearts, Tuning.C.Match.Hearts), 1, Hearts.Length);
        var tc = p.Team == Team.Orange ? new Color("ff6145") : new Color("29ddff");
        for (int i = 0; i < Hearts.Length; i++)
        {
            backs[i].Visible = Hearts[i].Visible = i < max;
            float x = (i - (max - 1) * .5f) * .049f;
            Hearts[i].Position = new(x, 0, .002f);
            backs[i].Position = new(x, 0, -.002f);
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
            ScoreLabel.Text = $"{mine}   /   {theirs}";
        }
    }
}
