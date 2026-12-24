using System.Collections;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Canette à lancer (Le Quartier) : deux au plus en jeu ; touche = étourdi sans perte de cœur ; canette secouée =
/// jet sur les adversaires proches ; gardée secouée trop longtemps = explose dans la main ; libre trop longtemps = disparaît.
/// </summary>
public sealed class CanetteALancer : IAreneTest
{
    public string Suite => "match";
    public string Name => "canette_a_lancer_pschitt";

    static void Fire(Ball can, Player from, Player at)
    {
        var start = at.Torso + new Vector3(from.Team == Team.Orange ? -2.2f : 2.2f, 0.1f, 0f);
        can.GlobalPosition = start;
        can.State = BallState.Flying;
        can.LastThrower = from;
        can.ThrownAt = GameClock.Now;
        can.ThrowOrigin = start + (start - at.Torso).Normalized() * 3f;
        can.Velocity = (at.Torso - start).Normalized() * 12f;
    }

    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var C = Tuning.C.Can;
        var s = MT.Make(t);
        var fx = new CanFx { Name = "Canettes" };
        t.Root.AddChild(fx);
        yield return 3.6f;
        t.Check(s.Dir.Phase == MatchPhase.Playing, "le match doit être en jeu");

        // Deux canettes au plus.
        var a = s.Dir.SpawnCan(new Vector3(0, 0.5f, 3f), Vector3.Zero);
        var b = s.Dir.SpawnCan(new Vector3(0.5f, 0.5f, 3f), Vector3.Zero);
        t.Check(a != null && b != null && a.Kind == BallKind.Can, "deux canettes doivent pouvoir sortir");
        t.Check(s.Dir.SpawnCan(new Vector3(1f, 0.5f, 3f), Vector3.Zero) == null, $"pas plus de {C.MaxAlive} canettes à la fois");
        t.Check(s.Dir.NormalBallCount() == MT.Normals(), "une canette ne compte pas comme balle");
        if (a == null || b == null) yield break;

        // Canette normale : la cible est étourdie, garde ses cœurs, la canette disparaît.
        var victim = s.P[2];
        int hearts = victim.Hearts;
        Fire(a, s.P[0], victim);
        yield return 0.4f;
        t.Check(victim.HandsState == HandsState.Stunned, $"la cible doit être étourdie ({victim.HandsState})");
        t.Check(victim.Hearts == hearts, "une canette ne retire jamais de cœur");
        t.Check(!GodotObject.IsInstanceValid(a) || a.IsQueuedForDeletion(), "la canette gicle et disparaît");
        t.Check(fx.Bursts == 1, "un jet de mousse attendu");
        t.Check(victim.SplashedUntil > GameClock.Now, "la victime est marquée aspergée (visable par les bots)");
        yield return C.Stun + 0.3f;
        // Immunité : une deuxième canette juste après ne ré-étourdit pas.
        var again = s.Dir.SpawnCan(new Vector3(0, 0.5f, -3f), Vector3.Zero);
        if (again != null)
        {
            Fire(again, s.P[0], victim);
            yield return 0.4f;
            t.Check(victim.HandsState != HandsState.Stunned, "pas de nouvel étourdissement pendant l'immunité");
        }
        yield return C.Immunity + 0.2f;

        // Canette secouée : tous les adversaires proches sont étourdis, pas le partenaire du lanceur.
        MT.Feet(s.P[3], victim.Torso.X, victim.Torso.Z + 0.9f);
        MT.Feet(s.P[1], victim.Torso.X - 0.6f, victim.Torso.Z - 0.6f);
        yield return null;
        int before = fx.Shakes, bursts = fx.Bursts;
        b.AddShake(0.5f); b.AddShake(0.6f);
        t.Check(b.Shaken && fx.Shakes == before + 2, "deux secousses rendent la canette secouée");
        Fire(b, s.P[0], victim);
        yield return 0.4f;
        t.Check(victim.HandsState == HandsState.Stunned && s.P[3].HandsState == HandsState.Stunned,
            "le jet d'une canette secouée étourdit les deux adversaires proches");
        t.Check(s.P[1].HandsState != HandsState.Stunned, "le partenaire du lanceur n'est pas touché");
        t.Check(victim.Hearts == hearts && s.P[3].Hearts == Tuning.C.Match.Hearts, "aucun cœur perdu");
        t.Check(fx.Bursts == bursts + 1, "un jet attendu pour la canette secouée");
        yield return C.ShakenStun + 0.3f;

        // Gardée secouée trop longtemps : elle explose dans la main. Lâchée, la mèche est en pause (pas remise à zéro).
        var holder = s.P[1];
        if (holder.HeldBall != null) { var held = holder.HeldBall; holder.HeldBall = null; held.Despawn(); }
        yield return null;
        var c = s.Dir.GiveBallInHand(holder, BallKind.Can);
        t.Check(c != null && holder.HeldBall == c, "canette en main");
        if (c == null) yield break;
        c.AddShake(1f);
        yield return C.BurstAfter * 0.6f;
        holder.HeldBall = null; c.Holder = null; c.State = BallState.Loose;
        yield return 1f;
        holder.GiveBall(c, HandSide.Right);
        float left = Mathf.Max(C.BurstAfter * 0.4f, C.RegrabGrace);
        yield return left - 0.4f;
        t.Check(GodotObject.IsInstanceValid(c) && !c.IsQueuedForDeletion(), "lâchée, la mèche se met en pause");
        yield return 0.8f;
        t.Check(!GodotObject.IsInstanceValid(c) || c.IsQueuedForDeletion(), "reprise, la mèche ne repart pas de zéro : elle explose");
        t.Check(holder.HandsState == HandsState.Stunned && holder.HeldBall == null, "le porteur est étourdi, main vide");

        // Seule une canette libre vieillit : tenue longtemps puis lâchée, elle reste ; libre trop longtemps, elle disparaît.
        float life = C.Life;
        C.Life = 1.5f;
        var keeper = s.P[0];
        if (keeper.HeldBall != null) { var held = keeper.HeldBall; keeper.HeldBall = null; held.Despawn(); }
        yield return 0.6f;
        var d = s.Dir.GiveBallInHand(keeper, BallKind.Can);
        t.Check(d != null, "nouvelle canette");
        yield return 2f;
        t.Check(d != null && GodotObject.IsInstanceValid(d) && !d.IsQueuedForDeletion(), "tenue, la canette ne vieillit pas");
        if (d != null) { keeper.HeldBall = null; d.Holder = null; d.State = BallState.Loose; }
        yield return 0.5f;
        t.Check(d != null && GodotObject.IsInstanceValid(d) && !d.IsQueuedForDeletion(), "juste lâchée, elle est encore là");
        yield return 1.5f;
        C.Life = life;
        t.Check(d == null || !GodotObject.IsInstanceValid(d) || d.IsQueuedForDeletion(), "une canette libre disparaît après Can.Life");
        t.Check(Ball.All.All(x => x.Kind != BallKind.Can || x.IsQueuedForDeletion()), "plus aucune canette");

        // Un joueur qui ne marche pas (Test 2 m) se fait apporter la canette devant lui.
        var still = s.P[3];
        still.IsHuman = true; still.Compact = true;
        if (still.HeldBall != null) { var held = still.HeldBall; still.HeldBall = null; held.Despawn(); }
        var e = s.Dir.SpawnCan(still.Torso + new Vector3(-2.5f, -0.6f, 0f), Vector3.Zero, still);
        t.Check(e != null && e.CanFor == still, "canette promise au tireur immobile");
        yield return C.DeliverAfter + 2.5f;
        t.Check(e != null && GodotObject.IsInstanceValid(e) && e.State == BallState.Floating && e.ReservedFor == still &&
            e.GlobalPosition.DistanceTo(still.Torso) < 0.7f, "la canette doit flotter à portée du joueur immobile");
        still.Compact = false; still.IsHuman = false;
    }
}

/// <summary>Cartes sans distributeur : le lanceur central tire aussi des canettes (Can.CannonFirst, puis Can.CannonEvery).</summary>
public sealed class CanetteDuLanceur : IAreneTest
{
    public string Suite => "match";
    public string Name => "canette_tiree_par_le_lanceur";

    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Can.CannonFirst = 0.5f;
        Tuning.C.Can.CannonEvery = 60f;
        var s = MT.Make(t);
        t.Check(!Quartier.Active, "carte de test sans distributeur");
        yield return 3.6f;
        t.Check(s.Dir.Phase == MatchPhase.Playing, "le match doit être en jeu");
        yield return 1.5f;
        t.Check(s.Dir.LiveCans() == 1, $"une canette tirée par le lanceur ({s.Dir.LiveCans()})");
        t.Check(s.Dir.NormalBallCount() <= Tuning.C.Match.MaxBalls, "la canette ne prend pas la place d'une balle");
    }
}
