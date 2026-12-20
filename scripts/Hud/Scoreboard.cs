using Godot;

namespace EvaArene;

/// <summary>
/// Tableau des scores géant au nord de l'arène (x=0, z≈−7, y≈4, 4×2 m, lisible de 15 m) : manches gagnées par équipe,
/// chrono de manche, numéro de manche, KO et attrapes de la manche. Police d'affiche épaisse (Anton, OFL).
/// </summary>
public partial class Scoreboard : Node3D
{
    public Label3D Title = null!, RoundLabel = null!, TimeLabel = null!, InfoLabel = null!;
    public readonly Label3D[] Wins = new Label3D[2];
    public readonly Label3D[] Names = new Label3D[2];
    double next;

    /// <summary>« m:ss » à partir de secondes restantes (arrondi au supérieur, jamais négatif).</summary>
    public static string Clock(float seconds)
    {
        int s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    public override void _Ready()
    {
        Position = new Vector3(0f, 4f, -7f);
        Visible=Arena.Current?.Visible ?? true;
        AddChild(new MeshInstance3D { Name = "Panneau", Mesh = new QuadMesh { Size = new Vector2(4.4f, 2.2f) }, MaterialOverride = FxKit.Flat(new Color(0.028f, 0.055f, 0.093f)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        for (int i = 0; i < 2; i++)
        {
            var team = (Team)i;
            float sx = i == 0 ? -2.14f : 2.14f;
            AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.12f, 2f) }, Position = new Vector3(sx, 0, 0.01f), MaterialOverride = FxKit.Flat(TeamColors.Of(team)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            Names[i] = Put(TeamColors.Name(team), TeamColors.Of(team), 64, 0.0038f, new Vector3(i == 0 ? -1.62f : 1.62f, 0.5f, 0.02f));
            Wins[i] = Put("0", TeamColors.Of(team), 120, 0.0075f, new Vector3(i == 0 ? -1.62f : 1.62f, -0.15f, 0.02f));
        }
        Title = Put(Arena.Current?.Station==true?"H A L L E    /    1 0":"DOGEBALL VR", new Color("aed3ed"), 64, 0.00287f, new Vector3(0, 0.88f, 0.02f));
        RoundLabel = Put("MANCHE 1", FxKit.Lime, 64, 0.0031f, new Vector3(0, 0.54f, 0.02f));
        TimeLabel = Put("2:00", Colors.White, 96, 0.0079f, new Vector3(0, -0.07f, 0.02f));
        InfoLabel = Put("", FxKit.Neutral, 64, 0.0026f, new Vector3(0, -0.8f, 0.02f));
    }

    Label3D Put(string text, Color c, int size, float px, Vector3 pos)
    {
        var l = FxKit.MakeLabel(text, c, size, px, 16);
        l.Position = pos;
        AddChild(l);
        return l;
    }

    public override void _Process(double delta)
    {
        Visible=(Arena.Current?.Visible ?? true) && ShowcaseDirector.Instance?.Tuto==null;
        double now = GameClock.Now;
        if (now < next) return;
        next = now + 0.1;
        var m = MatchDirector.Current;
        if (m == null) { TimeLabel.Text = "--"; return; }
        Wins[0].Text = m.RoundsWon[0].ToString();
        Wins[1].Text = m.RoundsWon[1].ToString();
        RoundLabel.Text = m.Round > 0 ? $"MANCHE {m.Round}" : "EN ATTENTE";
        TimeLabel.Text = m.Phase switch
        {
            MatchPhase.Overtime => "PROLONGATION",
            MatchPhase.Pause or MatchPhase.RoundEnd => "PAUSE",
            MatchPhase.MatchEnd => "FIN",
            MatchPhase.Playing => Clock(m.RoundTimeLeft),
            _ => Clock(Tuning.C.Match.RoundSeconds),
        };
        TimeLabel.PixelSize=TimeLabel.Text.Length>5?.0026f:.0079f;
        InfoLabel.Text = $"KO {m.RoundKo[0]}-{m.RoundKo[1]}   ATTRAPES {m.RoundCatches[0]}-{m.RoundCatches[1]}";
    }
}
