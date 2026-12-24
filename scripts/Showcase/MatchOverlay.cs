using Godot;
namespace EvaArene;

public partial class MatchOverlay : Node3D
{
    internal Player? Viewer;
    static MatchOverlay? current;
    internal static bool HasLocalView => current?.Viewer != null;
    public static bool BlockShortcuts { get; private set; }
    readonly PauseMenu panel = new() { Name = "MenuPause", Visible = false };
    Node3D toast=null!, warning=null!;
    Label3D notice=null!, incoming=null!;
    MeshInstance3D mark=null!;
    readonly AimDisplay aim = new() { Name = "Visée" };
    readonly GloveContact contact = new() { Name = "Contact" };
    HitMarker impact=null!;
    bool paused, down, held, leaving;
    double until;
    static readonly Color Mint=new("92edff"), Gold=ArenaUi.Gold;

    // Un seul bref retour visuel par action, hors de la zone de visée.
    Node3D Cue(float width,float height,out Label3D label)
    {
        var root=new Node3D();
        AddChild(root);
        ArenaUi.Plate(root,new(width,.123f),new(0,0,-.008f),ArenaUi.Milk,12,107);
        label=ArenaUi.Caption(root,"",0,0,height,ArenaUi.Carbon,true,order:110);
        return root;
    }

    public override void _Ready()
    {
        ProcessMode=ProcessModeEnum.Always;
        current=this;
        AddChild(panel);
        AddChild(aim);
        AddChild(contact);
        impact=new HitMarker(this);
        GameEvents.Hit+=ConfirmHit;
        toast=Cue(.595f,.054f,out notice);
        toast.Position=new(0,-.386f,-1.55f);
        warning=Cue(.44f,.055f,out incoming);
        mark=ArenaUi.Plate(warning,new(.03f,.085f),Vector3.Zero,ArenaUi.Amber,1,109);
        toast.Visible=warning.Visible=false;
        GameEvents.Caught+=Catch;
        GameEvents.Parried+=Parry;
    }

    public override void _ExitTree()
    {
        GameEvents.Hit-=ConfirmHit;
        GameEvents.Caught-=Catch;
        GameEvents.Parried-=Parry;
        if (current==this) { current=null; BlockShortcuts=false; }
        if (paused) GameClock.Pause(false);
    }

    void ConfirmHit(Player victim,Player? shooter,Ball ball,Vector3 at)
        => impact.Confirm(Viewer,victim,shooter,at);

    /// <summary>Message court au casque, affiché <paramref name="seconds"/> s.</summary>
    public static void Message(string text,Color color,double seconds=.68)
    {
        if(current==null) return;
        string normal=text switch {
            "PASSE  ››"=>"Passe", "PASSE REÇUE  +1"=>"Passe  ·  Charge +1",
            "CATCH PARFAIT  +1"=>"Charge +1","CATCH"=>"Attrapé","PARADE"=>"Parade",
            "PASSE IMPOSSIBLE"=>"Passe impossible","TIR BLOQUÉ"=>"Tir bloqué",
            "PARTENAIRE INDISPONIBLE"=>"Partenaire indisponible",
            _=>text.Length>1?text[..1]+text[1..].ToLowerInvariant():text
        };
        current.notice.Text=normal;
        current.notice.Modulate=color==ArenaUi.Orange ? new Color("864816") : ArenaUi.DeepTeal;
        ArenaUi.Fit(current.notice,.535f,.055f);
        current.until=GameClock.Now+seconds;
    }

    void Catch(Player p,Player? from,Ball b,bool perfect,bool pass)
    {
        if(p!=Viewer)return;
        contact.ShowAt(b,false,perfect);
        Message(pass?"PASSE REÇUE  +1":perfect?"CATCH PARFAIT  +1":"CATCH",Mint);
    }

    void Parry(Player p,Ball b)
    {
        if(p!=Viewer)return;
        contact.ShowAt(b,true);
        Message("PARADE",Gold);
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
        if (!paused && Viewer?.Driver is VrDriver d) d.Resume();
    }

    public void Lobby()
    {
        if(!paused || leaving) return;
        Toggle();
        leaving=true;
        Main.Instance?.BackToLobby();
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
        impact.Draw(cam,!paused && Viewer!=null && ShowcaseDirector.Instance?.Menu==null);
        if (Viewer==null)
        {
            // Le seul contrôle partagé avec le jeu est la pause et son menu.
            aim.Visible=false;
            contact.Draw(cam,false);
            return;
        }
        aim.Visible = !paused && ShowcaseDirector.Instance?.Menu == null && Viewer.IsHuman &&
            (ShowcaseDirector.Instance?.Tuto != null || MatchDirector.Current?.Phase is MatchPhase.Playing or MatchPhase.Overtime);
        contact.Draw(cam,aim.Visible);
        if (aim.Visible) aim.Refresh(Viewer, cam);
        if(paused || ShowcaseDirector.Instance?.Menu!=null) return;
        if(GameClock.Now<until && ShowcaseDirector.Instance?.Tuto == null && !BasketHoops.Aim(Viewer,out _))
        {
            toast.Visible=true;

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
            int sign=local.X<0?-1:1;
            bool behind=local.Z>.65f;
            string message=behind?"Derrière":"Balle";
            incoming.Text=sign<0?"‹   "+message:message+"   ›";
            incoming.Modulate=time<.42f?new Color("923800"):ArenaUi.Carbon;
            mark.Position=new(.186f*sign,0,0);
            warning.Position=new(.832f*sign,behind?-.21f:.07f,-1.55f);
        }
    }
}
