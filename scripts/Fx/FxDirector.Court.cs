using Godot;
namespace EvaArene;

public partial class FxDirector
{
    ArrayMesh? sparks;
    CylinderMesh? coil;
    Shader? sparkInk, coilInk;
    Texture2D? seal;

    // Un maillage commun aux impacts. Chaque éclat est un losange effilé
    // animé par le shader. Les tirs ne créent aucun émetteur de particules.
    static ArrayMesh BuildSparks()
    {
        const int count=42;
        var vertices=new Vector3[count*4];
        var normals=new Vector3[count*4];
        var uv=new Vector2[count*4];
        var colors=new Color[count*4];
        var indices=new int[count*6];
        using var random=new RandomNumberGenerator { Seed=106 };
        for(int i=0;i<count;i++)
        {
            float a=i*2.39996323f;
            float y=random.RandfRange(-.75f,.91f);
            var ray=new Vector3(Mathf.Cos(a),y,Mathf.Sin(a)).Normalized();
            var point=ray*random.RandfRange(.32f,1.08f);
            var n=ray.Cross(Vector3.Up).Normalized().Rotated(ray,random.RandfRange(-1f,1f));
            var color=new Color(random.Randf(),random.Randf(),random.Randf());
            int j=i*4;
            for(int z=0;z<4;z++) { vertices[j+z]=point; normals[j+z]=n; colors[j+z]=color; }
            uv[j]=new(-.91f,0); uv[j+1]=new(.36f,-1); uv[j+2]=new(1,0); uv[j+3]=new(.36f,1);
            int k=i*6;
            indices[k]=j; indices[k+1]=j+1; indices[k+2]=j+2;
            indices[k+3]=j; indices[k+4]=j+2; indices[k+5]=j+3;
        }
        var result=new ArrayMesh();
        using var data=new Godot.Collections.Array();
        data.Resize((int)Mesh.ArrayType.Max);
        data[(int)Mesh.ArrayType.Vertex]=vertices;
        data[(int)Mesh.ArrayType.Normal]=normals;
        data[(int)Mesh.ArrayType.Color]=colors;
        data[(int)Mesh.ArrayType.TexUV]=uv;
        data[(int)Mesh.ArrayType.Index]=indices;
        result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,data);
        result.CustomAabb=new Aabb(-Vector3.One*2.7f,Vector3.One*5.4f);
        return result;
    }

    void PrimeCourt()
    {
        sparks=BuildSparks();
        sparkInk=GD.Load<Shader>("res://shaders/etincelles.gdshader");
        coilInk=GD.Load<Shader>("res://shaders/relais.gdshader");
        coil=new CylinderMesh { TopRadius=.252f,BottomRadius=.284f,Height=.268f,
            RadialSegments=40,Rings=1,CapTop=false,CapBottom=false };
        seal=GD.Load<Texture2D>("res://assets/ui/halle/ko.svg");
    }

    void SparksAt(Vector3 at,Color tint,float size,bool inward=false)
    {
        if(sparks==null) return;
        var fx=Spawn(at,inward?.21f:.42f);
        fx.Name=inward?"Parade":"Percussion";
        var paint=new ShaderMaterial { Shader=sparkInk };
        paint.SetShaderParameter("soft",Tuning.C.Feel.ReduceFlashes);
        paint.SetShaderParameter("inward",inward);
        paint.SetShaderParameter("size",size);
        paint.SetShaderParameter("tint",tint);
        fx.RotateY(rng.Randf()*Mathf.Tau);
        fx.AddChild(new MeshInstance3D { Mesh=sparks,MaterialOverride=paint,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        fx.Tick=(_,k)=>paint.SetShaderParameter("elapsed",k);
    }

    void Fault(Player p,float seconds)
    {
        if(coil==null || seconds<=0) return;
        var fx=Spawn(p.HeadPos,seconds);
        fx.Name="Disjonction";
        var ink=new ShaderMaterial { Shader=coilInk };
        ink.SetShaderParameter("soft",Tuning.C.Feel.ReduceFlashes);
        var band=new MeshInstance3D { Mesh=coil,MaterialOverride=ink,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,ExtraCullMargin=.09f };
        fx.AddChild(band);
        fx.Tick=(nd,k)=>{
            if (!IsInstanceValid(p) || p.IsGhost || p.StunLeft<=0) { nd.QueueFree();return; }
            nd.GlobalPosition=p.HeadPos+Vector3.Up*(.135f+.053f*Mathf.Sin(k*Mathf.Pi));
            var cam=GetViewport().GetCamera3D();
            // En première personne le décompte est porté par le tableau de jeu.
            band.Visible=cam==null || cam.GlobalPosition.DistanceSquaredTo(p.HeadPos)>.63f;
            if(!band.Visible) return;
            ink.SetShaderParameter("charge",Mathf.Clamp(p.StunLeft/seconds,0,1));
            ink.SetShaderParameter("clock",k*seconds);
        };
    }
}
