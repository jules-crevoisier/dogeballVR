using Godot;
using System.Collections;

namespace EvaArene;

/// <summary>À capteurs immobiles, une action du jeu ne peut déplacer un membre.</summary>
public sealed class PoseFromControllersOnly : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"pas_de_pose_forcee_lancer_passe_catch_stun";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        const float dt=1f/72;
        var p=t.AddPlayer(Team.Orange,Vector3.Zero);
        p.IsHuman=true;
        var body=AvatarBody.Create(p)!;
        var b=Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
        var sk=body.Skel!;
        string[] names={"hand_r","lowerarm_r","upperarm_r","hand_l","lowerarm_l","upperarm_l",
                        "Head","neck_01","chest","pelvis","thigh_l","thigh_r","calf_l","calf_r","foot_l","foot_r"};
        int[] bones=System.Array.ConvertAll(names,sk.FindBone);
        var reference=new Transform3D[bones.Length];
        float residual=0, angle=0;
        var head=new Transform3D(Basis.Identity,new Vector3(0,1.7f,0));
        var left=new Transform3D(Basis.FromEuler(new(-.05f,.24f,.27f)),new(-.26f,1.35f,-.41f));
        var right=new Transform3D(Basis.FromEuler(new(.44f,-.04f,-.32f)),new(.315f,1.59f,-.115f));
        for (int j=0;j<90;j++)
        {
            p.SetPose(head,left,right,dt);
            body.Refresh(dt);
        }
        for (int i=0;i<bones.Length;i++) reference[i]=sk.GlobalTransform*sk.GetBoneGlobalPose(bones[i]);
        for (int j=0;j<116;j++)
        {
            p.SetPose(head,left,right,dt);
            if (j==1) { p.GiveBall(b,HandSide.Right); GameEvents.RaiseCaught(p,null,b,true,false); }
            if (j==18) { p.DropBall();GameEvents.RaiseBallThrown(b,p,null,3,false,false); }
            if (j==42) { p.GiveBall(b,HandSide.Left);GameEvents.RaiseCaught(p,null,b,false,true); }
            if (j==56) { p.DropBall();GameEvents.RaiseBallThrown(b,p,null,0,true,false); }
            if (j==79) { GameEvents.RaiseHit(p,null,b,p.Torso);p.HandsState=HandsState.Stunned; }
            p.GripPressure[1]=j%3*.45f;
            p.IndexPressure[0]=j%4*.31f;
            p.SetButtons(j%5==1,j%7==3,j%9==2,j%11==4);
            body.Refresh(dt);
            for (int i=0;i<bones.Length;i++)
            {
                var pose=sk.GlobalTransform*sk.GetBoneGlobalPose(bones[i]);
                residual=Mathf.Max(residual,reference[i].Origin.DistanceTo(pose.Origin));
                angle=Mathf.Max(angle,(reference[i].Basis.X-pose.Basis.X).Length());
            }
        }
        GD.Print($"[Poses] 16 os, réception, tir, passe, impact, déplacement maximal {residual*1000:F3} mm, rotation {angle:F5}");
        t.Check(residual<.0005f && angle<.0006f,"seuls les doigts peuvent répondre aux boutons");
        yield break;
    }
}

public sealed class BodyControllerRange : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"ancrages_directs_deux_vues_trois_tailles";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        const float dt=1f/72;
        float error=0, spin=0, maxStep=0, eye=0, centre=0, extension=0;
        int poses=0;
        foreach (float height in new[]{1.43f,1.70f,1.94f})
        {
            var p=t.AddPlayer(Team.Bleu,Vector3.Zero);
            p.StandingHeight=height;
            // Une place réseau vue par l'autre casque, puis une place locale.
            p.IsHuman=height<1.90f;
            p.RemoteHuman=!p.IsHuman;
            var avatar=AvatarBody.Create(p)!;
            var sk=avatar.Skel!;
            var last=new Vector3[2];
            int[] hands={sk.FindBone("hand_l"),sk.FindBone("hand_r")};
            var input=new Transform3D[2];
            for (int j=0;j<=432;j++)
            {
                float a=j*Mathf.Tau/432;
                float duck=(1-Mathf.Cos(a))*.5f;
                var yaw=new Basis(Vector3.Up, .81f*Mathf.Sin(a));
                var head=new Transform3D(yaw*Basis.FromEuler(new Vector3(-.32f*duck,0,.07f*Mathf.Sin(3*a))),
                                        new Vector3(.10f*Mathf.Sin(a),height*(1-.41f*duck),.09f*Mathf.Sin(2*a)));
                for(int i=0;i<2;i++)
                {
                    float sign=2*i-1;
                    float arc=2*a*sign+.61f;
                    var basis=yaw*Basis.FromEuler(new(.7f*Mathf.Sin(arc),-.42f*sign*Mathf.Cos(arc),1.18f*Mathf.Sin(2*a)));
                    float across=.26f+.35f*Mathf.Cos(arc);
                    var aim=head.Origin+yaw*new Vector3(across*sign,-.215f+.422f*Mathf.Sin(arc),-.167f-.328f*Mathf.Cos(arc)*sign)*(height/1.7f);
                    input[i]=new Transform3D(basis,aim+basis*VrHand.ContactOffset(i==0));
                }
                p.SetPose(head,input[0],input[1],dt);
                avatar.Refresh(dt);
                poses++;
                eye=Mathf.Max(eye,(avatar.HeadBonePosition()+head.Basis*new Vector3(0,.1f,-.075f)).DistanceTo(head.Origin));
                for (int i=0;i<2;i++)
                {
                    int sign=2*i-1;
                    var desired=GlovePose.TrackedWrist(input[i],sign);
                    var wrist=sk.GlobalTransform*sk.GetBoneGlobalPose(hands[i]);
                    var elbow=avatar.ElbowPosition(i);
                    var shoulder=avatar.ShoulderPosition(i);
                    if (j>1) maxStep=Mathf.Max(maxStep,last[i].DistanceTo(elbow));
                    last[i]=elbow;
                    error=Mathf.Max(error,wrist.Origin.DistanceTo(desired.Origin));
                    spin=Mathf.Max(spin,Mathf.Max((wrist.Basis.X-desired.Basis.X).Length(),(wrist.Basis.Y-desired.Basis.Y).Length()));
                    var aim=input[i].Origin-input[i].Basis.Z*Tuning.C.Throw.HoldForward;
                    centre=Mathf.Max(centre,(wrist*GlovePose.Centre(sign,Tuning.C.Throw.BallRadius)).DistanceTo(aim));
                    extension=Mathf.Max(extension,Mathf.Max(shoulder.DistanceTo(elbow),wrist.Origin.DistanceTo(elbow))/(height/1.7f));
                }
            }
        }
        GD.Print($"[Poses] {poses} poses, œil {eye*1000:F3} mm, poignet {error*1000:F3} mm, prise {centre*1000:F3} mm, repère {spin:F5}, pas du coude {maxStep*1000:F1} mm, segment {extension:F3} m");
        t.Check(eye<.0005f && error<.002f && centre<.002f && spin<.001f,"tête et deux poignets aux ancres mesurées");
        t.Check(maxStep<.062f,"pas de retournement du coude");
        t.Check(extension<.415f,"longueurs de bras limitées");
        yield break;
    }
}

public sealed class InterceptorFootContact : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"intercepteur_semelles_au_sol_en_flexion";

    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        const float dt=1f/72;
        float maxGap=0, maxDrift=0;
        foreach (float height in new[]{1.43f,1.70f,1.94f})
        {
            var p=t.AddPlayer(Team.Orange,Vector3.Zero);
            p.StandingHeight=height;
            p.RemoteHuman=true;
            var avatar=AvatarBody.Create(p)!;
            var sk=avatar.Skel!;
            var feet=new[]{sk.FindBone("foot_l"),sk.FindBone("foot_r")};
            var planted=new Vector3[2];
            foreach (float floor in new[]{0f,court.LevelHeight(1)})
            {
                p.FloorY=floor;
                for (int j=0;j<=72;j++)
                {
                    float duck=.41f*(1-Mathf.Cos(Mathf.Tau*j/72))*.5f;
                    var head=new Transform3D(Basis.Identity,Vector3.Up*(floor+height*(1-duck)));
                    p.SetPose(head,head.Translated(new(-.28f,-.41f,-.25f)),
                        head.Translated(new(.28f,-.41f,-.25f)),dt);
                    avatar.Refresh(dt);
                    for (int i=0;i<2;i++)
                    {
                        var ankle=avatar.AnklePosition(i);
                        if (j==0) planted[i]=ankle;
                        float soleOffset=sk.GetBoneGlobalRest(feet[i]).Origin.Y*sk.GlobalTransform.Basis.Scale.X;
                        maxGap=Mathf.Max(maxGap,Mathf.Abs(ankle.Y-soleOffset-floor));
                        maxDrift=Mathf.Max(maxDrift,ankle.DistanceTo(planted[i]));
                    }
                }
            }
        }
        GD.Print($"[Poses] semelles, écart au sol {maxGap*1000:F3} mm, dérive {maxDrift*1000:F3} mm");
        t.Check(maxGap<.001f && maxDrift<.001f,"deux pieds au sol sans glissement, y compris sur le balcon");
        yield break;
    }
}

public sealed class PoseNetworkMeasurements : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"taille_et_pression_sans_recalage_en_flexion";
    public IEnumerable Run(TestContext t)
    {
        var sizing=new EyeHeight();
        for(int i=0;i<20;i++) sizing.Update(i%2==0?float.NaN:3.88f,1f/72);
        t.Check(!sizing.Calibrated,"ignorer les positions non mesurées");
        for (int i=0;i<60;i++) sizing.Update(1.532f+.006f*Mathf.Sin(.27f*i),1f/72);
        float start=sizing.Value;
        t.Check(sizing.Calibrated && Mathf.Abs(start-1.532f)<.01f,"mesure debout");
        for(int i=0;i<90;i++) sizing.Update(1.29f,1f/72);
        for(int i=0;i<12;i++) sizing.Update(1.79f,1f/72);
        t.Check(sizing.Value==start,"rester de taille constante en flexion ou sur un pic");
        for(int i=0;i<90;i++) sizing.Update(1.695f,1f/72);
        t.Check(Mathf.Abs(sizing.Value-1.695f)<.006f,"redressement durable");
        var p=t.AddPlayer(Team.Orange,Vector3.Zero);
        p.StandingHeight=sizing.Value;
        p.GripPressure[0]=.252f; p.GripPressure[1]=.646f;
        p.IndexPressure[0]=.862f; p.IndexPressure[1]=.132f;
        using var buffer = new System.IO.MemoryStream();
        using var w = new System.IO.BinaryWriter(buffer);
        RoomWire.Pose(w,p.Head);
        RoomWire.Pose(w,p.Hands[0]);
        RoomWire.Pose(w,p.Hands[1]);
        w.Write((byte)48);
        BodyMeasurements.Capture(p).Write(w);
        w.Write((byte)71);
        buffer.Position=0;
        using var r=new System.IO.BinaryReader(buffer);
        var frame=RoomHost.PoseFrame.Read(r);
        var remote=t.AddPlayer(Team.Bleu,new Vector3(1,0,1));
        frame.Measures.Apply(remote);
        t.Check(Mathf.Abs(remote.StandingHeight-p.StandingHeight)<.003f && r.ReadByte()==71,"taille répliquée");
        for(int i=0;i<2;i++)
            t.Check(Mathf.Abs(remote.GripPressure[i]-p.GripPressure[i])<.002f &&
                    Mathf.Abs(remote.IndexPressure[i]-p.IndexPressure[i])<.002f,"pression des doigts");
        yield break;
    }
}
