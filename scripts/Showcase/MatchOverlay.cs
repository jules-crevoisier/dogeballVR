using Godot;
namespace EvaArene;

public partial class MatchOverlay : Node3D
{
    internal Player Viewer = null!;
    static MatchOverlay? current;
    internal static bool HasLocalView => current != null;
    public static bool BlockShortcuts { get; private set; }
    readonly PauseMenu panel = new() { Name = "MenuPause", Visible = false };
    Label3D toast=null!, warning=null!;
    readonly AimDisplay aim = new() { Name = "Visée" };
    bool paused, down, held, leaving;
    double until;
    static readonly Color Mint=new("64ffdc"), Gold=new("ffbc39");

    Label3D Label(Node3D parent, string text, float x,float y,float size,Color c)
    {
        var label = ArenaUi.Text(parent, text, new(x, y, -1.55f), size, c, true, 110);
        label.OutlineSize = 14;
        label.OutlineRenderPriority = 109;
        label.OutlineModulate = ArenaUi.Ink;
        return label;
    }

    public override void _Ready()
    {
        ProcessMode=ProcessModeEnum.Always;
        current=this;
        AddChild(panel);
        AddChild(aim);
        toast=Label(this,"",0,-.32f,.074f,Mint);
        warning=Label(this,"",0,0,.082f,Gold);
        toast.Visible=warning.Visible=false;
        GameEvents.Caught+=Catch;
        GameEvents.Parried+=Parry;
    }

    public override void _ExitTree()
    {
        GameEvents.Caught-=Catch;
        GameEvents.Parried-=Parry;
        if (current==this) { current=null; BlockShortcuts=false; }
        if (paused) GameClock.Pause(false);
    }

    public static void Message(string text,Color color)
    {
        if(current==null) return;
        current.toast.Text=text;
        current.toast.Modulate=color;
        current.until=GameClock.Now+.68;
    }

    void Catch(Player p,Player? from,Ball b,bool perfect,bool pass)
    {
        if(p==Viewer) Message(pass?"PASSE REÇUE  +1":perfect?"CATCH PARFAIT  +1":"CATCH",Mint);
    }

    void Parry(Player p,Ball b)
    {
        if(p==Viewer) Message("PARADE  ››",Gold);
    }

    public void Toggle()
    {
        if (ShowcaseDirector.Instance?.Menu!=null || leaving) return;
        paused=!paused;
        if (paused) BlockShortcuts = true;
        if (paused && GetViewport().GetCamera3D() is { } camera) panel.Open(camera);
        else panel.Close();
        foreach (var node in GetTree().GetNodesInGroup("BandeauxMatch"))
            if (node is Node3D banner) banner.Visible = !paused;
        GameClock.Pause(paused);
        GetTree().Paused=paused;
        if (!paused && Viewer.Driver is VrDriver d) d.Resume();
    }

    public void Lobby()
    {
        if(!paused || leaving) return;
        Toggle();
        leaving=true;
        Haptics.Unbind();
        PlayArea.Reset();
        GameEvents.ClearAll();
        GetTree().ReloadCurrentScene();
    }

    public override void _Process(double delta)
    {
        if(leaving) return;
        var cam=GetViewport().GetCamera3D();
        if(cam==null) return;
        GlobalTransform=cam.GlobalTransform;
        var rig=VrRig.Current;
        bool menu=Input.IsKeyPressed(Key.P) || rig!=null &&
            (rig.Controllers[0].IsButtonPressed("primary_click") || rig.Controllers[0].IsButtonPressed("menu_button"));
        bool resume=rig!=null && rig.Controllers[1].IsButtonPressed("ax_button");
        bool lobby=Input.IsKeyPressed(Key.L) || rig!=null && rig.Controllers[0].IsButtonPressed("by_button");
        bool help = Input.IsKeyPressed(Key.X) || rig != null && rig.Controllers[0].IsButtonPressed("ax_button");
        int click = paused ? panel.Point(cam, rig) : -1;
        if(menu && !down) Toggle();
        else if(paused && ((!held && lobby && !panel.Help) || click == 2)) { Lobby(); return; }
        else if(paused && ((!held && resume) || click == 0)) Toggle();
        else if(paused && ((!held && help) || click == 1 || click == 3)) panel.SetHelp(!panel.Help);
        down=menu;
        held = resume || lobby || help;
        if (!paused && !held) BlockShortcuts = false;
        warning.Visible=toast.Visible=false;
        aim.Visible = !paused && ShowcaseDirector.Instance?.Menu == null && Viewer.IsHuman &&
            (ShowcaseDirector.Instance?.Tuto != null || MatchDirector.Current?.Phase is MatchPhase.Playing or MatchPhase.Overtime);
        if (aim.Visible) aim.Refresh(Viewer, cam);
        if(paused || ShowcaseDirector.Instance?.Menu!=null) return;
        if(GameClock.Now<until && ShowcaseDirector.Instance?.Tuto == null)
        {
            toast.Visible=true;
            toast.Scale=Vector3.One*(1+.14f*Mathf.Clamp(((float)(until-GameClock.Now)-.54f)/.14f,0,1));
        }
        float nearest=1.5f;
        foreach(var b in Ball.All)
        {
            if(b.State!=BallState.Flying || b.IsPass || b.LastThrower==null || b.LastThrower.Team==Viewer.Team) continue;
            var rel=b.GlobalPosition-Viewer.Torso;
            float time=-rel.Dot(b.Velocity)/Mathf.Max(1,b.Velocity.LengthSquared());
            if(time<0 || time>=nearest || (b.Target!=Viewer && (rel+b.Velocity*time).Length()>1)) continue;
            var local=ToLocal(b.GlobalPosition).Normalized();
            if(local.Z<-.76f) continue;
            nearest=time;
            warning.Visible=true;
            warning.Modulate=time<.42f?new Color("ff5236"):Gold;
            bool behind=local.Z>.65f;
            warning.Text=local.X<0?(behind?"‹‹  DOS":"‹‹  BALLE"):(behind?"DOS  ››":"BALLE  ››");
            warning.Position=new(local.X<0?-.79f:.79f,behind?-.21f:.07f,-1.55f);
        }
    }
}
