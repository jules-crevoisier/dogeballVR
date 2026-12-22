using Godot;

namespace EvaArene;

/// <summary>Une seule horloge pour le brassard, la régie, le panneau dans la salle
/// et l'annonceur. Les grands chiffres comptent les K.O. de la manche en cours.
/// Les repères sous les couleurs représentent les manches déjà remportées.</summary>
public partial class MatchDirector
{
    internal const float NextGameSeconds=7f;
    internal Team? Scorer { get; private set; }
    internal double ScoredAt { get; private set; }=-100;
    internal void RememberPoint(Team team)
    {
        Scorer=team;
        ScoredAt=GameClock.Now;
    }
    internal void ResetPoint() { ScoredAt=-100; Scorer=null; }
    internal bool IsDecided => RoundsWon[0] >= Tuning.C.Match.RoundsToWin ||
                              RoundsWon[1] >= Tuning.C.Match.RoundsToWin || Round>=Tuning.C.Match.Rounds;
    internal float RespawnIn(Player p)
    {
        if (!p.IsGhost || Phase is not (MatchPhase.Playing or MatchPhase.Overtime)) return 0;
        if (RoomClient.Current!=null) return p.ReplicaRespawn;
        if (arena==null || !ghostSince.TryGetValue(p,out double since)) return 0;
        float limit = arena.InStartBand(p.Team,p.HeadPos) ? Tuning.C.Match.GhostMinTime : Tuning.C.Match.GhostMaxTime;
        return Mathf.Max(0,limit-(float)(GameClock.Now-since));
    }
}

internal readonly record struct MatchReadout(
    string Clock, string Stage, string Title, string Detail, Team? TeamMark,
    float Progress, bool Break, bool Playing, bool Large)
{
    internal static string Club(Team team)=>team==Team.Orange?"ORANGE":"BLEU";
    internal Color Accent => TeamMark==Team.Orange?ArenaUi.Orange:TeamMark==Team.Bleu?ArenaUi.Blue:ArenaUi.Gold;

    internal static MatchReadout Read(MatchDirector m,Player? p=null)
    {
        var c=Tuning.C.Match;
        int n=Mathf.Max(1,m.Round);
        string round=$"MANCHE {n}";
        string points=$"{m.RoundKo[0]}  –  {m.RoundKo[1]}";
        string sets=$"{m.RoundsWon[0]}  –  {m.RoundsWon[1]}";
        float elapsed=m.PhaseTime;
        string Left(float duration)=>Scoreboard.Clock(duration-elapsed);
        float Remaining(float duration)=>Mathf.Clamp(1-elapsed/Mathf.Max(duration,.001f),0,1);
        bool ready=p==null || m.OnMark(p);
        bool high=p?.Level>0 && Arena.Current?.Gallery==true;
        string returnTip=high ? p!.GateBusy ? "CERCLE OCCUPÉ" : p.GateCharge>0 ? "DESCENTE EN COURS" :
            p.GateLatched ? (p.Compact ? "X POUR QUITTER LE CERCLE" : "SORS DU CERCLE PUIS REVIENS") :
            p.Compact ? "X POUR REDESCENDRE" : "REPRENDS LE CERCLE DORÉ" : "REVIENS SUR TA MARQUE";
        switch (m.Phase)
        {
            case MatchPhase.WaitingMarks:
                return new(Left(c.StartWaitMax),"PLACEMENT",ready?"EN PLACE":high?"RETOUR AU SOL":returnTip,
                    ready?$"{round}   /   EN ATTENTE DES JOUEURS":high?returnTip:$"{round}   /   ZONE DE DÉPART",null,Remaining(c.StartWaitMax),true,false,true);
            case MatchPhase.Countdown:
                var start=Mathf.Max(1,Mathf.CeilToInt(c.CountdownSeconds-elapsed)).ToString();
                return new(Scoreboard.Clock(c.RoundSeconds),round,start,$"{c.KoToWinRound} K.O. POUR GAGNER",null,Remaining(c.CountdownSeconds),false,false,true);
            case MatchPhase.RoundEnd:
                Team? win=m.LastRoundWinner;
                string result=win.HasValue?$"{Club(win.Value)} GAGNE LA MANCHE":"ÉGALITÉ";
                return new(Left(c.RoundEndSeconds),$"FIN   /   {round}",result,
                    $"{points}   K.O.     /     {sets}   EN MANCHES",win,Remaining(c.RoundEndSeconds),true,false,true);
            case MatchPhase.Pause:
                string instruction=p==null?$"MANCHES   {sets}":ready?"EN PLACE":returnTip;
                return new(Left(c.PauseSeconds),"PAUSE",$"MANCHE {n+1}",instruction,null,
                    Remaining(c.PauseSeconds),true,false,true);
            case MatchPhase.MatchEnd:
                Team team=m.MatchWinner ?? (m.RoundsWon[0]>m.RoundsWon[1]?Team.Orange:Team.Bleu);
                bool room=RoomHost.Wanted || RoomClient.Current!=null;
                float back=room ? MatchDirector.NextGameSeconds :
                    ShowcaseDirector.Instance?.Running==GameMode.Vitrine ? Tuning.C.Vitrine.EndScreenSeconds : 0;
                string backWhen=room ? "NOUVEAU MATCH" : "ACCUEIL";
                string end=back>0 ? $"{sets}   EN MANCHES     /     {backWhen} DANS {Mathf.Max(1,Mathf.CeilToInt(back-elapsed))} S" : $"{sets}   EN MANCHES";
                return new("FIN","FIN DU MATCH",$"VICTOIRE {Club(team)}",end,
                    team,Remaining(back),true,false,true);
            case MatchPhase.Playing:
            case MatchPhase.Overtime:
                bool overtime=m.Phase==MatchPhase.Overtime;
                string time=m.Practice?"Libre":Scoreboard.Clock(overtime?m.OvertimeLeft:m.RoundTimeLeft);
                string stage=m.Practice?"ENTRAÎNEMENT":overtime?"PROLONGATION":round;
                string title="",detail="";
                Team? scorer=null;
                float progress=0;
                if (p?.OffDeck==true) { title="BORD DE TRIBUNE"; detail=p.Compact?"X POUR REVENIR":"REVIENS SUR LE PLANCHER"; }
                else if (p?.GateBusy==true) { title="POSTE OCCUPÉ"; detail="LIBÈRE LE CERCLE"; }
                else if (p!=null && p.GateCharge>0)
                {
                    title=p.Level>0?"DESCENTE":"MONTÉE";
                    progress=p.GateCharge;
                }
                else if (p!=null && m.IsAbsent(p)) { title=high?"RETOUR AU SOL":returnTip;detail=high?returnTip:"ZONE DE DÉPART"; }
                else if (p?.IsGhost==true)
                {
                    float wait=m.RespawnIn(p);
                    title="K.O.";
                    if (m.Scorer is Team scoring && GameClock.Now-m.ScoredAt<1.78)
                    {
                        scorer=scoring;
                        title=$"K.O.   /   +1 {Club(scoring)}";
                    }
                    detail=$"RETOUR DANS {Mathf.CeilToInt(wait)} S";
                    progress=wait/Mathf.Max(c.GhostMaxTime,1);
                }
                else if (p!=null && p.StunLeft>0)
                {
                    title="ÉTOURDI";
                    detail=$"PARADE SEULE   {Mathf.Ceil(p.StunLeft*10)*.1f:0.0} S".Replace('.',',');
                    progress=Mathf.Clamp(p.StunLeft/Mathf.Max(.01f,p.StunDuration),0f,1f);
                }
                else if (m.Scorer is Team pt && GameClock.Now-m.ScoredAt<1.78)
                {
                    scorer=pt; title=$"+1   {Club(pt)}";
                    detail=!m.Practice && m.RoundKo[(int)pt]==c.KoToWinRound-1?"BALLE DE MANCHE":$"{points}   K.O.";
                    progress=1f-(float)(GameClock.Now-m.ScoredAt)/1.78f;
                }
                else if (overtime && elapsed<2.1f) { title="PROLONGATION";detail="PROCHAIN K.O. DÉCISIF"; }
                else if (m.Practice && elapsed<3f) { title=Arena.Current?.Layout.Name.ToUpperInvariant() ?? ""; detail="SANS CHRONO"; }
                else if (elapsed<.76f) { title="JOUEZ !"; }
                return new(time,stage,title,detail,scorer,progress,false,true,false);
            default: return new("--","EN ATTENTE","","",null,0,false,false,false);
        }
    }
}
