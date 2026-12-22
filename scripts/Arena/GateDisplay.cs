using Godot;
namespace EvaArene;

/// <summary>Chaque cercle est posé sur le disque modélisé. La bande qui
/// se remplit correspond au temps réellement passé dans le téléporteur.</summary>
public partial class GateDisplay : Node3D
{
    internal MapLayout.BalconyT Deck=null!;
    readonly ShaderMaterial[] paint=new ShaderMaterial[2];
    double ping=-1000;
    public override void _Ready()
    {
        float s=Deck.Pad.X<0?1:-1;
        float yaw=s>0?Mathf.Pi:0;
        var ivory=new Color("ffdb88");
        Halle.Mark(this,"TRIBUNE",new(Deck.Pad.X,2.218f,1.239f*s),yaw,.151f,ivory);
        Halle.Mark(this,"TRIBUNE",new(-5.501f*s,2.218f,2.565f*s),-s*Mathf.Pi/2,.151f,ivory);
        Halle.Mark(this,"TERRAIN",new(Deck.Pad.X,Deck.Height+.523f,3.628f*s),yaw,.145f,ivory);
        var mesh=new CylinderMesh { TopRadius=.556f,BottomRadius=.657f,Height=1.89f,
            RadialSegments=40,Rings=1,CapTop=false,CapBottom=false };
        var shader=GD.Load<Shader>("res://shaders/portail.gdshader");
        for (int i=0;i<2;i++)
        {
            paint[i]=new ShaderMaterial { Shader=shader };
            paint[i].SetShaderParameter("down",i>0);
            paint[i].SetShaderParameter("soft",Tuning.C.Feel.ReduceFlashes);
            AddChild(new MeshInstance3D {
                Name=i==0?"Monter":"Descendre", Mesh=mesh, MaterialOverride=paint[i],
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                Position=Deck.Pad+Vector3.Up*(1.025f+Deck.Height*i)
            });
        }
        GameEvents.LevelChanged+=OnLevel;
    }
    public override void _ExitTree()=>GameEvents.LevelChanged-=OnLevel;
    void OnLevel(Player p,int level)
    {
        if (Deck.PadDistance(p.HeadPos)>.77f) return;
        ping=GameClock.Now;
        if (p.IsHuman && !RoomHost.Wanted)
            MatchOverlay.Message(level>0?"TRIBUNE":"TERRAIN",ArenaUi.Gold);
    }

    public override void _Process(double delta)
    {
        if(!IsVisibleInTree()) return;
        float lower=0,upper=0;
        bool busy=false;
        foreach(var p in Player.All)
        {
            if (Deck.PadDistance(p.HeadPos)>.74f) continue;
            if(p.Level==0) lower=Mathf.Max(lower,p.GateCharge);
            else upper=Mathf.Max(upper,p.GateCharge);
            busy|=p.GateBusy;
        }
        for(int i=0;i<2;i++)
        {
            paint[i].SetShaderParameter("charge",i==0?lower:upper);
            paint[i].SetShaderParameter("busy",busy);
            paint[i].SetShaderParameter("clock",(float)(GameClock.Now%100));
            paint[i].SetShaderParameter("pulse",Mathf.Clamp(1f-(float)(GameClock.Now-ping)/.45f,0f,1f));
        }
    }
}
