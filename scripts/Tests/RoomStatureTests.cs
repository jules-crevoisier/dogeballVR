using Godot;
using System.Collections;

namespace EvaArene;

public sealed class RoomStatureTests : IAreneTest
{
    public string Suite => "tribune";
    public string Name => "taille_par_casque_mesures_fraiches_et_recalage";
    public IEnumerable Run(TestContext t)
    {
        var first=new RoomStature();
        var second=new RoomStature();
        var p=t.AddPlayer(Team.Orange,Vector3.Zero);
        p.StandingHeight=1.86f;
        p.ChangeDeck(1,2.45f);
        RoomHost.PoseFrame Pose(float height)
        {
            p.Teleport(Vector3.Up*(height+p.FloorY));
            return RoomHost.PoseFrame.Capture(p);
        }
        var frame=Pose(1.68f);
        for(int i=0;i<100;i++) first.Observe(frame,.01);
        t.Check(first.Reference==0,"une pose réutilisée ne calibre pas");
        for(int i=1;i<=55;i++)
        {
            first.Observe(frame,i/72d);
            second.Observe(Pose(1.81f),i/72d);
        }
        t.Near(first.Resolve(frame.Measures),1.68f,.003f,"écarter la hauteur surestimée et retirer le niveau");
        t.Near(second.Reference,1.81f,.003f,"seconde référence indépendante");
        for(int i=56;i<=190;i++) first.Observe(Pose(1.33f),i/72d);
        t.Near(first.Reference,1.68f,.003f,"flexion prolongée");
        for(int i=1;i<=110;i++) second.Observe(Pose(2.07f),(.8+i/72d));
        t.Near(second.Reference,1.81f,.003f,"ignorer la compensation assise résiduelle");
        first.Recalibrate();
        for(int i=191;i<245;i++) first.Observe(Pose(1.95f) with { Buttons=0 },i/72d);
        t.Check(first.Measuring && Mathf.Abs(first.Reference-1.68f)<.003f,"casque en pause");
        for(int i=245;i<300;i++) first.Observe(Pose(1.575f),i/72d);
        t.Check(!first.Measuring && Mathf.Abs(first.Reference-1.575f)<.003f,"nouvelle posture stable après F6");
        t.Near(second.Reference,1.81f,.003f,"aucun effet entre les sièges");
        yield break;
    }
}
