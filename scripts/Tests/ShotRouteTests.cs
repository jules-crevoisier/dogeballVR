using Godot;
using System.Collections;

namespace EvaArene;

public sealed class SlowArcGestures : IAreneTest
{
    public string Suite=>"routes";
    public string Name=>"geste_physique_court_effet_maintenu_et_repos";
    public IEnumerable Run(TestContext t)
    {
        var (p,_)=CT.Mk(t,Team.Orange,new(0,1.66f,0),Vector3.Right);
        p.IsHuman=true;
        foreach (float speed in new [] {1.55f,2.6f,0f})
        {
            var b=CT.Hold(t,p);
            yield return .1f;
            bool lob=speed!=2.6f;
            p.Turn.SampleGrips(p,lob,true,GameClock.Now,p.Gaze);
            p.Release(HandSide.Right,Vector3.Right*speed,Vector3.Zero);
            if (speed==0)
                t.Check(b.State==BallState.Loose && !b.IsLob && b.Bend==0,"ouverture au repos sans projectile");
            else
            {
                yield return .1f;
                t.Check(b.State==BallState.Flying && (lob ? b.IsLob && b.Velocity.Y>0 : b.Bend>0),
                    $"effet conservé à {speed:F2} m/s");
                t.Check(b.Velocity.Length() is >5f and <5.5f,"vitesse de vol modérée");
                yield return 2.15f;
                t.Check(!b.IsLob && b.Bend==0,"effet terminé en moins de 2,25 s");
            }
            b.Despawn();
            yield return null;
        }
    }
}

public sealed class ShotRouteGeometry : IAreneTest
{
    public string Suite=>"routes";
    public string Name=>"tribune_deux_sens_etages_et_touche";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        yield return .04f;
        var bounds=ShotRoute.Envelope(court,Tuning.C.Throw.BallRadius);
        foreach (var (a,b,command) in new (Vector3,Vector3,float)[]
        {
            (new(-4.2f,1.30f,0),new(4.2f,1.50f,0),TurnShot.Side),
            (new(4.2f,1.30f,0),new(-4.2f,1.50f,0),-TurnShot.Side),
            (new(-5.8f,1.0f,-1.55f),new(-1.35f,1.12f,-1.55f),TurnShot.Lob),
            (new(-2.32f,3.95f,2.46f),new(2.32f,3.95f,-2.46f),TurnShot.Lob),
            (new(3.8f,1.50f,.3f),new(-2.32f,3.95f,2.46f),TurnShot.Lob),
            (new(-2.32f,3.95f,2.46f),new(3.8f,1.50f,.3f),-TurnShot.Side),
            (new(1.7f,1.42f,2.99f),new(7.05f,1.42f,2.99f),TurnShot.Side)
        })
        {
            if (!t.Check(ShotRoute.TryPlan(court,a,b,command,out var plan) && !plan.Blocked,
                $"trajet dégagé de {a} vers {b} ({command})")) continue;
            var arc=plan.Arc;
            t.Check(plan.Attempts is >=1 and <=14 && arc.Point(0).IsEqualApprox(a) &&
                arc.Point(1).IsEqualApprox(b),"calcul borné, départ et arrivée exacts");
            t.Check(command==TurnShot.Lob ? arc.IsLob && arc.Lift>.4f :
                !arc.IsLob && Mathf.Sign(arc.Bend)==Mathf.Sign(command),"sens de l'effet conservé");
            float clearance=99;
            bool inside=true;
            for (int i=0;i<=200;i++)
            {
                var p=arc.Point(i/200f);
                inside&=bounds.HasPoint(p);
                clearance=Mathf.Min(clearance,court.DistanceToShotObstacle(p));
            }
            t.Check(inside && clearance>Tuning.C.Throw.BallRadius,$"pas de sortie ni d'intersection ({clearance:F3} m)");
        }
    }
}

public sealed class ShotRouteFlight : IAreneTest
{
    public string Suite=>"routes";
    public string Name=>"lob_tir_reel_vers_la_tribune_et_limites";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        var p=t.AddPlayer(Team.Bleu,new(3.8f,0,.3f));
        var victim=t.AddPlayer(Team.Orange,new(-2.32f,0,2.46f));
        victim.ChangeDeck(1,2.45f);
        yield return .09f;
        var from=p.HandPos(HandSide.Right);
        var to=Ball.ArcEndpoint(from,victim,13f);
        var b=Ball.Spawn(t.Root,from);
        b.State=BallState.Flying;
        b.Target=victim;
        b.LastThrower=p;
        b.ThrownAt=GameClock.Now;
        b.ThrowOrigin=from;
        b.Velocity=(to-from).Normalized()*13;
        b.BeginFlight(13,false,HandSide.Right);
        b.Curve(TurnShot.Lob,Vector3.Left);
        t.Check(b.IsLob && b.Bend==0 && b.Velocity.Y>0,"départ en cloche");
        var bounds=ShotRoute.Envelope(court,b.Radius);
        float max=0;
        int hits=0;
        GameEvents.Hit+=(who,_,shot,_)=>{ if (shot==b && who==victim) hits++; };
        for (int i=0;i<100 && b.State==BallState.Flying;i++)
        {
            yield return null;
            max=Mathf.Max(max,b.GlobalPosition.Y);
            t.Check(bounds.HasPoint(b.GlobalPosition),"tir dans l'arène");
        }
        t.Check(hits==1 && max>to.Y+.15f && !b.IsLob,$"descente et impact sur le balcon, maximum {max:F2} m");
    }
}

public sealed class ShotRouteBlocked : IAreneTest
{
    public string Suite=>"routes";
    public string Name=>"mur_ferme_guide_bloque_et_rebond";
    public IEnumerable Run(TestContext t)
    {
        var layout=MapLayout.Load("res://maps/tribune.json");
        layout.Blocks.Add(new MapLayout.BlockT { Id="mur_essai",Min=new[]{-.08f,-4f},
            Max=new[]{.08f,4f},Height=7 });
        var court=new Arena();
        t.Root.AddChild(court);
        court.Build(layout);
        var p=t.AddPlayer(Team.Orange,new(-4,0,0));
        var target=t.AddPlayer(Team.Bleu,new(4,0,0));
        yield return .05f;
        foreach (float command in new[]{-TurnShot.Side,TurnShot.Side,TurnShot.Lob})
        {
            var from=p.HandPos(HandSide.Right);
            var to=Ball.ArcEndpoint(from,target,16);
            t.Check(ShotRoute.TryPlan(court,from,to,command,out var plan) && plan.Blocked &&
                plan.Limit>0 && plan.Limit<1 && plan.Attempts==14,"aucun passage, guide interrompu");
            var b=Ball.Spawn(t.Root,from);
            b.State=BallState.Flying;
            b.Target=target;
            b.LastThrower=p;
            b.ThrowOrigin=from;
            b.ThrownAt=GameClock.Now;
            b.Velocity=(to-from).Normalized()*16;
            b.BeginFlight(16,false,HandSide.Right);
            b.Curve(command,Vector3.Right);
            int bounces=0;
            void Bounce(Ball shot,Vector3 at,Vector3 n,float speed) { if (shot==b) bounces++; }
            GameEvents.BallBounced+=Bounce;
            float furthest=-99;
            for (int i=0;i<54 && bounces==0;i++)
            {
                yield return null;
                furthest=Mathf.Max(furthest,b.GlobalPosition.X);
            }
            GameEvents.BallBounced-=Bounce;
            t.Check(bounces>0 && furthest<-.15f && b.Bend==0 && !b.IsLob && b.Target==null &&
                target.Hearts==2,"aucune traversée, rebond et fin de l'effet");
            b.Despawn();
            yield return null;
        }
    }
}
