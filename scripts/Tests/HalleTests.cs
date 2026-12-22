using Godot;
using System.Collections;
namespace EvaArene;

public sealed class HalleGeometry : IAreneTest
{
    public string Suite=>"arene";
    public string Name=>"halle_routes_abris";
    public IEnumerable Run(TestContext t)
    {
        var a=new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/halle10.json"));
        yield return null;
        foreach (var key in AudioBank.HalleSounds)
            t.Check(AudioBank.Get(key)!=null, "effet manquant "+key);
        foreach (var texture in new[]{"dossards", "lumiere", "reflet", "patine", "fleche", "empreinte"})
            t.Check(GD.Load<Texture2D>($"res://assets/models/halle/{texture}.png")?.GetWidth()>=1024, "texture "+texture);
        var nav=new MapQuery(a.Layout);
        t.Check(a.Station && a.Solids.Count==6 && nav.Solids.Count==6,"mêmes six obstacles pour les joueurs et les bots");
        var route=VrGlue.Route(a);
        for (int i=0;i<route.Length;i++)
        {
            var p=route[i];
            t.Check(VrGlue.NextStation(a,i,1,1.7f)==(i+1)%route.Length,"aller "+i);
            t.Check(VrGlue.NextStation(a,i,-1,1.7f)==(i+route.Length-1)%route.Length,"retour "+i);
            t.Check(!nav.Blocked(p.X,p.Z,.6f) && nav.InBounds(p.X,p.Z,.6f),"dégagement autour du poste "+i);
        }
        foreach(var team in new[]{Team.Orange,Team.Bleu})
            for(int i=0;i<2;i++)
            {
                var spawn=a.StartMark(team,i);
                t.Check(!nav.Blocked(spawn.X,spawn.Z,.72f),"sortie libre");
            }
        t.Check(a.LineOfSight(new(-6,1.3f,0),new(6,1.3f,0)),"tir central direct");
        t.Check(!a.LineOfSight(new(-5,1.6f,1.4f),new(0,1.6f,1.4f)),"tour A protège");
        t.Check(!a.LineOfSight(new(5,1.6f,-1.4f),new(0,1.6f,-1.4f)),"tour B protège");
        t.Check(a.LineOfSight(new(-2.8f,1.4f,-2.45f),new(0,1.4f,-2.45f)),"tir au-dessus de la caisse basse");
        t.Check(!a.LineOfSight(new(-2.8f,.67f,-2.45f),new(0,.67f,-2.45f)),"protection accroupie");
    }
}

public sealed class HalleAthletes : IAreneTest
{
    public string Suite=>"bots";
    public string Name=>"halle_intercepteur";
    public IEnumerable Run(TestContext t)
    {
        var a=new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/halle10.json"));
        Color[] firstPaint=new Color[7];
        foreach (var team in new[] { Team.Orange, Team.Bleu })
        for(int i=0;i<2;i++)
        {
            t.Check(Halle.Athlete(team,i)=="res://assets/studio/Intercepteur.glb","même robot au vestiaire et en match");
            var p=t.AddPlayer(team,a.StartMark(team,i),null,i);
            var av=AvatarBody.Create(p);
            if(av==null || av.Skel==null) { t.Check(false,"squelette absent");yield break; }
            var sk=av.Skel;
            t.Check(sk.GetBoneCount()==47 && sk.FindBone("Head")>=0, "squelette complet");
            foreach (string side in new[]{"l","r"})
            foreach (string digit in new[]{"index","middle","ring","pinky","thumb"})
            for (int j=1;j<=3;j++)
            {
                var name=$"{digit}_0{j}_{side}";
                int joint=sk.FindBone(name);
                string parent=j==1 ? $"hand_{side}" : $"{digit}_0{j-1}_{side}";
                t.Check(joint>=0 && sk.GetBoneParent(joint)==sk.FindBone(parent),"articulation "+name);
            }
            var meshes=sk.FindChildren("*","MeshInstance3D",true,false);
            if(!t.Check(meshes.Count>0,"carénage de l'Intercepteur")) yield break;
            var robot = (MeshInstance3D)meshes[0];
            if(!t.Check(robot.Mesh.GetSurfaceCount()==firstPaint.Length,"sept finitions du carénage")) yield break;
            int faces=0;
            bool accent=false, variant=false;
            for(int surface=0;surface<firstPaint.Length;surface++)
            {
                var data=robot.Mesh.SurfaceGetArrays(surface);
                int count=data[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
                int indices=data[(int)Mesh.ArrayType.Index].AsInt32Array().Length;
                t.Check(count>0 && data[(int)Mesh.ArrayType.Normal].AsVector3Array().Length==count && indices>0 && indices%3==0,"géométrie "+surface);
                t.Check(data[(int)Mesh.ArrayType.Bones].AsInt32Array().Length==4*count &&
                        data[(int)Mesh.ArrayType.Weights].AsFloat32Array().Length==4*count,"poids de peau "+surface);
                faces+=indices/3;
                var mat=av.SurfaceMaterial(surface);
                if(mat==null) {t.Check(false,"matériau "+surface); yield break;}
                t.Check(robot.GetActiveMaterial(surface)==mat && mat!=robot.Mesh.SurfaceGetMaterial(surface),"peinture locale "+surface);
                accent|=mat.EmissionEnabled && mat.AlbedoColor.IsEqualApprox(AvatarBody.TeamColor(team));
                if(i==0) firstPaint[surface]=mat.AlbedoColor;
                else variant|=!mat.AlbedoColor.IsEqualApprox(firstPaint[surface]);
            }
            t.Check(faces<55000,"budget de l'Intercepteur avant LOD");
            t.Check(accent && (i==0 || variant),"inserts du camp et distinction entre partenaires "+team);
            yield return .12f;
            foreach(var side in new[]{HandSide.Left,HandSide.Right})
                t.Check(av.PalmPosition(side).DistanceTo(p.HandPos(side))<.055f,"main sur la manette "+i+" / "+side);
            p.IsHuman=true;
            av.Refresh(GameClock.Dt);
            t.Check(av.Skel==sk && robot.Layers==AvatarBody.HumanOwnLayer,"prise de contrôle locale sans changement de corps");
            p.IsHuman=false;
            p.RemoteHuman=true;
            av.Refresh(GameClock.Dt);
            t.Check(av.Skel==sk && robot.Layers==1u,"corps distant visible par l'autre casque");
            p.RemoteHuman=false;
            av.Refresh(GameClock.Dt);
            t.Check(av.Skel==sk && robot.Layers==1u,"retour du bot sans changement de corps");
            p.Position=PositionState.Ghost;
            av.Refresh(GameClock.Dt);
            t.Check(av.Ghosted && av.SurfaceMaterial(0)?.AlbedoColor.A<.5f,"mode fantôme");
        }
    }
}

public sealed class GloveFitTest : IAreneTest
{
    public string Suite=>"bots";
    public string Name=>"halle_contact_gants";
    public IEnumerable Run(TestContext t)
    {
        foreach (string model in new[] {"relais-vr","sillage-vr","relais-pc","sillage-pc","gant-l","gant-r"})
        {
            var obj = GD.Load<PackedScene>($"res://assets/models/halle/{model}.glb").Instantiate<Node3D>();
            t.Root.AddChild(obj);
            var mesh = ((MeshInstance3D)obj.FindChildren("*","MeshInstance3D",true,false)[0]).Mesh;
            var rig = (Skeleton3D)obj.FindChildren("*","Skeleton3D",true,false)[0];
            bool single = model.StartsWith("gant-");
            int budget = single ? 10000 : model.EndsWith("-vr") ? 24000 : 55000;
            var data = mesh.SurfaceGetArrays(0);
            t.Check(mesh.GetSurfaceCount()==1 && data[(int)Mesh.ArrayType.Index].AsInt32Array().Length/3<budget,"coût "+model);
            t.Check(rig.GetBoneCount()==(single ? 16 : 47),"squelette "+model);
            foreach (int side in new[]{-1,1})
            {
                string k=side<0?"l":"r";
                if (single && !model.EndsWith(k)) continue;
                var pose = new GlovePose(rig,side);
                var wrist = rig.GetBoneGlobalPose(pose.Wrist).AffineInverse();
                int joint = rig.FindBone("index_3_"+k);
                var open = (wrist*rig.GetBoneGlobalPose(joint)).Origin;
                foreach(float radius in new[]{.078f,.09f,.102f})
                {
                    pose.Apply(1f, radius);
                    t.Check((wrist*rig.GetBoneGlobalPose(joint)).Origin.DistanceTo(open)>.009f,"index articulé "+model);
                    var center = GlovePose.Centre(side,radius);
                    foreach(var name in new[]{"thumb","index","middle","ring","pinky"})
                    {
                        var id = rig.FindBone(name+"_3_"+k);
                        var end = wrist * rig.GetBoneGlobalPose(id);
                        float gap = end.Origin.DistanceTo(center) - radius;
                        t.Check(end.IsFinite() && gap>.005f && gap<.016f,$"contact {model} {k} {name} {radius} écart {gap}");
                        t.Check(end.Basis.Determinant() > .99f, "pas de miroir de la dernière phalange");
                    }
                }
                pose.Apply(0,.09f,1,1);
                t.Check((wrist*rig.GetBoneGlobalPose(joint)).Origin.DistanceTo(open)>.025f,"poing fermé "+model);
                pose.Apply(0,.09f);
                t.Check((wrist*rig.GetBoneGlobalPose(joint)).Origin.DistanceTo(open)<.0001f,"ouverture complète "+model);
            }
            obj.QueueFree();
        }
        yield return null;
    }
}

public sealed class TrackedGlovesTest : IAreneTest
{
    public string Suite=>"vr2";
    public string Name=>"gants_vr_balle";
    public IEnumerable Run(TestContext t)
    {
        var a=new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/halle10.json"));
        var ball = StudioBall.Mount(a,.09f,0);
        t.Check(ball.Mesh.GetSurfaceCount()==3, "carbone, corail et joint du ballon");
        var bounds=ball.Mesh.GetAabb();
        t.Check((bounds.Size*ball.Scale-Vector3.One*.18f).Length()<.005f, "dimensions réelles du ballon");
        var mat=(ShaderMaterial)ball.Mesh.SurfaceGetMaterial(1);
        t.Check(mat.GetShaderParameter("rubber").AsGodotObject() is Texture2D && mat.GetShaderParameter("grain").AsGodotObject() is Texture2D,"creux et grain de la coque");
        foreach(var side in new[]{HandSide.Left, HandSide.Right})
        {
            var h=new VrHand { Side=side,Simulated=true,Holding=true,SimGrip=.8f };
            t.Root.AddChild(h);
            h.GlobalTransform = new Transform3D(Basis.FromEuler(new(.67f,.54f,-.21f)),new(1.81f,1.41f,-.23f));
            h.Tick(1,.018f);
            var sk=(Skeleton3D)h.FindChildren("*","Skeleton3D",true,false)[0];
            int i=sk.FindBone(side==HandSide.Left?"hand_l":"hand_r");
            string suffix=side==HandSide.Left?"_l":"_r";
            t.Check(i>=0 && sk.GetBoneCount()==16 && sk.FindBone("index_03"+suffix)>=0 && sk.FindBone("thumb_03"+suffix)>=0,"gant de première personne Intercepteur "+side);
            if(i<0)yield break;
            var wrist=sk.GlobalTransform*sk.GetBoneGlobalPose(i);
            var centre=wrist*GlovePose.Centre(side==HandSide.Left?-1:1,Tuning.C.Throw.BallRadius);
            var aim=h.HoldPoint-h.GlobalBasis.Z*Tuning.C.Throw.HoldForward;
            t.Check(centre.DistanceTo(aim)<.001f, "le centre suit la pose physique "+side);
            h.Holding=false; h.SimGrip=0;
            for(int j=0;j<20;j++) h.Tick(1.02+j/72d,1f/72);
            t.Check(!h.Closed && (aim-(h.HoldPoint-h.GlobalBasis.Z*Tuning.C.Throw.HoldForward)).Length()<.0001f,"la pose ne déplace pas la cible physique");
        }
        yield return null;
    }
}

public sealed class HallePointerTest : IAreneTest
{
    public string Suite=>"vr2";
    public string Name=>"halle_pointage_decentre";
    public IEnumerable Run(TestContext t)
    {
        var menu=new MenuScreen();
        var ray=new VrPointer();
        t.Root.AddChild(menu);
        t.Root.AddChild(ray);
        menu.Place(new Vector3(1.2f,1.71f,-.79f),.63f,1.71f);
        int calls=0;
        GameMode? chosen=null;
        menu.ModeChosen+=mode=>{calls++;chosen=mode;};
        yield return null;
        yield return null;
        void Point(string id,int side,bool press=false)
        {
            var b=menu.Buttons[id];
            var from=menu.ToGlobal(new(side*.227f,-.31f,-.19f));
            var to=b.ToGlobal(new(b.Size.X*.14f*side,-.012f,0));
            ray.Update(from,to-from,press);
            t.Check(ray.Hovered==b,$"rayon {id} du côté {side}");
        }
        foreach(int side in new[]{-1,1})
            foreach(string id in new[]{"match","tuto","spectacle","options","salle"})
                Point(id,side);
        var match=menu.Buttons["match"];
        var shapes=match.FindChildren("*","CollisionShape3D",true,false);
        t.Check(shapes.Count==2 && ((CollisionShape3D)shapes[0]).Shape is SphereShape3D &&
            ((CollisionShape3D)shapes[1]).Shape is BoxShape3D,"ballon et plaque de départ");
        var centre=(CollisionShape3D)shapes[0];
        var fixedSpot=centre.GlobalTransform;
        var ball=(MeshInstance3D)match.FindChildren("*","MeshInstance3D",true,false)[0];
        float rest=ball.Position.Y;
        Point("match",1);
        for(int i=0;i<11;i++)yield return null;
        t.Check(ball.Position.Y>rest+.035f && centre.GlobalTransform.IsEqualApprox(fixedSpot),
            "le ballon se lève et sa cible reste en place");
        Point("match",1,true);
        Point("match",1,true);
        t.Check(calls==1 && chosen==GameMode.Vitrine,"le ballon lance un seul match à la gâchette");
        foreach(int side in new[]{-1,0,1})
        {
            var from=menu.ToGlobal(side==0 ? Vector3.Zero : new Vector3(side*.22f,-.35f,-.22f));
            var pos=match.ToGlobal(new Vector3(.105f*side,-.355f,.246f));
            ray.Update(from,pos-from,false);
            t.Check(ray.Hovered==match,"plaque Jouer depuis chaque main et la caméra");
            ray.Update(from,pos-from,true);
            t.Check(calls==side+3 && chosen==GameMode.Vitrine,"la plaque démarre le même mode");
        }
        calls=0;
        Point("options",-1);
        Point("options",-1,true);
        yield return null;
        foreach(string id in new[]{"salon","gaucher","retour"}) Point(id,-1);
        Point("retour",1,true);
        yield return null;
        Point("spectacle",1);
        Point("spectacle",1,true);
        Point("spectacle",1,true);
        t.Check(calls==1 && chosen==GameMode.Spectacle,"une pression maintenue ne lance la caméra qu'une fois");
        ray.Update(menu.GlobalPosition,Vector3.Up,false);
        t.Check(ray.Hovered==null && !menu.Buttons["spectacle"].Hovered,"sortie du rayon");
    }
}
