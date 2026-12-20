using Godot;
namespace EvaArene;

/// <summary>Habillage de la sortie spectateur du PC, sans couche d'interface dans les casques.</summary>
public partial class BroadcastPanel : Control
{
    internal Main Game = null!;
    internal string Connection = "";
    internal int Count;
    internal bool Wide, ShowAddress;
    internal string Recording = "";
    Font title = null!, body = null!;
    readonly Color orange = new("ff652d"), blue = new("0e93f7"), paper = new("edf6ff"), muted = new("adcae6");
    readonly Color dark = new("09172bf7");
    readonly Vector2[] labels = new Vector2[4];
    string action = "";
    Color actionColor;
    double until;

    public override void _Ready()
    {
        title = GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf");
        body = ThemeDB.FallbackFont;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        GameEvents.Caught += Catch;
        GameEvents.Parried += Parry;
        GameEvents.Hit += Hit;
    }

    public override void _ExitTree()
    {
        GameEvents.Caught -= Catch;
        GameEvents.Parried -= Parry;
        GameEvents.Hit -= Hit;
    }

    void Flash(Player p, string what)
    {
        action = $"{NameOf(p)}    /    {what}";
        actionColor = p.Team == Team.Bleu ? ArenaUi.Blue : ArenaUi.Orange;
        until = GameClock.Now + 1.55;
    }

    static string NameOf(Player p) => p.IsHuman ? $"JOUEUR {p.Id+1}" : $"BOT {p.Id+1}";
    void Catch(Player p, Player? from, Ball b, bool perfect, bool pass) => Flash(p, pass ? "PASSE REÇUE" : perfect ? "CATCH PARFAIT" : "CATCH");
    void Parry(Player p, Ball b) => Flash(p, "PARADE");
    void Hit(Player victim, Player? from, Ball b, Vector3 pos) { if (from != null) Flash(from, victim.Hearts <= 0 ? "K.O." : "TOUCHÉ"); }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    void Bar(float x, float y, float w, float h, Color c, float cut = 9)
    {
        DrawColoredPolygon(new Vector2[] { new(x + cut, y), new(x+w, y), new(x+w-cut, y+h), new(x, y+h) }, c);
    }

    void Word(string text, float x, float baseline, int size, Color color, bool plain = false)
    {
        var font = plain ? body : title;
        float width = font.GetStringSize(text, fontSize:size).X;
        DrawString(font, new(x-width/2,baseline), text, fontSize:size, modulate:color);
    }

    public override void _Draw()
    {
        if (Game.Match is not { } m) return;
        float ratio = Mathf.Min(Size.X/1280, Size.Y/720);
        if (ratio <= .01f) return;
        DrawSetTransform(new Vector2((Size.X-1280*ratio)/2, (Size.Y-720*ratio)/2), 0, Vector2.One*ratio);
        Bar(26, 28, 197, 41, dark);
        DrawCircle(new(53, 48), 5, ArenaUi.Lime);
        Word("HALLE 10    /    DIRECT", 132, 55, 17, paper);
        Bar(1046, 28, 204, 41, dark);
        Word($"CASQUES     {Count}   /   4", 1148, 56, 19, paper);
        if (Recording != "")
        {
            Bar(1046, 74, 204, 32, dark);
            DrawCircle(new(1067, 90), 5, Recording == "REC" ? new Color("ff4759") : muted);
            Word(Recording + "    /    F9 VIDÉOS", 1155, 96, 15, paper);
        }
        if (m.Phase == MatchPhase.Boot)
        {
            Bar(236, 229, 808, 240, dark, 34);
            Bar(268, 229, 741, 5, ArenaUi.Lime, 1);
            Word("SALLE OUVERTE", 640, 310, 52, paper);
            Word(Connection, 640, 367, 30, ArenaUi.Lime);
            Word(Count > 0 ? "Casque connecté. Prépare-toi à jouer." : Connection == "USB" ? "Dans le casque, choisis Salle PC puis USB." : "Sur le même Wi-Fi, choisis Salle PC dans le casque.", 640, 420, 20, muted, true);
            return;
        }
        var camera = GetViewport().GetCamera3D();
        if (camera != null)
        {
            int used = 0;
            foreach (var p in Game.Players)
            {
                var point = p.HeadPos + Vector3.Up*.32f;
                if (p.IsGhost || camera.IsPositionBehind(point)) continue;
                var screen = (camera.UnprojectPosition(point)-(Size-new Vector2(1280,720)*ratio)*.5f)/ratio;
                if (screen.Y < 126 || screen.Y > 600 || screen.X < 68 || screen.X > 1212) continue;
                var tint = p.Team == Team.Orange ? orange : blue;
                float x = screen.X, y = screen.Y - 7;
                // Écarter les cartouches de deux joueurs alignés sur le même axe de caméra.
                for (int i = 0; i < used; i++)
                    if (Mathf.Abs(labels[i].X-x) < 109 && Mathf.Abs(labels[i].Y-y) < 32)
                    { y = labels[i].Y-34; i = -1; }
                if (y < 110) continue;
                if (y < screen.Y-12) DrawLine(new(x,y+9),new(x,screen.Y),tint,2);
                labels[used++] = new(x,y);
                Bar(x-52,y-15,104,24,dark,5);
                Bar(x-52,y-15,10,24,tint,5);
                Word(NameOf(p),x,y+3,14,paper);
                if (p.HeldBall != null)
                {
                    DrawCircle(new(x+39,y-4),4,ArenaUi.Lime);
                    if (p.Charge01 > .02f) Bar(x-50,y+9,96*p.Charge01,3,ArenaUi.Lime,1);
                }
            }
        }
        if (ShowAddress)
        {
            Bar(340, 128, 600, 40, dark);
            Word(Connection, 640, 156, 20, paper);
        }
        Bar(383, 23, 515, 69, dark);
        Bar(377, 23, 179, 6, orange, 1);
        Bar(724, 23, 179, 6, blue, 1);
        Word("ORANGE", 448, 69, 26, ArenaUi.Orange);
        Word("BLEU", 832, 69, 26, ArenaUi.Blue);
        Word($"{m.RoundsWon[0]}", 523, 75, 38, paper);
        Word($"{m.RoundsWon[1]}", 757, 75, 38, paper);
        Bar(561, 17, 158, 85, ArenaUi.Lime);
        string time = m.Phase switch {
            MatchPhase.Overtime => "PROL.", MatchPhase.RoundEnd => "POINT", MatchPhase.MatchEnd => "FIN",
            MatchPhase.Countdown => $"{Mathf.CeilToInt(Tuning.C.Match.CountdownSeconds - m.PhaseTime)}",
            MatchPhase.Pause => "PAUSE", _ => Scoreboard.Clock(m.RoundTimeLeft)
        };
        Word(time, 640, 66, 42, dark);
        Word($"MANCHE   {m.Round}", 640, 89, 15, dark);
        for (int i = 0; i < 4; i++)
        {
            var p = Game.Players[i];
            float x = i < 2 ? 31 : 1027, y = 589 + (i % 2)*44;
            var col = i < 2 ? orange : blue;
            Bar(x, y, 222, 40, dark);
            Bar(x, y, 14, 40, col);
            Word(NameOf(p), x+73, y+28, 19, paper);
            if (p.HeldBall != null) DrawCircle(new(x+132, y+20), 7, ArenaUi.Lime);
            for (int j = 0; j < 2; j++) Bar(x+152+j*27, y+12, 23, 16, j < p.Hearts ? col : new Color("374960"), 4);
        }
        Bar(534, 641, 212, 36, dark);
        Word($"KO   {m.RoundKo[0]}    /    {m.RoundKo[1]}", 640, 666, 20, paper);
        if (GameClock.Now < until)
        {
            Bar(469, 584, 342, 43, dark);
            Word(action, 640, 614, 21, actionColor);
        }
        Word(Wide ? "ESPACE   •   VUE LARGE" : "ESPACE   •   CAMÉRA AUTO", 640, 701, 13, paper, true);
    }
}
