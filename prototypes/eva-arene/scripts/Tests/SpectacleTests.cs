using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Match spectacle complet (4 bots, vraie carte, MatchDirector) monté comme Main.StartGame, sans rendu : il doit y avoir de l'action en continu.</summary>
public sealed class SpectacleMatchTest : IAreneTest
{
    public string Suite => "integration";
    public string Name => "match_spectacle_150s";

    public IEnumerable Run(TestContext t)
    {
        BotDriver.ResetNav();
        ShowcaseDirector.ApplyExpressFormat();
        var arena = t.BuildArena();
        var players = new List<Player>();
        var bots = new List<BotDriver>();
        for (int i = 0; i < 4; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            var p = new Player { Name = $"Joueur{i}", Id = i, Team = team, Slot = i % 2, DisplayName = "B" + i };
            t.Root.AddChild(p);
            p.Teleport(arena.StartMark(team, p.Slot) + new Vector3(0, p.StandingHeight, 0));
            var d = new BotDriver(p) { SkillOverride = Tuning.C.Vitrine.SpectacleSkill, PassBias = 1f };
            p.Driver = d; players.Add(p); bots.Add(d);
        }
        var stats = new MatchStats { Print = true };
        t.Root.AddChild(stats);
        var match = new MatchDirector { Name = "Match" };
        t.Root.AddChild(match);
        match.Setup(arena, players);
        match.StartMatch();

        var last = new Vector3[4]; var still = new double[4];
        for (int i = 0; i < 4; i++) { last[i] = players[i].HeadPos; }
        var modeTime = new Dictionary<string, int>(); var ballTime = new Dictionary<string, int>(); double next = GameClock.Now + 0.5, end = GameClock.Now + 150.0;
        int lost = 0; string lostWhere = ""; double stuckMax = 0; string stuckWho = "";
        var phaseTime = new Dictionary<MatchPhase, double>(); var phaseEnter = GameClock.Now; var phase = match.Phase;
        float hx = arena.Layout.Size[0] * 0.5f + 3f, hz = arena.Layout.Size[1] * 0.5f + 3f;
        while (GameClock.Now < end)
        {
            yield return null;
            if (match.Phase != phase)
            {
                phaseTime[phase] = (phaseTime.TryGetValue(phase, out var v) ? v : 0) + GameClock.Now - phaseEnter;
                phase = match.Phase; phaseEnter = GameClock.Now;
            }
            foreach (var b in Ball.All)
            {
                var q = b.GlobalPosition;
                if (Mathf.Abs(q.X) > hx || Mathf.Abs(q.Z) > hz || q.Y < -2f || q.Y > 30f) { lost++; lostWhere = $"{q}"; }
            }
            if (match.Phase == MatchPhase.Playing)
            {
                foreach (var d in bots) { var k = d.P.IsGhost ? "Ghost" : d.Mode.ToString() + (d.P.HeldBall != null ? "+balle" : ""); modeTime[k] = (modeTime.TryGetValue(k, out var mv) ? mv : 0) + 1; }
                foreach (var b in Ball.All) { var k = b.State.ToString(); ballTime[k] = (ballTime.TryGetValue(k, out var bv) ? bv : 0) + 1; }
            }
            if (GameClock.Now >= next)
            {
                next += 0.5;
                for (int i = 0; i < 4; i++)
                {
                    var pos = players[i].HeadPos;
                    bool moved = new Vector2(pos.X - last[i].X, pos.Z - last[i].Z).Length() > 0.25f || Mathf.Abs(pos.Y - last[i].Y) > 0.3f;
                    bool excused = match.Phase != MatchPhase.Playing || bots[i].Mode == BotMode.Cover || bots[i].Mode == BotMode.Perch
                                   || bots[i].Act != ThrowAct.None || players[i].IsGhost;
                    if (moved || excused) { still[i] = 0; last[i] = pos; }
                    else { still[i] += 0.5; if (still[i] > stuckMax) { stuckMax = still[i]; stuckWho = $"{bots[i].Describe()} @ {pos}"; } }
                }
            }
        }
        GD.Print(stats.Summary());
        string ph = ""; foreach (var kv in phaseTime) ph += $" {kv.Key}={kv.Value:0}s";
        GD.Print("[Stats] temps par phase :" + ph + $" ; en cours {phase}");
        string mt = ""; foreach (var kv in modeTime) mt += $" {kv.Key}={kv.Value / 72f / 4f:0}s"; GD.Print("[Stats] part du temps par bot :" + mt);
        string bt = ""; foreach (var kv in ballTime) bt += $" {kv.Key}={kv.Value / 72f:0}s"; GD.Print("[Stats] balles (somme) :" + bt);
        t.Check(stats.Rounds >= 1, $"au moins 1 manche terminée ({stats.Rounds})");
        t.Check(stats.Throws >= 30, $"au moins 30 lancers ({stats.Throws})");
        t.Check(stats.Hits >= 4, $"au moins 4 touches ({stats.Hits})");
        t.Check(stats.Catches >= 2, $"au moins 2 attrapes ({stats.Catches})");
        t.Check(lost == 0, $"aucune balle hors carte ({lost} image(s), ex. {lostWhere})");
        t.Check(stuckMax <= 10.0, $"aucun bot bloqué > 10 s ({stuckMax:0.0} s : {stuckWho})");
        t.Check(stats.MaxThrowGap <= 15.0, $"jamais plus de 15 s sans lancer ({stats.MaxThrowGap:0.0} s)");
    }
}
