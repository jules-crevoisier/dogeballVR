using Godot;
using System.Collections;

namespace EvaArene;

public sealed class TableGeometry : IAreneTest
{
    public string Suite=>"tables";
    public string Name=>"tribune_deux_tables_vue_prise_et_atelier";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        var bots=new MapQuery(court.Layout);
        yield return null;
        yield return null;
        t.Check(court.FindChildren("ProtectionsService","MeshInstance3D",true,false).Count==1,
            "les deux protections sont visibles en un seul maillage");
        foreach (var team in new[]{Team.Orange,Team.Bleu})
        {
            var pad=court.PadBallPosition(team);
            var origin=new Vector3(pad.X,0,pad.Z);
            var inward=team==Team.Orange ? Vector3.Right : Vector3.Left;
            void CheckRay(float y,float z,bool blocked,string description)
            {
                var axis=origin+new Vector3(0,y,z);
                var from=axis+inward*1.6f;
                var to=axis-inward*.69f;
                t.Check(court.LineOfSight(from,to)!=blocked && bots.SegmentBlocked(from,to)==blocked,
                    team+" / "+description);
            }
            CheckRay(.40f,0,true,"fût");
            CheckRay(.40f,.25f,false,"vide sous le plateau");
            CheckRay(.93f,.25f,true,"plateau");
            CheckRay(1.11f,.36f,true,"bord du pare-chocs");
            CheckRay(1.11f,.51f,false,"côté dégagé");
            CheckRay(1.26f,0,false,"tir en hauteur");
            var edge=origin+inward*.31f+Vector3.Up*1.14f;
            t.Near(court.DistanceToShotObstacle(edge+Vector3.Up*.062f),.062f,.001f,"guide au bord supérieur");
            t.Near(court.DistanceToShotObstacle(origin+Vector3.Up*.42f),0,.001f,"guide au pied du plot");
            t.Near(court.DistanceToShotObstacle(pad),.1265f,.001f,"dégagement de la balle posée");
            t.Check(court.DistanceToSolid(edge)>.3f,"aucune alerte de proximité ajoutée à la main");
            t.Check(!court.LineOfSight(pad,origin+Vector3.Up*.65f) &&
                bots.SegmentBlocked(pad,origin+Vector3.Up*.65f),"plateau vu du dessus");
            t.Check(court.LineOfSight(pad,pad+Vector3.Up*.5f),"volume au-dessus de la balle");
            var (player,driver)=CT.Mk(t,team,origin-inward*.65f+Vector3.Up*1.68f,inward);
            var ball=Ball.Spawn(t.Root,pad);
            ball.PlaceOnPad(pad);
            driver.HandR=new(.04f,-.57f,-.54f);
            driver.GripR=true;
            yield return .07f;
            t.Check(player.HeldBall==ball,"prise depuis la bande "+team);
            ball.Despawn();
            player.QueueFree();
            yield return null;
        }
        court.UsePracticeCourt(true);
        yield return null;
        var at=court.PadBallPosition(Team.Orange);
        t.Check(court.LineOfSight(at-Vector3.Right,at+Vector3.Right),"aucun mur dans l'atelier");
        t.Check(court.DistanceToShotObstacle(at+Vector3.Right*.31f)>1,"aucun plot sur le guide d'entraînement");
    }
}

public sealed class TableShots : IAreneTest
{
    public string Suite=>"tables";
    public string Name=>"tribune_deux_tirs_bas_et_deux_tirs_hauts";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        var shooter=t.AddPlayer(Team.Bleu,new(-1,0,-.3f));
        shooter.IsHuman=shooter.Compact=true;
        var (victim,pose)=CT.Mk(t,Team.Orange,new(-5.618f,1.7f,-.282f),Vector3.Right);
        var held=CT.Hold(t,shooter);
        yield return .15f;
        t.Check(shooter.Sees(victim) && shooter.LockTarget==victim,"cible debout au-dessus de la table");
        pose.Head=new(-5.618f,.969f,-.282f);
        yield return .12f;
        t.Check(!shooter.Sees(victim) && shooter.LockTarget==null &&
            BotDriver.Map.SegmentBlocked(shooter.HeadPos,victim.Torso),"le joueur baissé perd le verrou adverse");
        held.Despawn();
        yield return null;

        // Le dernier segment commence déjà derrière la protection. Le prolonger
        // vers le lanceur pour tester le premier contact avec son bord supérieur.
        var start=new Vector3(-5.028f,1.168f,-.243f);
        var end=new Vector3(-5.502f,1.106f,-.465f);
        var trials=new (Vector3 head,Vector3 from,Vector3 to,bool covered)[]
        {
            (pose.Head,new(-4.192f,1.191f,-.184f),new(-5.242f,1.092f,-.219f),true),
            (new(-5.715f,.952f,-.515f),start+(start-end)*1.6f,end,true),
            (new(-5.585f,1.284f,-.445f),new(-4.449f,1.339f,-.361f),new(-5.495f,1.233f,-.457f),false),
            (new(-5.62f,1.284f,-.30f),new(-4.192f,1.26f,-.30f),new(-5.62f,1.26f,-.30f),false)
        };
        foreach (var (head,from,to,covered) in trials)
        {
            pose.Head=head;
            yield return .06f;
            var query=new PhysicsShapeQueryParameters3D
            {
                Shape=new SphereShape3D { Radius=Tuning.C.Throw.BallRadius },
                Transform=new Transform3D(Basis.Identity,from), Motion=to-from, CollisionMask=Layers.Decor
            };
            var sweep=court.GetWorld3D().DirectSpaceState.CastMotion(query);
            t.Check(sweep.Length==2 && (sweep[0]<1f)==covered,"balayage du rayon réel, yeux "+head.Y);
            float nearest=float.MaxValue;
            for (int i=0;i<=40;i++)
                nearest=Mathf.Min(nearest,court.DistanceToShotObstacle(from.Lerp(to,i/40f)));
            t.Check((nearest<=Tuning.C.Throw.BallRadius)==covered,"accord entre le guide et le tir depuis "+from);
            var ball=Ball.Spawn(t.Root,from);
            ball.State=BallState.Flying;
            ball.LastThrower=shooter;
            ball.ThrownAt=GameClock.Now;
            ball.ThrowOrigin=shooter.Torso;
            ball.Velocity=(to-from).Normalized()*19;
            int hits=0, bounces=0;
            void Hit(Player who,Player? by,Ball shot,Vector3 point)
            {
                if (who==victim && shot==ball) hits++;
            }
            void Bounce(Ball shot,Vector3 point,Vector3 normal,float speed)
            {
                if (shot==ball && point.X< -4.7f && point.X> -5.05f) bounces++;
            }
            GameEvents.Hit+=Hit;
            GameEvents.BallBounced+=Bounce;
            yield return .16f;
            GameEvents.Hit-=Hit;
            GameEvents.BallBounced-=Bounce;
            t.Check(covered ? hits==0 && bounces>0 : hits==1 && bounces==0,
                $"tir à 19 m/s, yeux {head.Y:F3}, impacts {hits}, rebonds sur la protection {bounces}");
            ball.Despawn();
            yield return null;
        }
    }
}
