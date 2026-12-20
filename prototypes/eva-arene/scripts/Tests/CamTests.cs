using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Monte un match Spectacle (4 bots) sans rendu, pour les tests de caméra.</summary>
static class CamRig
{
    public static MatchDirector Match(TestContext t, out List<Player> players)
    {
        BotDriver.ResetNav();
        ShowcaseDirector.ApplyExpressFormat();
        var arena = t.BuildArena();
        players = new List<Player>();
        for (int i = 0; i < 4; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            var p = new Player { Name = $"Joueur{i}", Id = i, Team = team, Slot = i % 2, DisplayName = "B" + i };
            t.Root.AddChild(p);
            p.Teleport(arena.StartMark(team, p.Slot) + new Vector3(0, p.StandingHeight, 0));
            p.Driver = new BotDriver(p) { SkillOverride = Tuning.C.Vitrine.SpectacleSkill, PassBias = 1f };
            players.Add(p);
        }
        var match = new MatchDirector { Name = "Match" };
        t.Root.AddChild(match);
        match.Setup(arena, players);
        match.StartMatch();
        return match;
    }
}

/// <summary>La caméra TV ne reste jamais derrière le décor par rapport à son sujet principal (30 s de match simulé).</summary>
public sealed class TvNeverBehindWallTest : IAreneTest
{
    public string Suite => "cam";
    public string Name => "tv_jamais_derriere_un_mur";

    public IEnumerable Run(TestContext t)
    {
        CamRig.Match(t, out _);
        var tv = new TvCamera { Name = "CameraTV" };
        t.Root.AddChild(tv);
        double end = GameClock.Now + 30.0, blockedSince = -1, worst = 0; int frames = 0, blocked = 0;
        var space = tv.GetWorld3D().DirectSpaceState;
        while (GameClock.Now < end)
        {
            yield return null;
            var f = tv.FocusPoint;
            if (f == null) continue;
            frames++;
            var q = PhysicsRayQueryParameters3D.Create(tv.GlobalPosition, f.Value, Layers.Decor);
            bool hit = space.IntersectRay(q).Count > 0 || BotDriver.Map.SegmentBlocked(tv.GlobalPosition, f.Value);
            if (hit) { blocked++; if (blockedSince < 0) blockedSince = GameClock.Now; worst = System.Math.Max(worst, GameClock.Now - blockedSince); }
            else blockedSince = -1;
        }
        t.Check(frames > 1000, $"la caméra cadre un sujet ({frames} images)");
        t.Check(worst < 0.3, $"jamais masquée plus de 0,3 s d'affilée (pire {worst:F2} s, {blocked}/{frames} images)");
        t.Check(blocked * 50 < frames, $"moins de 2 % d'images masquées ({blocked}/{frames})");
        t.Check(tv.Cuts >= 3, $"le plan change ({tv.Cuts} coupes)");
    }
}

/// <summary>La caméra casque suit la tête du joueur 0, et un allié quand il est KO.</summary>
public sealed class HeadsetFollowsHeadTest : IAreneTest
{
    public string Suite => "cam";
    public string Name => "casque_suit_la_tete";

    public IEnumerable Run(TestContext t)
    {
        CamRig.Match(t, out var players);
        var cam = new HeadsetCam { Name = "CameraCasque" };
        t.Root.AddChild(cam);
        double end = GameClock.Now + 6.0; float worst = 0;
        yield return 1.0;
        while (GameClock.Now < end)
        {
            yield return null;
            worst = Mathf.Max(worst, (cam.GlobalPosition - players[0].HeadPos).Length());
        }
        t.Check(cam.Target == players[0], "la caméra suit le joueur 0");
        t.Check(worst < 0.35f, $"la caméra reste à la tête du joueur 0 (écart max {worst:F2} m)");
        t.Check(Mathf.Abs(cam.Camera.Fov - Tuning.C.Tv.HeadFov) < 0.01f, "champ de vision du casque");
        players[0].Position = PositionState.Ghost;
        yield return 0.3;
        t.Check(cam.Target != null && cam.Target != players[0] && cam.Target.Team == players[0].Team, "joueur 0 KO : on suit un allié");
    }
}
