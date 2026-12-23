using Godot;

namespace EvaArene;

/// <summary>
/// Tableau physique de l'arène. Le titre reste ancré dans la salle.
/// Les couleurs, les équipes et le chrono reprennent la régie et le casque.
/// </summary>
public partial class Scoreboard : Node3D
{
    public Label3D Title = null!, RoundLabel = null!, TimeLabel = null!, InfoLabel = null!;
    public readonly Label3D[] Wins = new Label3D[2];
    public readonly Label3D[] Names = new Label3D[2];
    double next;

    /// <summary>Couche de rendu 19 : le tableau physique n'est dessiné que pour la TV et la régie. Au casque et sur PC,
    /// le joueur a déjà le bandeau de score en haut de la vue : deux tableaux superposés mangeaient le décor.</summary>
    public const uint TvOnlyLayer = 1u << 18;

    /// <summary>Retire le tableau physique de ce que dessine cette caméra (casque, vue casque simulée, caméra PC).</summary>
    public static void HideFrom(Camera3D cam) => cam.CullMask &= ~TvOnlyLayer;

    /// <summary>« m:ss » à partir de secondes restantes (arrondi au supérieur, jamais négatif).</summary>
    public static string Clock(float seconds)
    {
        int s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    public override void _Ready()
    {
        // L'axe de la verrière reste dégagé devant l'horloge de la Halle.
        Position = Arena.Current?.Station == true ? new Vector3(0, 4.65f, 7.65f) : new Vector3(0, 4, -7);
        if (Arena.Current?.Station == true) Rotation = new Vector3(0, Mathf.Pi, 0);
        Visible=Arena.Current?.Visible ?? true;
        // La vitre passe derrière les montants de la grande horloge.
        ArenaUi.Plate(this,new(4.59f,2.29f),Vector3.Zero,ArenaUi.Milk,6,-9);
        ArenaUi.Rule(this,new(0,.634f,.01f),4.2f,ScoreRail.Line,-4,.016f);
        ArenaUi.Rule(this,new(0,-.606f,.01f),4.2f,ScoreRail.Line,-4,.016f);
        for (int i=0;i<2;i++)
        {
            int side=i==0?-1:1;
            float x=side*1.46f;
            var group=(Team)i;
            var bar=ArenaUi.Plate(this,new(.938f,.091f),new(side*2.05f,.02f,.012f),ScoreRail.Tint(group),1,-2);
            bar.Rotation=new(0,0,Mathf.Pi*.5f);
            Names[i]=ArenaUi.Text(this,ScoreRail.ClubName(group),new(x,.361f,.021f),.271f,ArenaUi.Carbon,true);
            Wins[i]=ArenaUi.Text(this,"0",new(x,-.177f,.025f),.689f,ArenaUi.Carbon,true);
        }
        string venue=Arena.Current is { Station:true } venueArena ? "Troyes   ·   "+venueArena.Layout.Name : "Dogeball VR";
        Title=ArenaUi.Text(this,venue,new(0,.859f,.021f),.203f,ArenaUi.Slate,true);
        RoundLabel=ArenaUi.Text(this,"Manche 1",new(0,.361f,.02f),.24f,ArenaUi.Slate);
        TimeLabel=ArenaUi.Text(this,"2:00",new(0,-.177f,.02f),.584f,ArenaUi.Carbon,true);
        InfoLabel=ArenaUi.Text(this,"",new(0,-.838f,.02f),.197f,ArenaUi.Slate,true);
        foreach (var n in FindChildren("*","VisualInstance3D",true,false))
            ((VisualInstance3D)n).Layers=TvOnlyLayer;
    }

    public override void _Process(double delta)
    {
        Visible=(Arena.Current?.Visible ?? true) && ShowcaseDirector.Instance?.Tuto==null;
        double now = GameClock.Now;
        if (now < next) return;
        next = now + 0.1;
        var m = MatchDirector.Current;
        if (m == null) { TimeLabel.Text = "--"; return; }
        var readout=MatchReadout.Read(m);
        Wins[0].Text = m.RoundKo[0].ToString();
        Wins[1].Text = m.RoundKo[1].ToString();
        RoundLabel.Text = ScoreRail.StageName(readout.Stage);
        ArenaUi.Fit(RoundLabel,1.66f,.24f);
        TimeLabel.Text = m.Hoops!=null ? "K.O." : m.Phase==MatchPhase.MatchEnd ? "Fin" : readout.Clock;
        ArenaUi.Fit(TimeLabel,1.75f,.584f);
        if(m.Practice)
        {
            ArenaUi.Fit(Wins[0],.92f,.689f); ArenaUi.Fit(Wins[1],.92f,.689f);
        }
        InfoLabel.Text = m.Practice ? $"Réceptions   {m.RoundCatches[0]} – {m.RoundCatches[1]}" : $"Manches   {m.RoundsWon[0]} – {m.RoundsWon[1]}     ·     {Tuning.C.Match.KoToWinRound} K.O. pour gagner";
        if(m.Hoops is { } hoops)
            InfoLabel.Text=$"Paniers   {hoops.Total(Team.Orange)} – {hoops.Total(Team.Bleu)}    ·    "+InfoLabel.Text;
        ArenaUi.Fit(InfoLabel,4.16f,.197f);
    }
}
