using Godot;

namespace EvaArene;

/// <summary>Coques issues de Blender. Les mouvements internes sont calculés
/// sur le GPU à partir des pivots et des vitesses conservés par jeu_balles.py.</summary>
internal partial class StudioBall : MeshInstance3D
{
    static readonly string[] Names={"Core","Kinetic","Plasma"};
    static readonly Mesh?[] Models=new Mesh?[3], Fields=new Mesh?[3];
    static readonly StringName Motion="motion_state";
    static readonly Color[] ColorsByModel={new("ff5948"),new("359cff"),new("28ecd9")};
    static readonly Basis[] Front={
        Basis.FromEuler(new(-.12f,.29f,-.21f)),
        new(Vector3.Up,.71f),
        new Basis(Vector3.Back,.489f)*Basis.FromEuler(new(-.47f,-.59f,0))
    };
    byte variant;
    float phase, power, impulse;
    float size;
    bool near, mobile;
    MeshInstance3D field=null!;
    internal float Phase=>phase;
    internal bool Charging=>field.Visible;
    internal Color Accent=>ColorsByModel[variant];

    static Mesh Model(byte id)
    {
        if (Models[id] is { } cached) return cached;
        var root=GD.Load<PackedScene>($"res://assets/studio/Balles/{Names[id]}.glb").Instantiate<Node3D>();
        var original=(MeshInstance3D)root.FindChildren("*","MeshInstance3D",true,false)[0];
        var model=(Mesh)original.Mesh.Duplicate();
        root.Free();
        var shader=GD.Load<Shader>("res://shaders/balles_studio.gdshader");
        for (int i=0;i<model.GetSurfaceCount();i++)
        {
            var src=(StandardMaterial3D)model.SurfaceGetMaterial(i);
            // Conserver le verre fumé de la lentille. Les coques opaques
            // réutilisent les textures Blender, y compris sur le rendu mobile.
            if (src.Transparency!=BaseMaterial3D.TransparencyEnum.Disabled) continue;
            var mat=new ShaderMaterial { Shader=shader };
            mat.SetShaderParameter("family",(int)id);
            mat.SetShaderParameter("paint",src.AlbedoColor);
            mat.SetShaderParameter("lift",Tuning.C.Feel.BallLift);
            mat.SetShaderParameter("halo",new Color(Tuning.C.Feel.BallRimColor));
            mat.SetShaderParameter("halo_power",Tuning.C.Feel.BallRim);
            mat.SetShaderParameter("finish",new Vector3(src.Metallic,src.Roughness,src.NormalEnabled ? src.NormalScale : 0f));
            if (src.AlbedoTexture!=null) mat.SetShaderParameter("rubber",src.AlbedoTexture);
            if (src.NormalTexture!=null) mat.SetShaderParameter("grain",src.NormalTexture);
            if (src.EmissionEnabled)
            {
                mat.SetShaderParameter("light_color",src.Emission);
                mat.SetShaderParameter("intensity",src.EmissionEnergyMultiplier);
                if (src.EmissionTexture!=null) mat.SetShaderParameter("polar",src.EmissionTexture);
                mat.SetShaderParameter("core",src.ResourceName.StartsWith("Noyau"));
            }
            model.SurfaceSetMaterial(i,mat);
        }
        return Models[id]=model;
    }

    internal static StudioBall Mount(Node3D root, float radius,byte id)
    {
        float s=radius/.12f;
        var shell=new StudioBall {
            mobile=Halle.Mobile, Name=Names[id], Mesh=Model(id), variant=id, size=s, Basis=Front[id].Scaled(Vector3.One*s),
            CastShadow=ShadowCastingSetting.Off, ExtraCullMargin=.02f
        };
        root.AddChild(shell);
        shell.field=new MeshInstance3D {
            Name="Induction", Visible=false, Mesh=Fields[id]??=Orbit(id),
            CastShadow=ShadowCastingSetting.Off, ExtraCullMargin=.035f
        };
        shell.AddChild(shell.field);
        return shell;
    }

    internal void Kick()=>impulse=1f;
    internal void Preview(float charge,float dt,float flight=0)
    {
        bool soft=Tuning.C.Feel.ReduceFlashes;
        impulse=Mathf.MoveToward(impulse,0,dt*4.8f);
        float desired=Mathf.Clamp(Mathf.Max(charge,flight*.88f),0,1);
        power=Mathf.MoveToward(power,desired,dt*(desired>power?8f:4.7f));
        phase+=dt*(.52f+power*(soft?2.3f:5.8f)+flight*2.7f);
        var state=new Vector4(phase,power,soft?0:impulse,flight);
        SetInstanceShaderParameter(Motion,state);
        field.Visible=power>.035f;
        if (field.Visible)
            field.SetInstanceShaderParameter(Motion,new Vector4(phase,power*(soft?.32f:1f),state.Z,flight));
    }

    internal void Display(Ball ball,Player? holder,float charge,float flight,float dt)
    {
        if (mobile && near != (holder?.IsHuman==true))
        {
            near=holder?.IsHuman==true;
            LodBias=near ? QuestFrameBudget.Busy : 1f;
        }
        Preview(charge,dt,flight);
        if (holder==null && flight<=0) field.Visible=false;
        if (holder!=null)
        {
            var hand=holder.HandPose(ball.HolderHand);
            var frame=holder.Driver is PcDriver ? holder.Head.Basis : hand.Basis;
            GlobalBasis=(frame*Front[variant]).Orthonormalized().Scaled(Vector3.One*size);
        }
        else if (flight>0)
        {
            var axis=Vector3.Up.Cross(ball.Velocity).Normalized();
            if (axis.LengthSquared()>.5f) Rotate(axis,Mathf.Min(17f,ball.Velocity.Length()*1.52f)*dt);
        }
    }

    // Trois orbites de section hexagonale, construites une fois par modèle.
    // Les deux yeux voient la même géométrie, y compris devant la paume.
    static Mesh Orbit(byte id)
    {
        var st=new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int steps=48, sides=6;
        int loops=id==2?2:3;
        for(int j=0;j<2*loops;j++)
        {
            int band=j%loops;
            bool filament=j>=loops;
            var tilt=id==0 ? new Basis(Vector3.Up,band*Mathf.Tau/3)*new Basis(Vector3.Right,filament?.97f:.83f) : Basis.Identity;
            for(int i=0;i<=steps;i++)
            {
                float u=(float)i/steps;
                float a=u*Mathf.Tau*(id==2?1.32f:1f)+band*Mathf.Pi;
                float c=Mathf.Cos(a),s=Mathf.Sin(a);
                Vector3 center,tangent,radial;
                if(id==1)
                {
                    radial=new Vector3(c,s,0);
                    tangent=new Vector3(-s,c,0);
                    center=radial*(band==1?.156f:.125f)+Vector3.Back*((band-1)*.071f);
                }
                else
                {
                    radial=tilt*new Vector3(c,0,s);
                    tangent=tilt*new Vector3(-s,0,c);
                    center=id==0 ? radial*(.15f+.006f*Mathf.Cos(3*a+band)) :
                        radial*(.066f+.084f*Mathf.Sin(Mathf.Pi*u))+Vector3.Up*((u-.5f)*.284f);
                }
                if(filament)
                {
                    if(id==1) center+=radial*.004f+Vector3.Back*.004f;
                    else center+=radial*(.012f*Mathf.Cos((id==2?11f:4f)*a))+
                                 tangent.Cross(radial)*(.011f*Mathf.Sin((id==2?5f:3f)*a));
                }
                for (int v=0;v<sides;v++)
                {
                    float phi=Mathf.Tau*v/sides;
                    var normal=radial*Mathf.Cos(phi)+tangent.Cross(radial)*Mathf.Sin(phi);
                    st.SetNormal(normal);
                    st.SetUV(new Vector2(u,band+(filament?4:0)));
                    st.AddVertex(center+normal*(filament?.00135f:id==2?.012f:.009f));
                    if (i==0) continue;
                    int row=(j*(steps+1)+i)*sides;
                    int lo=row+v,hi=row+(v+1)%sides;
                    st.AddIndex(lo-sides); st.AddIndex(hi-sides); st.AddIndex(lo);
                    st.AddIndex(hi-sides); st.AddIndex(hi); st.AddIndex(lo);
                }
            }
        }
        var mat=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/induction.gdshader") };
        mat.SetShaderParameter("family",(int)id);
        mat.SetShaderParameter("tone",ColorsByModel[id]);
        st.SetMaterial(mat);
        return st.Commit();
    }
}
