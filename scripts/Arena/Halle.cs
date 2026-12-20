using Godot;
namespace EvaArene;

public static class Halle
{
    public static string Athlete(int slot) => "res://assets/models/halle/"+(slot==0?"impact":"sprint")+".glb";
    public static ShaderMaterial Finish(bool floor=false,Team? team=null)
    {
        var mat=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/halle.gdshader") };
        mat.SetShaderParameter("court",floor);
        if(floor) mat.SetShaderParameter("dalles",GD.Load<Texture2D>("res://assets/models/halle/dalles.png"));
        if(team.HasValue)
        {
            mat.SetShaderParameter("suit",true);
            mat.SetShaderParameter("club",team==Team.Orange ? new Color("ff5b12") : new Color("028bff"));
        }
        return mat;
    }
    public static Node3D Model(Node3D root,string asset,Team? team=null)
    {
        var model=GD.Load<PackedScene>($"res://assets/models/halle/{asset}.glb").Instantiate<Node3D>();
        root.AddChild(model);
        var paint=Finish(asset=="piste",team);
        foreach (MeshInstance3D m in model.FindChildren("*","MeshInstance3D",true,false))
        {
            m.MaterialOverride=paint;
            m.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        }
        return model;
    }
    public static Label3D Mark(Node3D root,string text,Vector3 position,float yaw,float height,Color col)
    {
        var label=new Label3D { Text=text, Position=position, Rotation=new(0,yaw,0), FontSize=128,
             Font=GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf"),
             PixelSize=height/128f, OutlineSize=0, Modulate=col, DoubleSided=false };
        root.AddChild(label);
        return label;
    }
    public static void Lobby(Node3D balcony)
    {
        Model(balcony,"balcon");
        var court=new Node3D { Position=new(0,-2.5f,-13.7f) };
        balcony.AddChild(court);
        Model(court,"piste");
        Model(court,"verriere");
        foreach(int s in new[]{-1,1})
        {
            var a=Model(balcony,s<0?"impact":"sprint",s<0?Team.Orange:Team.Bleu);
            a.Position=new(s*2.24f,.547f,-2.31f);
            a.Rotation=new(0,Mathf.Pi-s*.84f,0);
            a.Scale=Vector3.One*1.14f;
            var sk=(Skeleton3D)a.FindChildren("*","Skeleton3D",true,false)[0];
            void Pose(string name,Vector3 axis,float angle)
            {
                int i=sk.FindBone(name);
                var b=sk.GetBoneGlobalRest(i).Basis;
                sk.SetBonePoseRotation(i,sk.GetBonePoseRotation(i)*new Quaternion(b.Inverse()*axis,angle));
            }
            foreach(int i in new[]{-1,1})
            {
                string side=i<0?"_l":"_r";
                Pose("upperarm"+side,Vector3.Back,.23f*i);
                Pose("lowerarm"+side,Vector3.Right,s==i?.36f:1.55f);
                Pose("thigh"+side,Vector3.Back,.139f*i);
            }
            Pose("Head",Vector3.Up,-s*.11f);
            var ball=Model(a,"flux");
            ball.Position=new(-s*.324f,1.224f,-.335f);
            ball.Scale=Vector3.One*1.06f;
            Shadow(a,1u);
        }
    }

    public static MeshInstance3D Shadow(Node3D root,uint layers)
    {
        var node=new MeshInstance3D { Name="Appui", Mesh=new PlaneMesh { Size=new Vector2(1.06f,.79f) },
            Layers=layers, Position=Vector3.Up*.036f, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/appui.gdshader") } };
        root.AddChild(node);
        return node;
    }

    public static void Build(Arena arena)
    {
        Model(arena,"piste");
        Model(arena,"verriere");
        foreach(var b in arena.Solids)
        {
            if(!b.Id.StartsWith("tour")) continue;
            var center=(b.Min+b.Max)*.5f;
            foreach(int face in new[]{-1,1})
                Mark(arena,center.X<0?"A":"B",new(center.X,1.11f,center.Y+face*.718f),face>0?0:Mathf.Pi,.29f,new Color("d7e8f6"));
        }
        foreach(int s in new[]{-1,1})
        {
            float yaw=-s*Mathf.Pi/2;
            var col=new Color(s<0?"ff752c":"55dfff");
            Mark(arena,s<0?"01":"02",new(10.27f*s,2.77f,0),yaw,1.44f,Colors.White);
            Mark(arena,s<0?"O R A N G E":"B L E U",new(10.26f*s,1.97f,0),yaw,.22f,col);
            foreach(int i in new[]{-1,1})
                Mark(arena,"10",new(9.71f*s,3.54f,i*5.96f),yaw,2.1f,Colors.White);
        }
        Mark(arena,"H A L L E    /    1 0",new(0,3.7f,8.32f),Mathf.Pi,.69f,Colors.White);
    }
}
