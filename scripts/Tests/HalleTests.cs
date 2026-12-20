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
    public string Name=>"halle_impact_sprint";
    public IEnumerable Run(TestContext t)
    {
        var a=new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/halle10.json"));
        for(int i=0;i<2;i++)
        {
            var team=i==0?Team.Orange:Team.Bleu;
            var p=t.AddPlayer(team,a.StartMark(team,i),null,i);
            var av=AvatarBody.Create(p);
            if(av==null || av.Skel==null) { t.Check(false,"squelette absent");yield break; }
            yield return .12f;
            foreach(var side in new[]{HandSide.Left,HandSide.Right})
                t.Check(av.PalmPosition(side).DistanceTo(p.HandPos(side))<.055f,"main sur la manette "+i+" / "+side);
            p.Position=PositionState.Ghost;
            av.Refresh(GameClock.Dt);
            t.Check(av.Ghosted,"mode fantôme");
        }
    }
}
