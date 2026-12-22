using System.Collections;
using System.IO;
using Godot;

namespace EvaArene;

public sealed class BasketSweepTest : IAreneTest
{
    public string Suite => "paniers";
    public string Name => "traversee_descendante_et_tolerance_du_cercle";
    public IEnumerable Run(TestContext t)
    {
        var rim=BasketHoops.Centre(-1);
        float radius=Tuning.C.Throw.BallRadius;
        var travel=new Vector3(.56f, .52f, 0);
        t.Check(BasketHoops.Crosses(rim+travel,rim-travel,rim,radius),"les deux extrémités hors anneau sont interpolées");
        t.Check(!BasketHoops.Crosses(rim-travel,rim+travel,rim,radius),"une remontée ne marque pas");
        var offset=Vector3.Back*(BasketHoops.Radius-BasketHoops.Tube-radius+.004f);
        t.Check(!BasketHoops.Crosses(rim+travel+offset,rim-travel+offset,rim,radius),"la balle doit vraiment passer");
        t.Check(BasketHoops.Crosses(rim+travel,rim,rim,radius) &&
            !BasketHoops.Crosses(rim,rim-travel,rim,radius),"un seul pas compte à la frontière");
        yield break;
    }
}

public sealed class BasketPlayTest : IAreneTest
{
    public string Suite => "paniers";
    public string Name => "binome_lob_aux_deux_paniers_et_retour_au_match";
    public IEnumerable Run(TestContext t)
    {
        var (match,p)=PracticeFixture.Room(t,2);
        t.Check(match.Hoops==null,"les entraînements avec bots conservent leur terrain");
        match.Binome=true;
        match.StartMatch();
        yield return .12f;
        var hoops=match.Hoops!;
        var ball=p[0].HeldBall!;
        var log=new CT.Log();
        int scored=0;
        void Success(Player by,Vector3 at,int total)
        {
            scored++;
            t.Check(total==1 && at==BasketHoops.Centre(by.Team==Team.Orange ? 1 : -1),"point du bon panier");
        }
        BasketHoops.Scored+=Success;
        try
        {
            foreach (var by in new [] {p[0],p[2]})
            {
                var rim=BasketHoops.Centre(by.Team==Team.Orange ? 1 : -1);
                var pose=new ScriptDriver { Head=by.HeadPos };
                pose.LookAtPoint(rim);
                pose.Apply(by,CT.Dt);
                by.GiveBall(ball,HandSide.Right);
                by.Turn.SampleGrips(by,true,true,GameClock.Now,by.Gaze);
                t.Check(BasketHoops.Aim(by,out var guide) && guide.DistanceTo(rim)<.005f,"guide sur le centre");
                t.Check(RoomHost.ResolveRelease(by,HandSide.Right,by.Gaze*7.6f,Vector3.Zero,TurnShot.Lob) &&
                    ball.IsLob && ball.Target==null,"les deux poignées et le geste lancent vers le panier");
                yield return 1.65f;
                t.Check(hoops.Total(by.Team)==1 && ball.State!=BallState.Flying,"filet traversé dans le sens du tir");
            }
            t.Check(scored==2 && log.Hits==0 && match.RoundKo[0]+match.RoundKo[1]==0,
                "deux paniers, pas de dégâts ni de K.O.");
            // Un fort désaxage de la main au lâcher reste un échec.
            var shooter=p[2];
            shooter.GiveBall(ball,HandSide.Right);
            shooter.Turn.SampleGrips(shooter,true,true,GameClock.Now,shooter.Gaze);
            shooter.Release(HandSide.Right,(shooter.Gaze+shooter.Head.Basis.X*1.65f).Normalized()*9f,Vector3.Zero);
            yield return 1.75f;
            t.Check(scored==2,"aucune réussite automatique");
            match.Practice=false;
            match.StartMatch();
            yield return .06f;
            t.Check(match.Hoops==null && !match.HasNode("Paniers"),"aucun filet ni collision en match");
        }
        finally { BasketHoops.Scored-=Success; }
    }
}

public sealed class BasketWireTest : IAreneTest
{
    public string Suite => "paniers";
    public string Name => "binome_reseau_score_sans_double_annonce";
    public IEnumerable Run(TestContext t)
    {
        var (match,p)=PracticeFixture.Room(t,2);
        match.Binome=true;
        match.StartMatch();
        yield return .12f;
        var hoops=match.Hoops!;
        var game=new Main();
        game.Players.AddRange(p);
        var shooter=p[2];
        using var data=new MemoryStream();
        using var writer=new BinaryWriter(data);
        new RoomCue(RoomSignal.BasketTotal,shooter,Id:7).Write(writer);
        new RoomCue(RoomSignal.Basket,shooter,Id:8,At:BasketHoops.Centre(-1)).Write(writer);
        new RoomCue(RoomSignal.Respawn,p[0]).Write(writer);
        data.Position=0;
        using var reader=new BinaryReader(data);
        int feedback=0;
        void Noticed(Player by,Vector3 rim,int total) => feedback++;
        BasketHoops.Scored+=Noticed;
        try
        {
            var sync=RoomCue.Read(reader,game);
            hoops.Apply(sync.Who,sync.At,(int)sync.Id,false);
            t.Check(hoops.Total(shooter.Team)==7 && feedback==0,"reconnexion silencieuse");
            var point=RoomCue.Read(reader,game);
            for(int i=0;i<2;i++) hoops.Apply(point.Who,point.At,(int)point.Id,true);
            t.Check(hoops.Total(shooter.Team)==8 && feedback==1 && point.At==BasketHoops.Centre(-1),
                "une seule impulsion pour le même point");
            t.Check(RoomCue.Read(reader,game).Kind==RoomSignal.Respawn && data.Position==data.Length,
                "l'événement suivant reste décodable");
        }
        finally
        {
            BasketHoops.Scored-=Noticed;
            game.Free();
        }
    }
}
