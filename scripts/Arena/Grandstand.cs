using Godot;
using System.Collections.Generic;

namespace EvaArene;

/// <summary>Habillage de la verrière. Les supporters restent hors piste, sans corps
/// de collision ni simulation individuelle. Les deux yeux voient les mêmes volumes.</summary>
public partial class Grandstand : Node3D
{
    static readonly StringName Wave = new("wave");
    ShaderMaterial crowd = null!;
    float elapsed;
    Vector3 cheer;

    public override void _Ready()
    {
        SetProcess(false);
        crowd = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/gradins.gdshader") };
        var robot = Mascot.Build();
        var seats = new List<(Transform3D seat, Color variation)>(126);
        var decor = new MeshBuilder();
        var random = new System.Random(1403); // Aucun tirage dans le RNG du match.

        void Seat(Vector3 pos, int side, float yaw)
        {
            if (random.NextSingle() < .13f) return;
            float size = .82f + .2f * random.NextSingle();
            var facing = new Basis(Vector3.Up, yaw + (random.NextSingle() - .5f) * .32f);
            var transform = new Transform3D(facing * Basis.FromScale(new(.94f, size, .94f)), pos);
            seats.Add((transform, new(random.NextSingle(), random.NextSingle(), random.NextSingle(), side < 0 ? 0 : 1)));
        }

        // Un lot par côté pour le culling de la caméra. Le décalage d'animation
        // et les variations de tenue sont portés par les instances, jamais par un nœud.
        void Batch(string name)
        {
            var batch = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=robot, UseCustomData=true, InstanceCount=seats.Count };
            for (int i=0; i<seats.Count; i++)
            {
                batch.SetInstanceTransform(i, seats[i].seat);
                batch.SetInstanceCustomData(i, seats[i].variation);
            }
            AddChild(new MultiMeshInstance3D { Name=name, Multimesh=batch, ExtraCullMargin=.38f,
                MaterialOverride=crowd, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
            seats.Clear();
        }

        foreach (int side in new[]{-1, 1})
        {
            // Les 252 assises de tools/blender/halle/gare.py. Le dessus de
            // chaque siège donne l'origine de sa mascotte.
            for (int bay=-3; bay<3; bay++)
            {
                float z=(bay+.5f)*4.38f;
                for (int row=0; row<3; row++)
                    for (int i=-3; i<=3; i++)
                        Seat(new(side*(9.05f+.51f*row),.391f+row*.351f,z+i*.501f), side,
                            -side*(Mathf.Pi*.5f+z*.035f));
                Garland(decor, new(side*10.79f, 3.93f, z), Vector3.Back, 4.38f, side);
            }
            Batch(side < 0 ? "VirageOrange" : "VirageBleu");
        }
        foreach (int end in new[]{-1, 1})
        {
            foreach (int side in new[]{-1, 1})
            {
                // Nouvelles loges de part et d'autre des horloges. Le centre
                // reste dégagé pour la caméra de presse et le tableau d'affichage.
                const float center=5.81f;
                BoxSeats(decor, end, side, center);
                for (int row=0; row<3; row++)
                    for (int i=-4; i<=4; i++)
                        Seat(new(side*center+i*.52f, .96f+.395f*row, end*(9.54f+row*.61f)),
                            side, (end==1 ? Mathf.Pi : 0) + side*end*.22f);
                Garland(decor, new(side*center,4.96f,end*11.87f), Vector3.Right, 4.78f, side);
            }
            Batch(end < 0 ? "QuaiNord" : "QuaiSud");
        }
        Horizon(decor);
        AddChild(new MeshInstance3D { Name="Loges", Mesh=decor.Build(),
            MaterialOverride=new StandardMaterial3D { VertexColorUseAsAlbedo=true,
                ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        GameEvents.KnockedOut += Knockout;
        GameEvents.RoundEnded += Result;
        BasketHoops.Scored += Basket;
    }

    public override void _ExitTree()
    {
        GameEvents.KnockedOut -= Knockout;
        GameEvents.RoundEnded -= Result;
        BasketHoops.Scored -= Basket;
    }

    void Knockout(Player victim, Player? by) { if (by!=null) React(by.Team,.66f); }
    void Result(int round, Team? winner) { if (winner.HasValue) React(winner.Value,1); }
    void Basket(Player by, Vector3 center, int points) => React(by.Team,1);

    void React(Team side, float strength)
    {
        elapsed=0;
        cheer = new(0, side==Team.Orange ? 0 : 1, strength);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        elapsed+=(float)delta;
        cheer.X=elapsed;
        crowd.SetShaderParameter(Wave,cheer);
        if (elapsed>=2.5f) SetProcess(false);
    }

    static Color Paint(string code) => new Color(code).SrgbToLinear();
    static readonly Color Brass=Paint("ce9048"), Copper=Paint("734129"), Dark=Paint("202637"),
        Gold=Paint("ffda87"), Lamp=Paint("fff1bf"), Sky=Paint("46546e");
    static Color Club(int side) => Paint(side<0 ? "cc4a1f" : "2658bd");

    static void BoxSeats(MeshBuilder m, int end, int side, float x)
    {
        var club=Club(side);
        Vector3 Pos(float dx, float y, float z) => new(side*x+dx,y,end*z);
        for (int i=0; i<3; i++)
        {
            float y=.96f+i*.395f, z=9.54f+i*.61f;
            m.Box(Pos(0,(y-.09f)*.5f,z),new(4.84f,y+.014f,.61f),Dark);
            m.Box(Pos(0,y-.036f,z),new(4.88f,.072f,.626f),Sky);
            m.Box(Pos(0,y-.065f,z-.32f),new(4.9f,.022f,.027f),Brass);
        }
        // Bandeau émaillé, double filet et chevrons assortis aux pavois de la nef.
        m.Box(Pos(0,.485f,9.197f),new(4.78f,.643f,.069f),club);
        foreach (int s in new[]{-1,1})
        {
            m.Box(Pos(0,.485f+s*.338f,9.174f),new(4.9f,.035f,.09f),Brass);
            m.Box(Pos(s*2.39f,1.02f,9.184f),new(.109f,2.13f,.106f),Copper);
            m.Box(Pos(s*2.39f,2.12f,9.184f),new(.148f,.145f,.14f),Lamp);
            m.Box(Pos(s*2.39f,2.205f,9.184f),new(.191f,.036f,.19f),Brass);
            m.Box(Pos(s*1.3f,.5f,9.15f),new(1.95f,.028f,.018f),Gold);
            m.Box(Pos(s*1.18f,.426f,9.15f),new(1.71f,.018f,.018f),Gold);
            for (int i=0;i<2;i++)
                m.Box(new Transform3D(new Basis(Vector3.Back,s*.51f),Pos(s*.128f,.407f+i*.144f,9.148f)),
                    new(.306f,.054f,.022f),Lamp);
        }
        // Ombre de contact sur la mosaïque, sans lumière dynamique supplémentaire.
        m.Box(Pos(0,-.045f,10.126f),new(5.015f,.008f,2.088f),Paint("1d1b25"));
    }

    static void Garland(MeshBuilder m, Vector3 center, Vector3 axis, float span, int side)
    {
        var club=Club(side);
        var shade=club.Lerp(Dark,.46f);
        var up=Vector3.Up;
        var normal=axis.Cross(up);
        Vector3 Point(float u) => center + axis*(u*span*.5f) - up*(.53f*(1-u*u));
        for (int i=-5; i<=5; i++)
        {
            var a=Point((i-.5f)/11*2);
            var b=Point((i+.5f)/11*2);
            var p=(a+b)*.5f;
            m.Quad3(a,b,b-up*.022f,a-up*.022f,Dark,normal);
            m.Quad3(a,b,b-up*.022f,a-up*.022f,Dark,-normal);
            if ((i&1)==0)
                m.Box(p-up*.069f,new(.076f,.102f,.076f),Lamp);
            else
            {
                var point=p-up*.427f+normal*.037f;
                var left=p.Lerp(a,.813f);
                var right=p.Lerp(b,.813f);
                var fold=p+normal*.037f;
                Pennant(normal);
                Pennant(-normal);
                void Pennant(Vector3 n)
                {
                    m.Tri3(left.Lerp(point,.14f),fold.Lerp(point,.14f),point,club,n);
                    m.Tri3(fold.Lerp(point,.14f),right.Lerp(point,.14f),point,shade,n);
                    m.Quad3(left,fold,fold.Lerp(point,.14f),left.Lerp(point,.14f),Gold,n);
                    m.Quad3(fold,right,right.Lerp(point,.14f),fold.Lerp(point,.14f),Brass,n);
                }
            }
        }
    }

    // Deux plans de toiture après les maisons de la verrière. Une vraie ligne
    // d'horizon en volume, donc de la parallaxe depuis chaque étage du terrain.
    static void Horizon(MeshBuilder m)
    {
        var random=new System.Random(1012);
        foreach (int side in new[]{-1,1})
        {
            Color mist=Paint(side<0 ? "ca8468" : "52729f");
            Color tile=Paint(side<0 ? "724d50" : "343855");
            Color window=Paint(side<0 ? "ffc686" : "f9b772");
            for (int i=-6; i<=6; i++)
            {
                float x=(24.5f+6*random.NextSingle())*side;
                float z=i*5.31f;
                float h=4.8f+3.46f*random.NextSingle();
                float far=7.38f+4.41f*random.NextSingle();
                Color roof=tile.Lerp(mist,.12f+.32f*random.NextSingle());
                m.Box(new Vector3(side*45,far*.5f,z*1.53f),new(4.5f,far,8.52f),mist);
                m.Box(new Vector3(x,h*.5f,z),new(3.2f,h,5.48f),roof.Lerp(mist,.32f));
                m.Gable(new(x,h,z),5.58f,3.8f,1.3f,false,roof,tile);
                m.Box(new Vector3(x-.49f,h+1.23f,z+1.73f),new(.39f,1.47f,.58f),tile);
                m.Box(new Vector3(x-side*1.7f,h-.12f,z),new(.23f,.16f,5.49f),roof);
                for (int b=-2;b<=2;b++)
                    if (random.NextSingle()<.6f)
                        m.Box(new Vector3(x-side*1.63f,h-1,z+b*1.013f),new(.09f,.76f,.45f),window.Lerp(mist,.41f));
            }

            // Campanile en retrait du contre-jour, abat-sons et pinacles.
            var foot=new Vector3(side*32,0,-side*11.4f);
            var stone=tile.Lerp(mist,.21f);
            m.Box(foot+Vector3.Up*6.37f,new(3.04f,12.74f,3.04f),stone);
            foreach (float y in new[]{9.6f,12.33f,12.72f})
                m.Box(foot+Vector3.Up*y,new(3.36f,.188f,3.36f),tile);
            for (int j=-1;j<=1;j++)
                m.Box(foot+new Vector3(-1.54f*side,11.02f,j*.67f),new(.107f,1.67f,.373f),window);
            for (int i=0;i<4;i++)
            {
                var dir=new Basis(Vector3.Up,i*Mathf.Pi*.5f);
                var a=foot+dir*new Vector3(-1.48f,12.79f,1.48f);
                var b=foot+dir*new Vector3(1.48f,12.79f,1.48f);
                m.Tri3(a,b,foot+Vector3.Up*18.41f,tile.Lerp(mist,i*.071f),dir*Vector3.Back);
                m.Box(a+Vector3.Up*.19f,new(.26f,1.65f,.26f),stone);
            }
            m.Box(foot+Vector3.Up*18.28f,new(.1f,1.81f,.1f),tile);
        }
    }

    // Petite mascotte en maillot, mitaines et casque bicolore. Un seul modèle
    // indexé partagé. Les UV codent le tissu, la visière et les deux bras.
    static class Mascot
    {
        internal static ArrayMesh Build()
        {
            var positions=new List<Vector3>();
            var colors=new List<Color>();
            var uv=new List<Vector2>();
            var indices=new List<int>();
            Color shell=Paint("fcebd3"), ink=Paint("101627"), trim=Paint("485069"), eye=Paint("c6fffc");
            void Part(Vector3 center, bool vertical, int count, float part,
                params (float distance,float radius,float height,Color color,float tint)[] rings)
            {
                // Construction par anneaux successifs autour de Y ou Z.
                int first=positions.Count;
                for(int r=0; r<rings.Length; r++)
                {
                    var (distance,radius,h,c,tint)=rings[r];
                    for (int i=0; i<count; i++)
                    {
                        float a=Mathf.Tau*(i+.5f)/count;
                        float x=Mathf.Cos(a), y=Mathf.Sin(a);
                        positions.Add(center+(vertical ? new Vector3(x*radius,distance,-h*y) : new Vector3(x*radius,h*y,distance)));
                        colors.Add(c*(.8f+.17f*y-.11f*x));
                        uv.Add(new(tint,part));
                        if(r==0) continue;
                        int k=first+r*count;
                        int p=k+i, q=k+(i+1)%count;
                        indices.AddRange(new[]{p-count,p,q, p-count,q,q-count});
                    }
                }
                int last=positions.Count-count;
                for(int i=1;i<count-1;i++)
                {
                    // Les coiffes ont un dos fermé. L’arrière des bras, des
                    // chaussures et du maillot est noyé dans le corps ou le siège.
                    if (part==2) indices.AddRange(new[]{first,first+i,first+i+1});
                    indices.AddRange(new[]{last,last+i+1,last+i});
                }
            }
            // Maillot, liseré et col.
            Part(Vector3.Zero,true,5,3,
                (0,.134f,.125f,trim,.5f),(.205f,.165f,.162f,Colors.White,1));
            Part(new(0,.366f,0),false,8,2,
                (-.14f,.155f,.136f,trim,.57f),(.072f,.205f,.183f,shell,.89f),
                (.131f,.149f,.116f,ink,0));
            foreach(int s in new[]{-1,1})
            {
                Part(new(s*.058f,.367f,0),false,4,0,
                    (.133f,.018f,.037f,eye,-1));
                Part(new(s*.078f,.025f,0),false,4,0,
                    (.044f,.093f,.089f,ink,0),(.219f,.079f,.067f,trim,0));
                Part(new(s*.16f,.158f,0),false,5,s,
                    (-.013f,.063f,.074f,Colors.White,1),(.145f,.065f,.066f,shell,0));
            }
            var arrays=new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex]=positions.ToArray();
            arrays[(int)Mesh.ArrayType.Color]=colors.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV]=uv.ToArray();
            arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
            var mesh=new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return mesh;
        }
    }
}
