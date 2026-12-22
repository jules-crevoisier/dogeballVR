using Godot;
using System.Collections;
using System.IO;

namespace EvaArene;

public sealed class GripNetworkTest : IAreneTest
{
    public string Suite=>"routes";
    public string Name=>"reseau_lob_retard_groupe_et_lacher";

    public IEnumerable Run(TestContext t)
    {
        var (p,_)=CT.Mk(t,Team.Orange,new(0,1.66f,0),Vector3.Right);
        p.IsHuman=p.Compact=true;
        var ball=CT.Hold(t,p);
        yield return .1f;
        var outgoing=new RoomHost.GripFrames();
        var incoming=new RoomHost.GripFrames();
        RoomHost.PoseFrame Pose(bool left,bool right,bool index=true)
        {
            p.SetButtons(false,index,left,right);
            return RoomHost.PoseFrame.Capture(p);
        }
        RoomHost.PoseFrame Packet(RoomHost.PoseFrame last,double when,bool accept=true,bool active=true)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            outgoing.Write(w,last,when,active);
            outgoing.Clear();
            w.Write((short)200);
            t.Check(stream.Length<8100,"les poses et la commande tiennent dans un paquet");
            stream.Position=0;
            using var reader=new BinaryReader(stream);
            var pose=incoming.Read(reader,accept);
            t.Check(reader.ReadInt16()/100f==TurnShot.Lob && stream.Position==stream.Length,
                "les poses laissent le curseur au début de la commande");
            return pose;
        }

        // Une seule poignée reste fermée. Le PC n'a pas reçu de nouveau
        // paquet depuis 190 ms sans que le casque ait validé un changement.
        outgoing.Add(Pose(true,true),1);
        Packet(Pose(false,true),1.04);
        incoming.Apply(p,true,82);
        incoming.Apply(p,true,82.19);
        t.Check(p.Turn.IsLob,"le PC ne prolonge pas l'appui pendant un silence réseau");
        outgoing.Add(Pose(false,false),1.105);
        var release=Packet(Pose(false,false,false),1.26);
        Packet(Pose(true,false),1.31,false);
        p.SetButtons(false,false,false,false);
        incoming.Apply(p,true,82.31);
        t.Check(release.Tracked(1) && p.Turn.IsLob,"l'ouverture des deux poignées précède l'index de 155 ms");
        p.Release(HandSide.Right,Vector3.Right*10,Vector3.Zero);
        t.Check(ball.IsLob && ball.Bend==0 && ball.Velocity.Y>0,"la balle part en cloche malgré le paquet suivant");
        ball.Despawn();
        CT.Hold(t,p);
        yield return .1f;

        outgoing.Add(Pose(true,true),2);
        outgoing.Add(Pose(false,true),2.02);
        outgoing.Add(Pose(false,true),2.16);
        Packet(Pose(false,false,false),2.18);
        incoming.Apply(p,true,83);
        t.Check(p.Turn.Amount==TurnShot.Side,"140 ms sur une seule poignée dans le même lot confirment la courbe");
        p.Turn.Cancel();

        outgoing.Add(Pose(true,true),3);
        outgoing.Add(Pose(false,false),3.02);
        Packet(Pose(false,false,false),3.26);
        incoming.Apply(p,true,84);
        t.Check(p.Turn.Amount==0,"240 ms après ouverture, le lob expire même dans un paquet groupé");

        for (int i=0;i<60;i++) outgoing.Add(Pose(true,true),4+i/120.0);
        Packet(Pose(false,false),4.51);
        incoming.Apply(p,true,85);
        t.Check(p.Turn.IsLob,"la file bornée garde les dernières poses");
        outgoing.Add(Pose(true,true),5);
        var paused=Packet(Pose(true,true),5.01,true,false);
        incoming.Apply(p,true,86);
        t.Check(paused.Buttons==0 && !p.Turn.Aiming,"aucun geste en attente ne survit à la pause");
        foreach (double bad in new [] {5.0,double.NaN,double.PositiveInfinity})
        {
            bool refused=false;
            try { Packet(Pose(true,true),bad); }
            catch (InvalidDataException) { refused=true; }
            t.Check(refused,"horodatage non monotone ou non fini refusé");
        }
    }
}
