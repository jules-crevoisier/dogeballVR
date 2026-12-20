using Godot;
using System.Collections;
namespace EvaArene;

public sealed class RoofTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "toits_stations_et_rebond";
    public IEnumerable Run(TestContext t)
    {
        var a = new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/toits.json"));
        t.Check(a.Rooftop && a.Solids.Count == 4, "quatre protections");
        for (int i=0;i<VrGlue.Stations.Length;i++)
            t.Check(VrGlue.NextStation(a,i,1,1.7f)==(i+1)%VrGlue.Stations.Length,"station accessible "+i);
        var b = Ball.Spawn(t.Root,new(6.88f,.58f,0));
        b.State = BallState.Loose;
        b.Velocity = Vector3.Right*7;
        yield return .12f;
        t.Check(b.Velocity.X < -4,"rebond sur bande");
    }
}

public sealed class ExchangeTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "transfert_et_passe";
    public IEnumerable Run(TestContext t)
    {
        var p=t.AddPlayer(Team.Orange,Vector3.Zero);
        p.IsHuman=true;
        var mate=t.AddPlayer(Team.Orange,Vector3.Right*4,null,1);
        var b=Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
        p.GiveBall(b,HandSide.Right);
        var since=b.HeldSince;
        p.SetPose(p.Head,p.Hands[1],p.Hands[1],GameClock.Dt);
        p.SetButtons(true,false,false,false);
        yield return .05f;
        t.Check(p.HeldHand==HandSide.Left && b.HeldSince==since,"transfert sans réinitialiser la durée");
        t.Check(p.PassToMate() && b.Target==mate && b.IsPass,"passe au partenaire");
        yield return .62f;
        t.Check(mate.HeldBall==b && b.Tier==1,"réception avec bonus");
    }
}

public sealed class ClashTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "collision_rapide";
    public IEnumerable Run(TestContext t)
    {
        var a=Ball.Spawn(t.Root,new(.21f,1,0));
        var b=Ball.Spawn(t.Root,new(0,1,0));
        a.State=b.State=BallState.Loose;
        a.Velocity=Vector3.Right*35;
        b.Velocity=Vector3.Left*5;
        a.CheckClashes(new(-.24f,1,0));
        t.Check(a.Velocity.X<0 && b.Velocity.X>30,"échange des vitesses sans traversée");
        t.Near(a.Velocity.X+b.Velocity.X,30,.001f,"quantité de mouvement");
        yield break;
    }
}

public sealed class OpenPalmTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "parade_ouverte_catch_ferme";
    public IEnumerable Run(TestContext t)
    {
        var p=t.AddPlayer(Team.Orange,Vector3.Zero);
        p.IsHuman=true;
        var source=t.AddPlayer(Team.Bleu,Vector3.Right*5);
        var hand=p.HandPos(HandSide.Right);
        var b=Ball.Spawn(t.Root,hand+Vector3.Right*.2f);
        b.LastThrower=source;
        b.State=BallState.Flying;
        b.Velocity=Vector3.Left*8;
        p.HandVelocity[1]=Vector3.Right*2;
        var hit=p.EvaluateDefense(b,b.GlobalPosition,hand,GameClock.Now);
        t.Check(hit.Kind==DefenseHit.Parry,"main ouverte en mouvement");
        p.ApplyParry(b);
        t.Check(p.HeldBall==null && b.Velocity.X>4 && b.State==BallState.Loose,"repousse sans prendre");
        b.ThrownAt=GameClock.Now;
        b.ThrowOrigin=source.Torso;
        b.GlobalPosition=hand+Vector3.Right*1.1f;
        b.State=BallState.Flying;
        b.Velocity=Vector3.Left*8;
        p.SetButtons(false,true,false,false);
        yield return .12f;
        t.Check(p.HeldBall==b && b.Holder==p && b.State==BallState.Held,"la poignée garde la balle");
    }
}
