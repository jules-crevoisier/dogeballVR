using Godot;

namespace EvaArene;

/// <summary>Les cœurs seuls suivent le poignet. Les rappels contextuels restent en bord de vue.</summary>
public partial class WatchHud : Node3D
{
    public Player? Wearer;
    /// <summary>Ancre de poignet du rig VR (VrRig.WristAnchor) : prioritaire sur la main logique quand elle existe.</summary>
    public Node3D? Anchor;
    public Label3D ItemLabel = null!, WalkLabel = null!;
    public readonly MeshInstance3D[] Hearts = new MeshInstance3D[3];
    readonly ShaderMaterial[] heartMats = new ShaderMaterial[3];
    readonly bool[] filled = new bool[3];
    MeshInstance3D glass=null!;
    ShaderMaterial pane=null!;
    int lastMax;
    MeshInstance3D catchRing = null!;
    ShaderMaterial catchMat = null!;
    Node3D face = null!, cues = null!;
    readonly HeadsetScore result=new(){Name="Scores"};

    /// <summary>Nombre de cœurs pleins affichés.</summary>
    public int HeartsFilled
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Hearts.Length; i++) if (Hearts[i].Visible && filled[i]) n++;
            return n;
        }
    }
    public bool WalkVisible => WalkLabel.Visible;

    public override void _Ready()
    {
        AddToGroup("BandeauxMatch");
        face = new Node3D { Name = "Vies" };
        AddChild(face);
        cues = new Node3D { Name = "Rappels", TopLevel = true };
        AddChild(cues);
        var shader=GD.Load<Shader>("res://shaders/vies.gdshader");
        pane=new ShaderMaterial {Shader=shader, RenderPriority=96};
        pane.SetShaderParameter("glass",true);
        glass=new MeshInstance3D {
            Name="Verre", Mesh=new QuadMesh(), MaterialOverride=pane,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        face.AddChild(glass);
        for (int i = 0; i < Hearts.Length; i++)
        {
            heartMats[i]=new ShaderMaterial {Shader=shader, RenderPriority=97};
            Hearts[i] = new MeshInstance3D {
                Mesh = new QuadMesh { Size=new(.036f,.036f) }, MaterialOverride = heartMats[i],
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            face.AddChild(Hearts[i]);
        }
        catchMat = FxKit.Ring(ArenaUi.Gold, 1f, 0.5f, 0f, false, false, false);
        catchRing = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(.078f, .078f) }, MaterialOverride = catchMat, Position = new Vector3(0, -.298f, -1.52f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        cues.AddChild(catchRing);
        cues.AddChild(result);
        ItemLabel = Lbl("", ArenaUi.Gold, new(.51f, -.451f, -1.52f));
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
        result.Visible = Visible && MatchDirector.Current?.Phase is not (null or MatchPhase.Boot or MatchPhase.Tutorial) &&
                         ShowcaseDirector.Instance?.Tuto==null && !RoomHost.Wanted &&
                         (p.Driver is not PcDriver pc || pc.Camera.Current);
        catchRing.Visible = playing && !p.GuardOpen && p.CatchReady01 < .99f && p.HandsState!=HandsState.Stunned;


        // Même pivot que le gant et l'avant-bras. La verticale ne tourne pas
        // avec la paume et les cœurs restent orientés vers les yeux.
        var pos = Anchor is { } wrist && wrist.IsInsideTree() ? wrist.GlobalPosition :
            GlovePose.TrackedWrist(p.Hands[0],-1).Origin;
        if (!Main.VrActive && Anchor==null && p.Driver is PcDriver) face.Visible=false;
        var away = (pos-p.HeadPos).Normalized();
        float downward=Mathf.Max(0,-away.Y);
        pos+=Vector3.Up*.085f + p.Head.Basis.Y*(.05f*downward*downward);
        away = pos-p.HeadPos;
        if (away.LengthSquared()>.0001f)
        {
            var axis=away.Normalized();
            var up=Mathf.Abs(axis.Y)>.965f ? p.Head.Basis.Y : Vector3.Up;
            if (Mathf.Abs(axis.Dot(up))>.99f) up=Vector3.Forward;
            GlobalTransform = new Transform3D(Basis.LookingAt(axis,up),pos);
        }

        int max = Mathf.Clamp(Mathf.Max(p.Hearts, Tuning.C.Match.Hearts), 1, Hearts.Length);
        // Réduire la projection si le poignet remonte tout près du visage.
        face.Scale=Vector3.One*Mathf.Clamp(away.Length()/.44f,.56f,1.08f);
        if (lastMax!=max)
        {
            lastMax=max;
            float width=.039f*max+.025f;
            glass.Scale=new(width,.058f,1);
            pane.SetShaderParameter("ratio",width/.058f);
            for (int i=0;i<Hearts.Length;i++)
            {
                Hearts[i].Visible=i<max;
                Hearts[i].Position=new((i-(max-1)*.5f)*.039f,0,.001f);
            }
        }
        var tc = p.Team == Team.Orange ? new Color("e69a45") : new Color("3bb2b8");
        for (int i = 0; i < Hearts.Length; i++)
        {
            filled[i]=i<p.Hearts;
            heartMats[i].SetShaderParameter("full",filled[i]);
            heartMats[i].SetShaderParameter("accent",tc);
        }
        catchMat.SetShaderParameter("fill", Mathf.Clamp(p.CatchReady01, 0f, 1f));
        catchMat.SetShaderParameter("color", p.CatchReady01 >= 0.99f ? ArenaUi.Gold : FxKit.ForbiddenGrey);
        ItemLabel.Text = p.WatchItem switch { ItemKind.Bomb => "BOMBE", ItemKind.Shield => "BOUCLIER", _ => "" };
        WalkLabel.Visible = p.RunningCut;

        if (result.Visible && MatchDirector.Current is { } m) result.UpdateScore(m,p);
    }
}
