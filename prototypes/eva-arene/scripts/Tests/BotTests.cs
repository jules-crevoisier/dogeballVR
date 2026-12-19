using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Aides communes aux tests de la suite « bots ».</summary>
static class BotTestKit
{
    public static (Player bot, BotDriver drv) AddBot(TestContext t, Team team, Vector3 feet, float skill = 0.8f)
    {
        BotDriver.ResetNav();
        var p = t.AddPlayer(team, feet, null, 0);
        var d = new BotDriver(p) { SkillOverride = skill, PhaseOverride = MatchPhase.Playing };
        p.Driver = d;
        return (p, d);
    }
}

public sealed class BotNavTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "astar_chemin_libre";
    public IEnumerable Run(TestContext t)
    {
        t.BuildArena(); BotDriver.ResetNav();
        var nav = BotDriver.Nav;
        var from = new Vector3(-5f, 0, 0); var to = new Vector3(5f, 0, 0);
        var (fx, fz) = nav.NearestFree(from); var (tx, tz) = nav.NearestFree(to);
        var path = nav.FindPath(nav.CellCenter(fx, fz), nav.CellCenter(tx, tz));
        for (int zz = 0; zz < nav.H; zz += 2) { var sb = new System.Text.StringBuilder(); for (int xx = 0; xx < nav.W; xx++) sb.Append(nav.IsBlocked(xx, zz) ? '#' : '.'); GD.Print("[AreneTest] MAP " + sb); }
        GD.Print($"[AreneTest] DBG nav {nav.W}x{nav.H} from=({fx},{fz}) to=({tx},{tz}) path={(path==null?-1:path.Count)}");
        t.Check(path != null && path.Count > 0, "A* trouve un chemin d'un coin à l'autre");
        if (path != null) foreach (var w in path) { if (!nav.IsWalkable(w)) { t.Check(false, "point de passage dans un obstacle"); break; } }
        yield return null;
    }
}

public sealed class BotArmPoseTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "pose_arme_et_release";
    public IEnumerable Run(TestContext t)
    {
        t.BuildArena();
        var (bot, drv) = BotTestKit.AddBot(t, Team.Orange, new Vector3(-3, 0, 0));
        t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 0);
        Ball.Spawn(t.Root, bot.Head.Origin + new Vector3(0.3f, -0.9f, 0f));
        bool armed = false, released = false; float speed = 0;
        drv.Released += (h, v, s) => { released = true; speed = v.Length(); };
        float maxSpeed = 0;
        for (int i = 0; i < 72 * 25 && !released; i++)
        {
            yield return null;
            maxSpeed = Mathf.Max(maxSpeed, drv.Speed);
            if (i % 72 == 0 && i < 400) GD.Print($"[AreneTest] DBG {drv.Describe()} bp={Ball.All[0].GlobalPosition} head={bot.HeadPos} hr={bot.HandPos(HandSide.Right)} hl={bot.HandPos(HandSide.Left)} g={bot.Grip[0]}{bot.Grip[1]} crouch={bot.IsCrouched}");
            if (drv.Act == ThrowAct.Aim && !armed)
            {
                var hand = bot.HandPos(drv.ThrowHand); var head = bot.HeadPos;
                float behind = (hand - head).Dot(bot.Gaze);
                if (behind < 0f && hand.Y > head.Y - 0.35f) armed = true;
            }
        }
        t.Check(released, "le bot lance");
        t.Check(armed, "main d'armé derrière le plan de la tête et au-dessus de tête − 0,35 m");
        t.Check(speed >= 11f - 0.05f && speed <= 16f + 0.05f, $"vitesse de Release {speed:0.0} m/s dans 11-16");
        t.Check(maxSpeed < 2f, $"marche {maxSpeed:0.00} m/s < 2");
    }
}

public sealed class BotGripWindowTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "defense_grip_dans_la_fenetre";
    public IEnumerable Run(TestContext t)
    {
        t.BuildArena();
        var (shooter, sd) = BotTestKit.AddBot(t, Team.Orange, new Vector3(-3, 0, 0), 0.8f);
        var (def, dd) = BotTestKit.AddBot(t, Team.Bleu, new Vector3(3, 0, 0), 1.0f);
        Ball.Spawn(t.Root, shooter.Head.Origin + new Vector3(0.3f, -0.9f, 0f));
        double releasedAt = -1, gripAt = -1;
        sd.Released += (h, v, s) => { if (releasedAt < 0) releasedAt = GameClock.Now; };
        for (int i = 0; i < 72 * 25 && (releasedAt < 0 || GameClock.Now - releasedAt < 2.5); i++)
        {
            yield return null;
            if (releasedAt >= 0 && gripAt < 0 && (def.Grip[0] || def.Grip[1])) gripAt = GameClock.Now;
        }
        t.Check(releasedAt >= 0, "le tireur lance");
        t.Check(gripAt >= releasedAt, "le défenseur serre le grip après le lancer");
        t.Check(gripAt < 0 || gripAt - releasedAt <= 2.0, "grip dans le temps de vol");
    }
}

public sealed class BotGhostBandTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "fantome_vers_la_bande";
    public IEnumerable Run(TestContext t)
    {
        t.BuildArena();
        var (bot, drv) = BotTestKit.AddBot(t, Team.Orange, new Vector3(-2, 0, 0));
        t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 0);
        yield return 0.3f;
        bot.Position = PositionState.Ghost;
        var start = bot.Head.Origin;
        yield return 3f;
        t.Check(drv.Mode == BotMode.GhostReturn, "le fantôme est en mode retour vers la bande");
        t.Check(new Vector2(bot.Head.Origin.X - start.X, bot.Head.Origin.Z - start.Z).Length() > 0.5f, "le fantôme s'est déplacé");
    }
}

public sealed class BotAvatarIkTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "avatar_main_ik";
    public IEnumerable Run(TestContext t)
    {
        t.BuildArena();
        var p = t.AddPlayer(Team.Orange, new Vector3(-2, 0, 0));
        var av = AvatarBody.Create(p);
        t.Check(av != null, "l'avatar est créé");
        if (av == null) yield break;
        yield return 0.5f;
        for (int i = 0; i < 20; i++) av.Refresh(1f / 72);
        yield return null;
        foreach (var side in new[] { HandSide.Left, HandSide.Right })
        {
            float d = av.PalmPosition(side).DistanceTo(p.HandPos(side));
            float w = av.WristPosition(side).DistanceTo(p.HandPos(side));
            t.Check(Mathf.Min(d, w) < 0.05f, $"main {side} à {Mathf.Min(d, w) * 100:0.0} cm de la manette (< 5 cm)");
        }
    }
}

public sealed class BotMenuTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "menu_vers_mode";
    public IEnumerable Run(TestContext t)
    {
        var menu = new MenuScreen();
        t.Root.AddChild(menu);
        yield return null;
        GameMode? chosen = null;
        menu.ModeChosen += m => chosen = m;
        menu.Buttons["spectacle"].Press();
        t.Check(chosen == GameMode.Spectacle, "bouton Spectacle → mode Spectacle");
        menu.Buttons["tuto"].Press();
        t.Check(chosen == GameMode.Tuto, "bouton Tuto → mode Tuto");
        menu.Buttons["match"].Press();
        t.Check(chosen == GameMode.Vitrine, "bouton Match → mode Vitrine");
    }
}

public sealed class BotAdaptiveTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "difficulte_adaptative";
    public IEnumerable Run(TestContext t)
    {
        var v = Tuning.C.Vitrine;
        t.Check(AdaptiveDifficulty.TargetSkill(3) < AdaptiveDifficulty.TargetSkill(0), "bots en avance → compétence qui baisse");
        t.Check(AdaptiveDifficulty.TargetSkill(-3) > AdaptiveDifficulty.TargetSkill(0), "bots en retard → compétence qui monte");
        t.Check(AdaptiveDifficulty.TargetSkill(100) >= v.SkillMin && AdaptiveDifficulty.TargetSkill(-100) <= v.SkillMax, "compétence bornée");
        float s = AdaptiveDifficulty.Step(0.5f, 0.2f, 1f);
        t.Check(s < 0.5f && s > 0.2f, "glissement progressif, pas de saut");
        yield return null;
    }
}
