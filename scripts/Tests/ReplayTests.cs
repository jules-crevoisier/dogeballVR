using Godot;
using System.Collections;
using System.Collections.Generic;

namespace EvaArene;

/// <summary>Contrôle l'historique de la régie sans démarrer de salle ou de caméra.</summary>
public sealed class ReplayTests : IAreneTest
{
    public string Suite=>"ralenti";
    public string Name=>"sélection, images réservées et reprise du direct";
    public IEnumerable Run(TestContext t)
    {
        const double dt=1d/72;
        var replay=new ReplayTimeline();
        var images=new Dictionary<int,int>();
        int frame=0;
        void Record(MatchPhase phase)
        {
            int id=replay.Tick(phase,dt);
            frame++;
            if(id<0)return;
            t.Check(id<2*ReplayTimeline.Length,"image hors atlas");
            images[id]=frame;
        }
        // Un tir suivi de deux actions très rapprochées réutilise le même historique.
        for(int i=0;i<140;i++)Record(MatchPhase.Playing);
        replay.Mark(new(5,Team.Orange,"Bot 1","Tir"),.02);
        for(int i=0;i<5;i++)Record(MatchPhase.Playing);
        replay.Mark(new(48,Team.Orange,"Bot 1","Touché"),.02);
        for(int i=0;i<5;i++)Record(MatchPhase.Playing);
        replay.Mark(new(112,Team.Bleu,"Joueur 2","K.O."),.21);
        // Les images du K.O. doivent rester disponibles après de nombreux tours du tampon.
        for(int i=0;i<690;i++)
        {
            if(i==100)replay.Mark(new(25,Team.Bleu,"Bot 4","Tir chargé"),.15);
            Record(MatchPhase.Overtime);
        }
        t.Check(!replay.Showing && images.Count==2*ReplayTimeline.Length,"capacité ou lecture en plein match");
        int seen=0, previous=-1, first=-1;
        for(int i=0;i<445;i++)
        {
            Record(i<109?MatchPhase.RoundEnd:MatchPhase.Pause);
            if(!replay.Showing)continue;
            int stamp=images[replay.Picture];
            if(first<0)first=stamp;
            t.Check(stamp>=previous && stamp<170,"images écrasées ou lues à rebours");
            t.Check(replay.Best.Label=="K.O." && replay.Best.Actor=="Joueur 2","mauvaise action sélectionnée");
            previous=stamp;
            seen++;
        }
        t.Check(seen>=187 && seen<=195 && first<80 && previous>150,"durée, préambule et fin du ralenti");
        t.Check(!replay.Showing,"boucle durant la pause");

        Record(MatchPhase.Countdown);
        for(int i=0;i<120;i++)Record(MatchPhase.Playing);
        replay.Mark(new(100,Team.Orange,"Bot 1","K.O."),.21);
        int impact=frame;
        // Le dernier K.O. coïncide avec la fin de manche.
        for(int i=0;i<210;i++)Record(MatchPhase.MatchEnd);
        t.Check(replay.Showing && images[replay.Picture]>=impact,"impact décisif absent du ralenti");
        Record(MatchPhase.WaitingMarks);
        t.Check(!replay.Showing,"ralenti affiché pendant le placement");
        for(int i=0;i<120;i++)Record(MatchPhase.Playing);
        for(int i=0;i<70;i++)Record(MatchPhase.RoundEnd);
        t.Check(!replay.Showing,"une ancienne image a survécu à la reprise");
        yield break;
    }
}
