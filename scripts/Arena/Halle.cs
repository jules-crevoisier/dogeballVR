using Godot;
namespace EvaArene;

public static class Halle
{
    // Le robot a été exporté vers +Z. Nos poses de présentation regardent -Z.
    internal static readonly Transform3D StudioFront = new(new Basis(Vector3.Up,Mathf.Pi),Vector3.Zero);

    // Le même modèle ajouré peut être contrôlé hors casque depuis l'éditeur.
    internal static bool Mobile => Main.VrActive || OS.HasFeature("editor") && Main.Flags.Contains("mobile-preview");
    internal static string Variant(string asset) => asset switch
    {
        "verriere" when Mobile || Main.BalconyViewer => "verriere-vr",
        _ => asset
    };

    public static string Athlete(Team team, int slot) => "res://assets/studio/Intercepteur.glb";

    internal static Node3D Presenter(Node3D root, Team team)
    {
        var body = new Node3D { Name = "Intercepteur" + team };
        root.AddChild(body);
        var robot = GD.Load<PackedScene>(Athlete(team,0)).Instantiate<Node3D>();
        body.AddChild(robot);
        robot.Transform = StudioFront * robot.Transform;
        foreach (MeshInstance3D part in robot.FindChildren("*","MeshInstance3D",true,false))
        {
            part.CastShadow = Mobile ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            for (int i=0; i<part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D src)
                    part.SetSurfaceOverrideMaterial(i,AvatarBody.RobotMaterial(src,team));
        }
        return body;
    }

    public static ShaderMaterial Finish(bool floor=false,Team? team=null)
    {
        var mat=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/halle.gdshader") };
        mat.SetShaderParameter("court",floor);
        if(floor) mat.SetShaderParameter("dalles",GD.Load<Texture2D>("res://assets/models/halle/dalles.png"));
        if(team.HasValue)
        {
            mat.SetShaderParameter("suit",true);
            mat.SetShaderParameter("avatar_fade",Main.VrActive);
            mat.SetShaderParameter("patine",GD.Load<Texture2D>("res://assets/models/halle/patine.png"));
            mat.SetShaderParameter("club",team==Team.Orange ? new Color("ed470f") : new Color("1744cc"));
            mat.SetShaderParameter("dossards",GD.Load<Texture2D>("res://assets/models/halle/dossards.png"));
        }
        return mat;
    }
    static ShaderMaterial HallMaterial(bool court,string asset)
    {
        bool roof=!court && (Mobile || Main.BalconyViewer);
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(roof ?
            "res://shaders/charpente.gdshader": court && Mobile ?
            "res://shaders/piste_xr.gdshader":"res://shaders/quai.gdshader") };
        if (!roof) mat.SetShaderParameter("court", court);
        mat.SetShaderParameter("patine",GD.Load<Texture2D>("res://assets/models/halle/patine.png"));
        if (court)
        {
            string map=asset is "tribune" or "ecluse" or "forges" ? $"lumiere-{asset}" : "lumiere";
            mat.SetShaderParameter("lightmap", GD.Load<Texture2D>($"res://assets/models/halle/{map}.png"));
            const string atlas = "res://assets/models/halle/reflet.png";
            if (ResourceLoader.Exists(atlas))
                mat.SetShaderParameter("facades", GD.Load<Texture2D>(atlas));
        }
        return mat;
    }
    public static Node3D Model(Node3D root,string asset,Team? team=null,bool lobby=false)
    {
        var model=GD.Load<PackedScene>($"res://assets/models/halle/{Variant(asset)}.glb").Instantiate<Node3D>();
        root.AddChild(model);
        bool themed=asset is "ecluse" or "forges";
        if (themed || asset is "piste" or "tribune")
            RespawnTable.AddGuards(model,(root as Arena)?.Layout ?? MapLayout.Load("res://maps/halle10.json"));
        var paint = themed || asset is "piste" or "tribune" or "verriere" or "atelier" ? HallMaterial(asset != "verriere",asset) : Finish(false, team);
        if (themed) paint.SetShaderParameter("printed",true);
        if (asset == "verriere" && !lobby)
        {
            paint.SetShaderParameter("parvis",GD.Load<Texture2D>("res://assets/models/halle/parvis.png"));
            paint.SetShaderParameter("mosaic",true);
        }
        if (asset == "tribune") paint.SetShaderParameter("gallery",true);
        if (asset == "atelier") paint.SetShaderParameter("practice",true);
        if (asset is "balcon" or "loge")
        {
            paint = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/galerie.gdshader") };
            paint.SetShaderParameter("patine",GD.Load<Texture2D>("res://assets/models/halle/patine.png"));
        }
        foreach (MeshInstance3D m in model.FindChildren("*","MeshInstance3D",true,false))
        {
            if (Main.BalconyViewer && asset=="verriere" && m.Name.ToString().StartsWith("SupportChrono"))
                m.Visible=false;
            m.MaterialOverride=paint;
            m.CastShadow=!Main.VrActive && team.HasValue
                ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        }
        return model;
    }
    public static Label3D Mark(Node3D root,string text,Vector3 position,float yaw,float height,Color col)
    {
        var label=new Label3D { Text=text, Position=position, Rotation=new(0,yaw,0), FontSize=128,
             Font=GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf"),
             PixelSize=height/128f, OutlineSize=0, RenderPriority=-50, Modulate=col, DoubleSided=false };
        root.AddChild(label);
        return label;
    }
    // Une réplique visuelle du terrain dans le repère du menu. Aucune collision
    // de match, aucune caméra déplacée pour obtenir le point de vue du rond central.
    public static void Lobby(Node3D balcony)
    {
        var court=new Node3D { Name="RondCentral", Position=new(0,0,-2.36f) };
        balcony.AddChild(court);
        Model(court,"piste");
        Model(court,"verriere",lobby:true);
        Mark(court, "10",new(0,4.35f,-12.21f),0,1.24f,new Color("ffddb0"));
        foreach (int i in new[]{-1,1})
            Mark(court,"T R O Y E S",new(i*2.35f,4.39f,-12.13f),0,.21f,new Color("251c21"));
        foreach(int s in new[]{-1,1})
        {
            var team = s < 0 ? Team.Orange : Team.Bleu;
            var a = Presenter(balcony,team);
            a.Position=new(s*2.087f,-.006f,-2.394f);
            a.Rotation=new(0,Mathf.Pi-s*.87f,0);
            a.Scale=Vector3.One*1.12f;
            var sk=(Skeleton3D)a.FindChildren("*","Skeleton3D",true,false)[0];
            void Pose(string name,Vector3 axis,float angle)
            {
                int i=sk.FindBone(name);
                // L'export GLB contient de très faibles écarts d'échelle sur
                // certains os. Un Quaternion axe-angle attend un axe unitaire.
                var b=(StudioFront.Basis*sk.GetBoneGlobalRest(i).Basis).Orthonormalized();
                var localAxis=(b.Transposed()*axis).Normalized();
                sk.SetBonePoseRotation(i,(sk.GetBonePoseRotation(i)*new Quaternion(localAxis,angle)).Normalized());
            }
            foreach(int i in new[]{-1,1})
            {
                string side=i<0?"_l":"_r";
                Pose("upperarm"+side,Vector3.Back,-.096f*i);
                Pose("upperarm"+side,Vector3.Right,s==i?-.176f:.064f);
                Pose("lowerarm"+side,Vector3.Right,s==i?.49f:.91f);
                Pose("thigh"+side,Vector3.Right,-.052f*s*i);
                Pose("foot"+side,Vector3.Right,.052f*s*i);
            }
            Pose("Head",Vector3.Up,s*.125f);
            var pose = new GalleryIdle();
            pose.Fit(sk,s);
            a.AddChild(pose);
            Shadow(a,1u);
            foreach (string foot in new[]{ "foot_l","foot_r" })
                new SoleContact(a,sk,sk.FindBone(foot),1,-.002f).Update(true,1,StudioFront);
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
        if (arena.Layout.Name == Quartier.MapName) { Quartier.Build(arena); return; }
        string court=arena.Layout.Name switch
        {
            "Écluse"=>"ecluse", "Forges"=>"forges",
            _=>arena.Gallery?"tribune":"piste"
        };
        Model(arena,court);
        Model(arena,"verriere");
        if (DisplayServer.GetName()!="headless") arena.AddChild(new Grandstand { Name="Public" });
        if (court is "ecluse" or "forges") return;
        foreach(var b in arena.Layout.Balconies)
            arena.AddChild(new GateDisplay { Name=b.Id, Deck=b });
        foreach(var b in arena.Solids)
        {
            if(!b.Id.StartsWith("tour")) continue;
            var center=(b.Min+b.Max)*.5f;
            foreach(int face in new[]{-1,1})
                Mark(arena,center.X<0?"A":"B",new(center.X,1.11f,center.Y+face*.718f),face>0?0:Mathf.Pi,.29f,new Color("d7e8f6"));
        }
        foreach (int side in new[] { -1, 1 })
        {
            float yaw = side < 0 ? 0 : Mathf.Pi;
            var cream = new Color("ffddb0");
            Mark(arena, "10", new(0, 4.35f, 12.21f * side), yaw, 1.24f, cream);
            foreach (int column in new[] { -1, 1 })
                Mark(arena, "T R O Y E S", new(column * 2.35f, 4.39f, 12.13f * side), yaw, .21f, new Color("251c21"));
        }
    }
}
