using Godot;
using System.Collections;
using System.Collections.Generic;

namespace EvaArene;

/// <summary>Les mêmes contrôles sont exécutés sur chaque carte, avec l'arène
/// physique, la grille réelle de navigation des bots et les quatre places VR.</summary>
public abstract class TacticalCourtTest : IAreneTest
{
    protected abstract string File { get; }
    public string Suite=>"parcours";
    public string Name=>File+"_tir_navigation_2m_et_match";

    public IEnumerable Run(TestContext t)
    {
        var arena=new Arena();
        t.Root.AddChild(arena);
        arena.Build(MapLayout.Load($"res://maps/{File}.json"));
        yield return null;
        var layout=arena.Layout;
        var nav=BotDriver.Nav;
        var map=nav.Map;
        t.Check(map.Layout==layout && arena.Station && !arena.Gallery && arena.GroundCourt,"carte commune au sol");
        t.Check(arena.PlayHalfExtents==new Vector2(7,3.5f),"aire utile de 14 × 7 m");
        t.Check(arena.Solids.Count==8 && map.Solids.Count==8 && RespawnTable.From(layout).Length==2,
            "huit couverts, deux distributeurs");

        void Ray(Vector3 from,Vector3 to,bool open,string id)
        {
            t.Check(arena.LineOfSight(from,to)==open,"collision physique "+id);
            t.Check(map.SegmentBlocked(from,to)!=open,"vision bot "+id);
        }
        bool middle=File=="forges";
        Ray(new(-5.9f,1.58f,0),new(5.9f,1.58f,0),middle,"visée d'axe");
        Ray(new(-5.9f,1.58f,-1.69f),new(5.9f,1.58f,-1.69f),false,"tir de flanc protégé");
        foreach(int side in new[]{-1,1})
            Ray(new(-5.9f,1.35f,2.77f*side),new(5.9f,1.35f,2.77f*side),true,"contournement latéral "+side);
        foreach(var b in layout.Blocks)
        {
            var c=b.Center();
            t.Check(arena.ColumnInSolid(c+Vector3.Up*1.7f,0,.2f) && map.Blocked(c.X,c.Z,.2f),b.Id+" colonne");
            var cross=b.SizeXZ.X<b.SizeXZ.Y ? Vector3.Right : Vector3.Back;
            cross*=Mathf.Min(b.SizeXZ.X,b.SizeXZ.Y)*.5f+.09f;
            Ray(c-cross+Vector3.Up*.83f,c+cross+Vector3.Up*.83f,false,b.Id+" accroupi");
            Ray(c-cross+Vector3.Up*1.55f,c+cross+Vector3.Up*1.55f,b.Height<1.55f,b.Id+" debout");
            t.Check(layout.Blocks.Exists(other=>other!=b && other.Center().IsEqualApprox(-c) &&
                other.SizeXZ.IsEqualApprox(b.SizeXZ) && other.Height==b.Height),"symétrie "+b.Id);
        }

        // Les deux chemins suivent les vrais volumes. Les accès par le côté
        // restent utilisables au-dessus du couvercle et en arrivant de l'arrière.
        var route=VrGlue.Route(arena);
        t.Check(route.Length==7 && route==arena.CompactStations,"sept postes tirés du JSON");
        var stops=new List<Vector3>();
        var players=new List<Player>();
        foreach(var team in new[]{Team.Orange,Team.Bleu})
        {
            var pad=arena.PadBallPosition(team);
            var toward=team==Team.Orange?Vector3.Right:Vector3.Left;
            Ray(pad+toward*.15f,pad+toward*.56f,false,"pare-balle du plot "+team);
            Ray(pad-toward*.7f,pad,true,"prise de balle arrière "+team);
            for(int slot=0;slot<2;slot++)
            {
                var spawn=arena.StartMark(team,slot);
                t.Check(arena.InStartBand(team,spawn) && !map.Blocked(spawn.X,spawn.Z,.72f),"zone de départ "+team);
                t.Check(VrGlue.GroundStop(arena,team,slot,0).IsEqualApprox(spawn),"retour à sa marque");
                t.Check(nav.FindPath(spawn,pad-toward*.62f).Count>0,"accès à la table "+team);
                var p=t.AddPlayer(team,spawn,slot:slot);
                p.Driver=new BotDriver(p){SkillOverride=.72f};
                players.Add(p);
                for(int i=0;i<route.Length;i++)
                {
                    var q=VrGlue.GroundStop(arena,team,slot,i);
                    string at=$"{team} place {slot} poste {i}";
                    t.Check(VrGlue.NextStation(arena,i,1,1.7f)==(i+1)%route.Length &&
                        VrGlue.NextStation(arena,i,-1,1.02f)==(i+route.Length-1)%route.Length,at+" aller-retour");
                    t.Check(!map.Blocked(q.X,q.Z,.6f) && map.InBounds(q.X,q.Z,.6f),at+" dégagement");
                    t.Check(!arena.ColumnInSolid(q+Vector3.Up*1.7f,0,.6f) &&
                        arena.DistanceToShotObstacle(q+Vector3.Up*.91f)>.34f,at+" appui physique");
                    t.Check(!stops.Exists(previous=>previous.DistanceTo(q)<1),at+" poste partagé");
                    stops.Add(q);
                    t.Check(nav.IsWalkable(q) && nav.FindPath(spawn,q).Count>0 && nav.FindPath(q,Vector3.Zero).Count>0,
                        at+" liaison départ, lanceur et repli");
                }
            }
        }

        var stats=new MatchStats{Print=false};
        var match=new MatchDirector();
        t.Root.AddChild(stats);
        t.Root.AddChild(match);
        match.Setup(arena,players);
        match.StartMatch();
        // Inclure les retours après K.O. jusqu'au terme d'une manche.
        var end=GameClock.Now+125;
        var reach=new float[4];
        bool legal=true;
        while(GameClock.Now<end)
        {
            yield return null;
            foreach(var p in players)
            {
                var q=p.HeadPos;
                legal &= arena.InPlayZone(q) && q.IsFinite() && p.Level==0;
                var origin=arena.StartMark(p.Team,p.Slot);
                reach[p.Id]=Mathf.Max(reach[p.Id],new Vector2(origin.X-q.X,origin.Z-q.Z).Length());
            }
        }
        GD.Print($"[Parcours] {layout.Name}    {stats.Summary()}");
        t.Check(legal,"bots au sol dans l'aire utile");
        t.Check(stats.Throws>=4 && stats.ThrowsLocked>0,"échanges et verrouillages");
        for(int i=0;i<reach.Length;i++)t.Check(reach[i]>.7f,$"sortie du bot {i}");
    }
}
public sealed class EcluseCourtTest : TacticalCourtTest { protected override string File=>"ecluse"; }
public sealed class ForgesCourtTest : TacticalCourtTest { protected override string File=>"forges"; }
