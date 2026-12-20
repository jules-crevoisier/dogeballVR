using Godot;
namespace EvaArene;

public partial class MatchOverlay : Node3D
{
    internal Player Viewer = null!;
    static MatchOverlay? current;
    public static bool BlockShortcuts { get; private set; }
    readonly Node3D panel = new() { Visible=false };
    Label3D toast=null!, warning=null!;
    bool paused, down, held, leaving;
    double until;
    static readonly Color Mint=new("64ffdc"), Gold=new("ffbc39");

    Label3D Label(Node parent, string text, float x,float y,float size,Color c)
    {
        var label=new Label3D { Text=text, Position=new(x,y,-1.55f), FontSize=64, PixelSize=size/64,
            OutlineSize=10, OutlineModulate=new Color("071331"), Modulate=c, NoDepthTest=true, RenderPriority=110 };
        parent.AddChild(label);
        return label;
    }

    public override void _Ready()
    {
        ProcessMode=ProcessModeEnum.Always;
        current=this;
        AddChild(panel);
        var acid=new Color("deff49");
        var glass=VrButton3D.Panel(panel,new Vector2(1.74f,1.1f),new(0,0,-1.57f),acid);
        var face=(ShaderMaterial)glass.MaterialOverride;
        face.Shader=GD.Load<Shader>("res://shaders/pause.gdshader");
        face.SetShaderParameter("accent",acid);
        face.RenderPriority=105;
        Label(panel,"T R O Y E S     /     H A L L E    1 0",0,.43f,.042f,acid);
        var pause=Label(panel,"PAUSE",0,.294f,.129f,Colors.White);
        pause.Font=GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf");
        Label(panel,Main.VrActive?"A    REPRENDRE":"P    REPRENDRE",-.4f,.085f,.073f,acid);
        Label(panel,Main.VrActive?"Y    LOBBY":"L    LOBBY",.4f,.085f,.073f,Gold);
        Label(panel,"CATCH    •    Serre la poignée au contact et garde la balle",0,-.074f,.047f,Colors.White);
        Label(panel,"PARADE    •    Frappe vers la balle, main ouverte",0,-.17f,.047f,Gold);
        Label(panel,"PASSE    •    Clique le stick droit pour viser ton équipier",0,-.266f,.047f,Mint);
        Label(panel,"TRANSFERT    •    Rapproche les mains, serre la main libre",0,-.362f,.047f,Colors.White);
        Label(panel,"EFFET    •    Incline le stick droit au lancer sur cible",0,-.453f,.044f,Mint);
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
        panel.Visible=paused;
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
        if(menu && !down) Toggle();
        else if(paused && !held && lobby) { Lobby(); return; }
        else if(paused && !held && resume) { BlockShortcuts=true; Toggle(); }
        down=menu;
        held=resume||lobby;
        if(!held) BlockShortcuts=false;
        warning.Visible=toast.Visible=false;
        if(paused || ShowcaseDirector.Instance?.Menu!=null) return;
        if(GameClock.Now<until)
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
