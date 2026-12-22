using Godot;
using System.Collections;

namespace EvaArene;

/// <summary>Contrôle et planche en moteur. Ajouter --ballons-images=CHEMIN
/// à --arene-test=ballons pour enregistrer repos, charge et sillage.</summary>
public sealed class StudioBallTests : IAreneTest
{
    public string Suite=>"ballons";
    public string Name=>"studio_modeles_et_sillage";

    public IEnumerable Run(TestContext t)
    {
        var root=t.Root;
        bool render=DisplayServer.GetName()!="headless";
        // La géométrie de la halle n'est nécessaire qu'à la revue visuelle.
        // Le modèle et ses textures sont toujours chargés et contrôlés.
        var court=new Arena();
        root.AddChild(court);
        if (render) court.Build(MapLayout.Load(Main.Flags.Contains("tribune")?"res://maps/tribune.json":"res://maps/halle10.json"));
        bool capture=Main.Args.TryGetValue("ballons-images",out var dir) && render;
        var cam=new Camera3D { Name="Vitrine",Fov=31,Near=.035f,Current=true,Position=new(0,1.42f,1.48f) };
        root.AddChild(cam);
        if(capture)
        {
            System.IO.Directory.CreateDirectory(dir!);
            root.AddChild(new WorldEnvironment { Environment=new Godot.Environment {
                AmbientLightSource=Godot.Environment.AmbientSource.Color,
                AmbientLightColor=new Color("a9bdd8"), AmbientLightEnergy=.42f,
                BackgroundMode=Godot.Environment.BGMode.Sky,
                Sky=new Sky { SkyMaterial=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/verriere.gdshader") } },
                GlowEnabled=!Halle.Mobile, GlowIntensity=.57f, GlowStrength=.89f, GlowBloom=.02f
            } });
            root.AddChild(new DirectionalLight3D { RotationDegrees=new(-24.4f,-106.78f,0),LightEnergy=1.45f,LightColor=new Color("ffe9cf") });
            if(!Halle.Mobile) root.GetViewport().Msaa3D=Viewport.Msaa.Msaa4X;
        }
        void Photo(string name)
        {
            if(!capture) return;
            using var image=root.GetViewport().GetTexture().GetImage();
            t.Check(image.SavePng(System.IO.Path.Combine(dir!,name+".png"))==Error.Ok,"capture "+name);
        }
        root.AddChild(new FxDirector());
        var balls=new Ball[3];
        var players=new Player[3];
        string[] labels={"Core","Kinetic","Plasma"};
        int[] surfaces={3,8,10};
        for(int i=0;i<3;i++)
        {
            var b=balls[i]=Ball.Spawn(root,new((i-1)*.31f,1.42f,.34f));
            b.SetPhysicsProcess(false);
            var shell=b.MatchShell;
            if(!t.Check(shell!=null && shell.Name==labels[i] && b.StudioIndex==i,"rotation "+labels[i])) yield break;
            t.Check(shell!.Mesh.GetSurfaceCount()==surfaces[i],"surfaces groupées "+shell.Name);
            int textures=0;
            for(int j=0;j<shell.Mesh.GetSurfaceCount();j++)
            {
                if(shell.Mesh.SurfaceGetMaterial(j) is not ShaderMaterial m) continue;
                foreach(string map in new[]{"rubber","grain","polar"})
                    if (m.GetShaderParameter(map).AsGodotObject() is Texture2D texture && texture.GetWidth()>=32) textures++;
            }
            t.Check(textures==new[]{4,4,1}[i],"textures du GLB "+labels[i]+" lues "+textures);
            t.Check(BallFx.Of(b) is { Body:null },"pas de double géométrie");
            var bounds=shell.Mesh.GetAabb();
            t.Near(bounds.Size.X*shell.Scale.X,.18f,.005f,"taille réelle "+shell.Name);
            t.Near(b.Radius,Tuning.C.Throw.BallRadius,.00001f,"rayon physique "+shell.Name);
            players[i]=t.AddPlayer(i==0?Team.Orange:Team.Bleu,Vector3.Zero);
            players[i].SetPhysicsProcess(false);
        }
        yield return capture?.48f:.13f;
        Photo("01-Repos");
        for(int i=0;i<3;i++)
        {
            var b=balls[i];
            var p=players[i];
            var tr=new Transform3D(Basis.Identity,b.GlobalPosition+Vector3.Back*Tuning.C.Throw.HoldForward);
            p.SetPose(new Transform3D(Basis.Identity,tr.Origin+new Vector3(0,.25f,.31f)),tr,tr,GameClock.Dt);
            p.GiveBall(b,HandSide.Right);
            p.Armed=true;
            p.ChargeTier=3;
            b.Tier=3;
        }
        yield return capture?.41f:.22f;
        Photo("02-Charge");
        for(int i=0;i<3;i++)
        {
            var b=balls[i];
            var shell=b.MatchShell!;
            var state=shell.GetInstanceShaderParameter("motion_state").AsVector4();
            t.Check(shell.Charging && state.Y>.9f && shell.Phase>.01f,"induction et rotation "+labels[i]);
            t.Check(b.GlobalPosition.DistanceTo(shell.GlobalPosition)<.0001f,"coque centrée "+labels[i]);
            players[i].DropBall();
            b.State=BallState.Flying;
            b.LastThrower=players[i];
            b.Velocity=Vector3.Right*11;
            b.Tier=2;
        }
        cam.Position=new(0,1.58f,3.8f);
        for(int frame=0;frame<29;frame++)
        {
            float u=frame/28f;
            for(int i=0;i<3;i++)
                balls[i].GlobalPosition=new(-1.52f+2.42f*u,2.1f-i*.62f+.18f*Mathf.Sin(u*Mathf.Pi),.17f+.29f*u);
            yield return null;
        }
        Photo("03-Sillages");
        for(int i=0;i<3;i++)
        {
            var fx=BallFx.Of(balls[i])!;
            t.Check(fx.Trail.Family==i && fx.Trail.PointCount>=2 && fx.Trail.Mesh.GetSurfaceCount()==1,"sillage "+labels[i]);
            t.Check(balls[i].Velocity==Vector3.Right*11,"physique indépendante "+labels[i]);
            balls[i].State=BallState.Loose;
        }
        // Le sifflement de vol et les anciennes surfaces doivent s'éteindre
        // avant de libérer la dernière scène lors d'une exécution isolée.
        yield return .35f;
        var other=new Node3D();
        root.AddChild(other);
        court.UsePracticeCourt(true);
        foreach (int i in new[]{2,0,1})
        {
            var replica=Ball.Spawn(other,Vector3.Up,BallKind.Normal,i);
            t.Check(replica.StudioIndex==i && replica.MatchShell?.Mesh==balls[i].MatchShell?.Mesh,"atelier et réplication "+i);
        }
        var bomb=Ball.Spawn(other,Vector3.Zero,BallKind.Bomb);
        t.Check(bomb.MatchShell==null,"la bombe reste distincte");
        balls[1].Despawn();
        t.Check(Ball.Spawn(root,Vector3.Up).StudioIndex==1,"remplacement du modèle manquant");
        foreach (var b in Ball.All)
            if (root.IsAncestorOf(b) && !b.IsQueuedForDeletion()) b.Despawn();
        yield return .12f;
    }
}
