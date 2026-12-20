using Godot;

namespace EvaArene;

/// <summary>
/// Bandeau de score 2D de la caméra TV (écran de salle, vidéo) : toujours entier, dans la marge de sécurité (5 %) en haut au centre,
/// comme une retransmission. Le tableau 3D de la place reste un décor ; en plan serré il sortait du cadre.
/// N'existe que si la caméra TV est la caméra principale (jamais dans le casque).
/// </summary>
public partial class TvScoreOverlay : CanvasLayer
{
    Label orange = null!, bleu = null!, clock = null!, round = null!;
    double next;

    public override void _Ready()
    {
        Layer = 5;
        var font = GD.Load<FontFile>("res://assets/fonts/Anton-Regular.ttf");
        var root = new Control { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.05f, AnchorBottom = 0.05f, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        var box = new HBoxContainer { Position = new Vector2(-230, 0), Size = new Vector2(460, 64), Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 0);
        root.AddChild(box);
        orange = Cell(box, font, "0", TeamColors.Of(Team.Orange), new Color(0.06f, 0.06f, 0.09f, 0.88f), 110, 44);
        var mid = new VBoxContainer { CustomMinimumSize = new Vector2(240, 64) };
        mid.AddThemeConstantOverride("separation", -6);
        var midBg = new PanelContainer { CustomMinimumSize = new Vector2(240, 64) };
        midBg.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.06f, 0.09f, 0.88f) });
        midBg.AddChild(mid);
        box.AddChild(midBg);
        clock = MakeLabel(font, "2:00", FxKit.Lime, 34);
        round = MakeLabel(font, "MANCHE 1", new Color(0.92f, 0.92f, 0.9f), 16);
        mid.AddChild(clock); mid.AddChild(round);
        bleu = Cell(box, font, "0", TeamColors.Of(Team.Bleu), new Color(0.06f, 0.06f, 0.09f, 0.88f), 110, 44);
    }

    static Label MakeLabel(FontFile font, string text, Color c, int size)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", c);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0));
        l.AddThemeConstantOverride("outline_size", 6);
        return l;
    }

    static Label Cell(HBoxContainer box, FontFile font, string text, Color team, Color bg, float w, int size)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(w, 64) };
        p.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = team.Darkened(0.15f) });
        var l = MakeLabel(font, text, Colors.White, size);
        p.AddChild(l);
        box.AddChild(p);
        return l;
    }

    public override void _Process(double delta)
    {
        double now = GameClock.Now;
        if (now < next) return;
        next = now + 0.1;
        var m = MatchDirector.Current;
        if (m == null) return;
        orange.Text = m.RoundsWon[0].ToString();
        bleu.Text = m.RoundsWon[1].ToString();
        round.Text = m.Round > 0 ? $"MANCHE {m.Round}   KO {m.RoundKo[0]}-{m.RoundKo[1]}" : "EN ATTENTE";
        clock.Text = m.Phase switch
        {
            MatchPhase.Overtime => "PROLONGATION",
            MatchPhase.Pause or MatchPhase.RoundEnd => "PAUSE",
            MatchPhase.MatchEnd => "FIN",
            MatchPhase.Playing => Scoreboard.Clock(m.RoundTimeLeft),
            _ => Scoreboard.Clock(Tuning.C.Match.RoundSeconds),
        };
    }
}
