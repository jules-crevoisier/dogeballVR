using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Pilote de test scripté : pose tête + mains (repère local du corps : x droite, y haut, z DERRIÈRE) et boutons, image par image.
/// Les mains sont relatives à la tête et tournent avec le lacet du regard, comme un vrai corps.
/// </summary>
public sealed class ScriptDriver : IPlayerDriver
{
    public Vector3 Head;
    public Vector3 LookDir = Vector3.Right;
    public Vector3 Velocity;                    // déplacement de la tête (m/s)
    public Vector3 HandL = new Vector3(-0.15f, -0.3f, -0.3f), HandR = new Vector3(0.15f, -0.3f, -0.3f);
    public bool GripL, GripR;
    /// <summary>Appelé avant la pose à chaque image (le test y fait évoluer le pilote).</summary>
    public Action<ScriptDriver, Player, double>? Script;

    public void Look(Vector3 dir) => LookDir = dir.Normalized();
    public void LookAtPoint(Vector3 p) => LookDir = (p - Head).Normalized();

    public void Drive(Player p, double dt)
    {
        Script?.Invoke(this, p, dt);
        Head += Velocity * (float)dt;
        Apply(p, dt);
    }

    public void Apply(Player p, double dt)
    {
        var basis = Basis.LookingAt(LookDir, Vector3.Up);
        var flatDir = new Vector3(LookDir.X, 0, LookDir.Z); if (flatDir.LengthSquared() < 1e-4f) flatDir = Vector3.Right;
        var yaw = Basis.LookingAt(flatDir.Normalized(), Vector3.Up);
        p.SetPose(new Transform3D(basis, Head), new Transform3D(yaw, Head + yaw * HandL), new Transform3D(yaw, Head + yaw * HandR), dt);
        p.SetButtons(GripL, GripR, false, false);
    }
}

/// <summary>Aides communes aux tests de combat.</summary>
public static class CT
{
    public const double Dt = 1.0 / 72;

    /// <summary>Joueur dont la tête est en <paramref name="head"/>, regard vers <paramref name="look"/>, piloté par un ScriptDriver.</summary>
    public static (Player p, ScriptDriver d) Mk(TestContext t, Team team, Vector3 head, Vector3 look, int slot = 0)
    {
        var d = new ScriptDriver { Head = head, LookDir = look.Normalized() };
        var p = t.AddPlayer(team, new Vector3(head.X, 0, head.Z), d, slot);
        d.Apply(p, Dt);
        p.Teleport(head);
        d.Apply(p, Dt);
        return (p, d);
    }

    /// <summary>Balle tenue par <paramref name="p"/> dans la main donnée.</summary>
    public static Ball Hold(TestContext t, Player p, HandSide h = HandSide.Right, BallKind kind = BallKind.Normal)
    {
        var b = Ball.Spawn(t.Root, p.HandPos(h), kind);
        p.GiveBall(b, h);
        return b;
    }

    public static void ArmRight(ScriptDriver d) => d.HandR = new Vector3(0.25f, -0.1f, 0.15f);

    /// <summary>Pan de bois : boîte statique couche Decor (centre, taille).</summary>
    public static StaticBody3D Panel(TestContext t, Vector3 center, Vector3 size)
    {
        var body = new StaticBody3D { CollisionLayer = Layers.Decor, CollisionMask = 0, Position = center };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        t.Root.AddChild(body);
        return body;
    }

    /// <summary>Compteurs d'événements de jeu.</summary>
    public sealed class Log
    {
        public int Hits, Caught, Perfect, Disarmed, Parried, Thrown, KO, CounterReady, CounterHit, Overheat, LockBlockedOn, LockChanged, Threat, ThreatEnd;
        public float LastStun; public Player? Stunned, HitVictim, LockedNow;
        public bool LastCaughtPass;
        public List<int> Tiers = new();
        public Log()
        {
            GameEvents.Hit += (v, by, b, at) => { Hits++; HitVictim = v; };
            GameEvents.Caught += (p, from, b, perfect, pass) => { Caught++; if (perfect) Perfect++; LastCaughtPass = pass; };
            GameEvents.Disarmed += p => Disarmed++;
            GameEvents.Parried += (p, b) => Parried++;
            GameEvents.BallThrown += (b, by, tg, tier, pass, counter) => Thrown++;
            GameEvents.KnockedOut += (v, by) => KO++;
            GameEvents.Stunned += (p, s) => { Stunned = p; LastStun = s; };
            GameEvents.CounterReady += (p, th) => CounterReady++;
            GameEvents.CounterHit += (p, v) => CounterHit++;
            GameEvents.Overheat += p => Overheat++;
            GameEvents.ChargeTier += (p, tier) => Tiers.Add(tier);
            GameEvents.LockBlocked += (p, on) => { if (on) LockBlockedOn++; };
            GameEvents.LockChanged += (p, tg) => { LockChanged++; LockedNow = tg; };
            GameEvents.ThreatStarted += (v, by) => Threat++;
            GameEvents.ThreatEnded += (v, by) => ThreatEnd++;
        }
    }

    /// <summary>Duel de base : lanceur orange (0,1.7,0) face à un défenseur bleu à <paramref name="dist"/> m, tête à hauteur de torse du tireur.</summary>
    public static (Player th, ScriptDriver td, Player df, ScriptDriver dd) Duel(TestContext t, float dist)
    {
        var (th, td) = Mk(t, Team.Orange, new Vector3(0, 1.7f, 0), Vector3.Right);
        var (df, dd) = Mk(t, Team.Bleu, new Vector3(dist, 1.7f, 0), Vector3.Left);
        td.LookAtPoint(df.Torso);
        return (th, td, df, dd);
    }

    /// <summary>Arme le bras droit du lanceur et attend <paramref name="seconds"/> (charge).</summary>
    public static IEnumerable ArmAndWait(ScriptDriver td, float seconds)
    {
        ArmRight(td);
        yield return seconds;
    }

    /// <summary>Remplit le geste du lancer : avance la main droite de derrière à devant à ~6 m/s sur 0,1 s, puis lâche.</summary>
    public static IEnumerable Throw(Player th, ScriptDriver td, Vector3 dir, float speed)
    {
        // la main passe devant : charge figée, pas de désarmé immédiat
        for (int i = 0; i < 4; i++)
        {
            td.HandR = td.HandR + new Vector3(0, 0, -0.08f);
            yield return null;
        }
        th.Release(HandSide.Right, dir.Normalized() * speed, Vector3.Zero);
    }
}

// ============================================================================================================
// Armer, verrou, charge
// ============================================================================================================

public sealed class CombatLockF2Test : IAreneTest
{
    public string Suite => "combat";
    public string Name => "verrou_F2_exemple_gdd";
    public IEnumerable Run(TestContext t)
    {
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(-5, 1.7f, 0), Vector3.Right);
        // B1 à 10° et 6 m, B2 à 13° et 3 m : 10 + 3 = 13 contre 13 + 1,5 = 14,5 → B1
        float a1 = Mathf.DegToRad(10), a2 = Mathf.DegToRad(13);
        var (b1, _) = CT.Mk(t, Team.Bleu, new Vector3(-5 + 6 * Mathf.Cos(a1), 2.05f, 6 * Mathf.Sin(a1)), Vector3.Left, 0);
        var (b2, _) = CT.Mk(t, Team.Bleu, new Vector3(-5 + 3 * Mathf.Cos(a2), 2.05f, -3 * Mathf.Sin(a2)), Vector3.Left, 1);
        CT.Hold(t, th);
        yield return null;
        t.Check(th.LockTarget == null, "pas de verrou avant l'armé");
        CT.ArmRight(td);
        yield return 0.15f;
        t.Check(th.Armed, "bras armé");
        t.Check(th.LockTarget == b1, "F2 : B1 (13) bat B2 (14,5)");
        // regarder ailleurs (> 25° pendant 0,2 s) change de cible
        // le regard tourne doucement (mains immobiles dans le monde) : B1 finit à 30° (> 25°), B2 à 7°
        var newLook = new Vector3(Mathf.Cos(Mathf.DegToRad(-20)), 0, Mathf.Sin(Mathf.DegToRad(-20)));
        td.Script = (d, p, dt) => d.LookDir = d.LookDir.Slerp(newLook, 0.08f).Normalized();
        yield return 0.5f;
        t.Check(th.LockTarget == b2 || th.LockTarget == b1, "verrou conservé pendant le virage");
        yield return 1.0f;
        t.Check(th.LockTarget == b2, "regard sur B2 : le verrou change de cible");
    }
}

public sealed class CombatSpeedF3Test : IAreneTest
{
    public string Suite => "combat";
    public string Name => "vitesse_F3_exemples_gdd";
    public IEnumerable Run(TestContext t)
    {
        t.Near(ThrowMath.LockedSpeed(15f, 0, 10f), 13f, 0.01f, "geste 15, palier 0, 10 m");
        t.Near(ThrowMath.LockedSpeed(15f, 2, 10f), 15.6f, 0.01f, "palier 2");
        t.Near(ThrowMath.LockedSpeed(15f, 3, 10f), 16.9f, 0.01f, "palier 3");
        t.Near(ThrowMath.LockedSpeed(15f, 2, 4f), 8.89f, 0.02f, "palier 2 à 4 m : d / t_min");
        t.Near(10f / ThrowMath.LockedSpeed(15f, 2, 10f), 0.64f, 0.01f, "temps de vol 0,64 s");
        t.Near(ThrowMath.LockedSpeed(5f, 0, 20f), 8f, 0.01f, "un geste mou est relevé à 8 m/s");
        // via un vrai lâcher : palier 2 chargé 1 s, cible à 10 m
        var (th, td, df, dd) = CT.Duel(t, 10f);
        var b = CT.Hold(t, th);
        yield return null;
        CT.ArmRight(td);
        yield return 1.05f;
        t.Check(th.ChargeTier == 2, "palier 2 après 1 s");
        float dTarget = (df.Torso - b.GlobalPosition).Length();
        th.Release(HandSide.Right, Vector3.Right * 15f, Vector3.Zero);
        t.Check(b.Target == df, "balle verrouillée sur le défenseur");
        t.Near(b.Velocity.Length(), Mathf.Min(15.6f, dTarget / 0.45f), 0.05f, "vitesse au lâcher F3");
        t.Check(b.Tier == 2, "palier 2 à la balle");
    }
}

public sealed class CombatArmHysteresisTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "arme_hysteresis_et_suivi";
    public IEnumerable Run(TestContext t)
    {
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 0), Vector3.Right);
        CT.Hold(t, th);
        yield return 0.1f;
        t.Check(!th.Armed, "main devant : pas armé");
        td.HandR = new Vector3(0.25f, -0.5f, 0.15f);   // derrière mais sous tête − 0,35 m (penché en avant)
        yield return 0.1f;
        t.Check(!th.Armed, "trop bas : pas armé");
        td.HandR = new Vector3(0.25f, -0.1f, 0.03f);   // 3 cm derrière : pas assez
        yield return 0.1f;
        t.Check(!th.Armed, "3 cm derrière : pas armé");
        td.HandR = new Vector3(0.25f, -0.1f, 0.06f);
        yield return 0.1f;
        t.Check(th.Armed, "6 cm derrière : armé");
        td.HandR = new Vector3(0.25f, -0.1f, -0.10f);  // 10 cm devant : hystérésis
        yield return 0.3f;
        t.Check(th.Armed, "10 cm devant : toujours armé (hystérésis 15 cm)");
        td.HandR = new Vector3(0.25f, -0.1f, -0.20f);
        yield return 0.05f;
        t.Check(th.Armed, "20 cm devant depuis 0,05 s : encore armé (0,1 s requis)");
        yield return 0.1f;
        t.Check(!th.Armed, "20 cm devant depuis 0,15 s : désarmé");
        // perte de suivi : gardé 0,5 s
        CT.ArmRight(td);
        yield return 0.1f;
        t.Check(th.Armed, "ré-armé");
        th.HandTracked[1] = false;
        yield return 0.3f;
        t.Check(th.Armed, "suivi perdu 0,3 s : armé");
        yield return 0.4f;
        t.Check(!th.Armed, "suivi perdu 0,7 s : désarmé");
    }
}

public sealed class CombatChargeOverheatTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "charge_paliers_surchauffe_feinte";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 0), Vector3.Right);
        CT.Hold(t, th);
        yield return null;
        CT.ArmRight(td);
        yield return 0.3f;
        t.Check(th.ChargeTier == 0, "palier 0 à 0,3 s");
        yield return 0.4f;
        t.Check(th.ChargeTier == 1, "palier 1 à 0,7 s");
        yield return 0.4f;
        t.Check(th.ChargeTier == 2, "palier 2 à 1,1 s (jamais 3 par la charge)");
        yield return 1.0f;
        t.Check(th.ChargeTier == 2 && log.Overheat == 0, "palier 2 tenu 1 s : pas encore de surchauffe");
        yield return 0.7f;
        t.Check(log.Overheat == 1, "surchauffe après 1,5 s au palier 2");
        t.Check(th.ChargeTier == 1, "retombe au palier 1");
        t.Check(log.Tiers.Contains(2) && log.Tiers.Contains(1), "événements ChargeTier 1 et 2");
        // charge figée par le geste vers l'avant
        td.HandR = new Vector3(0.25f, -0.1f, 0.15f);
        yield return 0.1f;
        int before = th.ChargeTier;
        for (int i = 0; i < 4; i++) { td.HandR += new Vector3(0, 0, -0.04f); yield return null; }   // ~2,9 m/s vers l'avant
        yield return 0.4f;
        t.Check(th.ChargeTier == before, "charge figée dès que la main part vers l'avant");
        // feinte : on dépasse le plan, désarmé, sans lâcher → charge à 0
        td.HandR = new Vector3(0.25f, -0.1f, -0.4f);
        yield return 0.6f;
        t.Check(!th.Armed && th.ChargeTier == 0, "feinte : charge remise à 0");
        t.Check(log.Thrown == 0, "aucun lancer");
    }
}

public sealed class CombatLockBlockedTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "verrou_coupe_par_pan_de_bois";
    public IEnumerable Run(TestContext t)
    {
        // z = 3,4 : entre la terrasse sud (z ≤ 3,0 + rayon du corps 0,3) et la limite de zone (4,0 - marge 0,5) de la vraie carte.
        var log = new CT.Log();
        t.BuildArena();
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(-6, 2.05f, 3.4f), Vector3.Right);
        var (df, _) = CT.Mk(t, Team.Bleu, new Vector3(-1, 2.05f, 3.4f), Vector3.Left);
        var panel = CT.Panel(t, new Vector3(-3.5f, 1.5f, 3.4f), new Vector3(0.35f, 3f, 2f));
        var b = CT.Hold(t, th);
        yield return null; yield return null;
        CT.ArmRight(td);
        yield return 0.3f;
        t.Check(log.LockBlockedOn >= 1, "événement LockBlocked : un pan de bois coupe le verrou");
        t.Check(th.LockBlocked, "joueur.LockBlocked vrai");
        th.Release(HandSide.Right, Vector3.Right * 15f, Vector3.Zero);
        t.Check(b.Target == null, "balle non verrouillée (physique pure)");
        yield return 0.5f;
        t.Check(log.Hits == 0 && df.Hearts == 2, "le pan de bois protège la cible");
        t.Check(b.GlobalPosition.X < -3.2f, "balle arrêtée devant le pan");
    }
}

// ============================================================================================================
// Vol : toucher, esquiver, décor
// ============================================================================================================

public sealed class CombatHitWalkingTargetTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "verrouillee_touche_cible_qui_marche";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(-5, 2.05f, 0), Vector3.Right);
        var (df, dd) = CT.Mk(t, Team.Bleu, new Vector3(3, 2.05f, 0), Vector3.Left);
        dd.Velocity = new Vector3(0, 0, 1.4f);
        td.LookAtPoint(df.Torso);
        var b = CT.Hold(t, th);
        yield return null;
        CT.ArmRight(td);
        yield return 0.2f;
        t.Check(th.LockTarget == df, "verrou sur la cible");
        th.Release(HandSide.Right, (df.Torso - b.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.2f;
        t.Check(log.Hits == 1 && log.HitVictim == df, "la balle verrouillée touche la cible qui marche");
        t.Check(df.Hearts == 1, "un cœur de moins");
        t.Check(b.State == BallState.Loose, "la balle devient libre après la touche");
        t.Check(log.ThreatEnd == log.Threat && log.Threat >= 1, "alerte de menace terminée");
    }
}

public sealed class CombatSidestepTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "pas_de_cote_de_0_5m_dans_les_0_3_dernieres_s";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(-5, 2.05f, 0), Vector3.Right);
        var (df, dd) = CT.Mk(t, Team.Bleu, new Vector3(3, 2.05f, 0), Vector3.Left);
        td.LookAtPoint(df.Torso);
        var b = CT.Hold(t, th);
        bool stepped = false; float stepT = 0;
        dd.Script = (d, p, dt) =>
        {
            if (!stepped && b.State == BallState.Flying)
            {
                float tRest = (df.Torso - b.GlobalPosition).Length() / Mathf.Max(b.Velocity.Length(), 1f);
                if (tRest <= 0.28f) { stepped = true; stepT = 0; d.Velocity = new Vector3(0, 0, 5f); }
            }
            if (stepped) { stepT += (float)dt; if (stepT >= 0.1f) d.Velocity = Vector3.Zero; }
        };
        yield return null;
        CT.ArmRight(td);
        yield return 0.2f;
        th.Release(HandSide.Right, (df.Torso - b.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.0f;
        t.Check(stepped, "le pas de côté a eu lieu");
        t.Check(log.Hits == 0 && df.Hearts == 2, "un pas de côté de 0,5 m dans les 0,3 dernières s fait rater");
    }
}

public sealed class CombatDecorStopsBallTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "decor_arrete_balle_a_19ms_test_balaye";
    public IEnumerable Run(TestContext t)
    {
        CT.Panel(t, new Vector3(5f, 1.5f, 0), new Vector3(0.35f, 3f, 6f));   // un pan de bois de 0,35 m (face avant x = 4,825)
        yield return null; yield return null;
        var balls = new List<Ball>();
        for (int i = 0; i < 9; i++)
        {
            // départs décalés d'un neuvième de pas (0,26 m) : chaque phase par rapport au pan est testée
            var b = Ball.Spawn(t.Root, new Vector3(i * 0.03f - 0.2f, 1.5f, -1.5f + i * 0.35f));
            b.State = BallState.Flying; b.Velocity = new Vector3(19f, 0, 0); b.ThrowOrigin = b.GlobalPosition; b.ThrownAt = GameClock.Now;
            balls.Add(b);
        }
        float maxX = -99;
        for (int f = 0; f < 60; f++)
        {
            yield return null;
            foreach (var b in balls) if (GodotObject.IsInstanceValid(b)) maxX = Mathf.Max(maxX, b.GlobalPosition.X);
        }
        t.Check(maxX < 4.83f, $"aucune balle ne traverse le pan (x max {maxX:0.###})");
        t.Check(maxX > 4.5f, "elles ont bien atteint le pan");

        // balle verrouillée (contre à 19 m/s) derrière un pan : arrêtée, la cible n'est pas touchée
        var log = new CT.Log();
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(0, 2.05f, 5f), Vector3.Right);
        var (df, dd) = CT.Mk(t, Team.Bleu, new Vector3(9, 2.05f, 5f), Vector3.Left);
        CT.Panel(t, new Vector3(5f, 1.5f, 5f), new Vector3(0.35f, 3f, 3f));
        var b2 = CT.Hold(t, th);
        yield return null; yield return null;
        th.CounterTarget = df; th.CounterUntil = GameClock.Now + 1.5;
        th.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Near(b2.Velocity.Length(), 19f, 0.1f, "contre à 19 m/s fixes");
        float max2 = -99;
        for (int f = 0; f < 60; f++) { yield return null; max2 = Mathf.Max(max2, b2.GlobalPosition.X); }
        t.Check(max2 < 4.83f && log.Hits == 0, "la balle verrouillée à 19 m/s est arrêtée par le pan, la cible est à l'abri");
    }
}

public sealed class CombatIntangibleSlowdownTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "intangible_1_2m_et_ralentissement";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        // adversaire collé à 0,8 m : pas de verrou, la balle le traverse sans le toucher et sans ralentir
        var (th, td) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 0), Vector3.Right);
        var (df, _) = CT.Mk(t, Team.Bleu, new Vector3(0.8f, 1.7f, 0), Vector3.Left);
        td.HandR = new Vector3(0.25f, -0.3f, -0.3f);
        var b = CT.Hold(t, th);
        yield return null;
        th.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Check(b.Target == null, "pas de verrou sous 1,2 m");
        t.Near(b.Velocity.Length(), 12f, 0.05f, "pas de ralentissement pour un adversaire à moins de 1,2 m");
        yield return 0.3f;
        t.Check(log.Hits == 0 && df.Hearts == 2, "balle intangible sur son premier 1,2 m : aucun coup imparable");
        t.Check(b.GlobalPosition.X > 1.5f, "la balle a traversé l'avatar");

        // adversaire à 3 m dans l'axe, lancer non armé : v = d / 0,45
        var (th2, td2) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 6f), Vector3.Right);
        var (df2, _) = CT.Mk(t, Team.Bleu, new Vector3(3f, 1.7f, 6f), Vector3.Left);
        var b2 = CT.Hold(t, th2);
        yield return null;
        th2.Release(HandSide.Right, Vector3.Right * 15f, Vector3.Zero);
        float d = (df2.Torso - b2.ThrowOrigin).Length();
        t.Near(b2.Velocity.Length(), d / 0.45f, 0.05f, "balle non verrouillée ralentie : d / t_min");
        t.Check(b2.Target == null, "lancer sans armé : physique pure");

        // armé mais geste mou (< 8 m/s) : jamais verrouillé
        var (th3, td3) = CT.Mk(t, Team.Orange, new Vector3(0, 2.05f, -6f), Vector3.Right);
        var (df3, _) = CT.Mk(t, Team.Bleu, new Vector3(6f, 2.05f, -6f), Vector3.Left);
        var b3 = CT.Hold(t, th3);
        yield return null;
        CT.ArmRight(td3);
        yield return 0.2f;
        t.Check(th3.LockTarget == df3, "verrou posé");
        th3.Release(HandSide.Right, Vector3.Right * 6f, Vector3.Zero);
        t.Check(b3.Target == null, "< 8 m/s : jamais verrouillée");
        // geste à plus de 60° de la cible : verrou perdu
        var b4 = CT.Hold(t, th3);
        yield return null;
        CT.ArmRight(td3);
        yield return 0.2f;
        th3.Release(HandSide.Right, new Vector3(0, 0, 1f) * 14f, Vector3.Zero);
        t.Check(b4.Target == null, "geste à 90° de la cible : physique pure");
    }
}

// ============================================================================================================
// Défense
// ============================================================================================================

/// <summary>Scénario de lancer : le lanceur verrouille et lâche, le défenseur ferme son grip quand la balle est à <c>lead</c> s de lui.</summary>
public static class DefenseScenario
{
    public static IEnumerable Run(TestContext t, CT.Log log, Player th, ScriptDriver td, Player df, ScriptDriver dd, float charge, float lead, bool twoHands, bool oneHand, Ball? ball = null, float gesture = 15f)
    {
        ball ??= CT.Hold(t, th);
        bool closed = false;
        dd.Script = (d, p, dt) =>
        {
            if (!closed && ball.State == BallState.Flying)
            {
                float tRest = ball.GlobalPosition.DistanceTo(p.HandPos(HandSide.Right)) / Mathf.Max(ball.Velocity.Length(), 1f);
                if (tRest <= lead) { closed = true; d.GripR = oneHand || twoHands; d.GripL = twoHands; }
            }
        };
        yield return null;
        CT.ArmRight(td);
        yield return charge;
        th.Release(HandSide.Right, (df.Torso - ball.GlobalPosition).Normalized() * gesture, Vector3.Zero);
        yield return 1.2f;
    }
}

public sealed class CombatCatchTimingTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "attrape_parfaite_normale_trop_tot";
    public IEnumerable Run(TestContext t)
    {
        // parfaite : grip fermé 0,15 s avant l'impact
        var log = new CT.Log();
        var (th, td, df, dd) = CT.Duel(t, 9f);
        var b = CT.Hold(t, th);
        foreach (var x in DefenseScenario.Run(t, log, th, td, df, dd, 0.1f, 0.15f, false, true, b)) yield return x;
        t.Check(log.Caught == 1 && log.Perfect == 1, "attrape parfaite");
        t.Check(df.HeldBall == b && b.Tier == 1, "la balle est en main, +1 palier (parfaite)");
        t.Near(log.LastStun, 1.7f, 0.001f, "étourdi 1,7 s");
        t.Check(log.Hits == 0 && df.Hearts == 2, "aucune touche");
        t.Check(df.CounterTarget == th, "contre ouvert sur le lanceur");
        t.Check(log.CounterReady == 1, "événement CounterReady");

        // normale : 0,35 s avant l'impact
        var log2 = new CT.Log();
        var (th2, td2) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 20), Vector3.Right);
        var (df2, dd2) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 20), Vector3.Left);
        td2.LookAtPoint(df2.Torso);
        var b2 = CT.Hold(t, th2);
        foreach (var x in DefenseScenario.Run(t, log2, th2, td2, df2, dd2, 0.1f, 0.35f, false, true, b2)) yield return x;
        t.Check(log2.Caught == 1 && log2.Perfect == 0, "attrape normale (pas parfaite)");
        t.Near(log2.LastStun, 1.2f, 0.001f, "étourdi 1,2 s");
        t.Check(df2.HeldBall == b2 && b2.Tier == 0, "palier 0");

        // trop tôt : 0,7 s avant l'impact → fenêtre écoulée, désarmé, le coup est pris
        var log3 = new CT.Log();
        var (th3, td3) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 40), Vector3.Right);
        var (df3, dd3) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 40), Vector3.Left);
        td3.LookAtPoint(df3.Torso);
        var b3 = CT.Hold(t, th3);
        foreach (var x in DefenseScenario.Run(t, log3, th3, td3, df3, dd3, 0.1f, 0.7f, false, true, b3)) yield return x;
        t.Check(log3.Caught == 0, "trop tôt : pas d'attrape");
        t.Check(log3.Disarmed >= 1, "désarmé");
        t.Check(log3.Hits == 1 && df3.Hearts == 1, "le coup est pris (désarmé 0,6 s, la balle touche à coup sûr)");
    }
}

public sealed class CombatDisarmedWindowTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "desarme_0_6s_et_fenetre_0_45s";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (df, dd) = CT.Mk(t, Team.Bleu, new Vector3(0, 1.7f, 0), Vector3.Right);
        yield return null;
        dd.GripR = true;
        yield return 0.2f;
        t.Check(df.HandsState == HandsState.Guard && df.GuardOpen, "fenêtre ouverte : Garde");
        yield return 0.3f;
        t.Check(log.Disarmed == 1 && df.HandsState == HandsState.Disarmed, "0,45 s sans balle : désarmé (garder serré ne prolonge pas)");
        t.Check(!df.HandsActive, "mains inactives");
        t.Check(df.CatchReady01 < 1f, "la montre se remplit");
        yield return 0.65f;
        t.Check(df.HandsState != HandsState.Disarmed && df.HandsActive, "désarmé 0,6 s seulement");
        t.Near(df.CatchReady01, 1f, 0.001f, "recharge pleine");
    }
}

public sealed class CombatTwoHandsTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "deux_mains_exigees_au_palier_2";
    public IEnumerable Run(TestContext t)
    {
        // une main sur une balle chargée (palier 2) : raté
        var log = new CT.Log();
        var (th, td, df, dd) = CT.Duel(t, 9f);
        var b = CT.Hold(t, th);
        foreach (var x in DefenseScenario.Run(t, log, th, td, df, dd, 1.05f, 0.15f, false, true, b)) yield return x;
        t.Check(b.Tier == 2 || log.Hits == 1, "balle de palier 2");
        t.Check(log.Caught == 0, "une main ne suffit pas au palier 2");
        t.Check(log.Hits == 1 && df.Hearts == 1, "le coup est pris");
        t.Check(log.Disarmed == 1, "désarmé");

        // deux mains (grips simultanés, mains à 30 cm) : attrapée, parfaite possible
        var log2 = new CT.Log();
        var (th2, td2) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 20), Vector3.Right);
        var (df2, dd2) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 20), Vector3.Left);
        td2.LookAtPoint(df2.Torso);
        var b2 = CT.Hold(t, th2);
        foreach (var x in DefenseScenario.Run(t, log2, th2, td2, df2, dd2, 1.05f, 0.15f, true, false, b2)) yield return x;
        t.Check(log2.Caught == 1 && log2.Perfect == 1, "deux mains : attrape parfaite d'une balle chargée");
        t.Check(df2.HeldBall == b2 && b2.Tier == 1, "tenue au palier 1 (parfaite)");

        // deux mains sur une balle de palier 0 : attrapée mais jamais parfaite
        var log3 = new CT.Log();
        var (th3, td3) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 40), Vector3.Right);
        var (df3, dd3) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 40), Vector3.Left);
        td3.LookAtPoint(df3.Torso);
        var b3 = CT.Hold(t, th3);
        foreach (var x in DefenseScenario.Run(t, log3, th3, td3, df3, dd3, 0.1f, 0.1f, true, false, b3)) yield return x;
        t.Check(log3.Caught == 1 && log3.Perfect == 0, "deux mains au palier 0 : attrapée, jamais parfaite");
    }
}

public sealed class CombatStunCounterTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "etourdi_et_contre_a_19ms";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (th, td, df, dd) = CT.Duel(t, 9f);
        var b = CT.Hold(t, th);
        foreach (var x in DefenseScenario.Run(t, log, th, td, df, dd, 0.1f, 0.15f, false, true, b)) { yield return x; if (log.Caught == 1) break; }
        t.Check(log.Caught == 1, "attrape");
        t.Check(th.HandsState == HandsState.Stunned && !th.HandsActive, "le lanceur est étourdi");
        // le renvoi est un contre : 19 m/s, verrouillé sur le lanceur étourdi, malgré une balle de palier 0
        dd.GripR = false;
        yield return 0.1f;
        var hand = df.HeldHand;
        float tStart = (float)GameClock.Now;
        df.Release(hand, (th.Torso - df.HandPos(hand)).Normalized() * 11f, Vector3.Zero);
        t.Check(b.IsCounter && b.Target == th, "contre verrouillé sur le lanceur");
        t.Near(b.Velocity.Length(), 19f, 0.05f, "19 m/s fixes");
        yield return 0.8f;
        t.Check(log.Hits == 1 && log.HitVictim == th && th.Hearts == 1, "le contre touche le lanceur étourdi");
        t.Check(log.CounterHit == 1, "événement CounterHit");
        // l'étourdi ne peut pas lancer
        var b2 = CT.Hold(t, th);
        th.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Check(th.HeldBall == b2 && b2.State == BallState.Held, "étourdi : il garde la balle, impossible de lancer");
    }
}

public sealed class CombatPassTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "passe_guidee_arrive_dans_les_mains";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (a1, d1) = CT.Mk(t, Team.Orange, new Vector3(-3, 1.7f, 0), Vector3.Right);
        var (a2, d2) = CT.Mk(t, Team.Orange, new Vector3(3, 1.7f, 0), Vector3.Left, 1);
        d1.LookAtPoint(a2.Torso);
        var b = CT.Hold(t, a1);
        yield return null;
        CT.ArmRight(d1);
        yield return 0.2f;
        t.Check(a1.LockTarget == a2, "regarder un coéquipier : passe verrouillée");
        a1.Release(HandSide.Right, (a2.Torso - b.GlobalPosition).Normalized() * 14f, Vector3.Zero);
        t.Check(b.IsPass, "c'est une passe");
        t.Near(b.Velocity.Length(), 10f, 1.5f, "vitesse de passe plafonnée (6-10 m/s)");
        t.Check(b.Tier <= 1, "une passe ne dépasse jamais le palier 1");
        bool early = false;
        d2.Script = (d, p, dt) =>
        {
            if (!early && b.State == BallState.Flying && b.GlobalPosition.DistanceTo(p.HandPos(HandSide.Right)) < 2.0f) { early = true; d.GripR = true; }   // grip trop tôt
        };
        yield return 1.2f;
        t.Check(a2.HeldBall == b, "la passe arrive dans les mains");
        t.Check(log.Caught == 1 && log.LastCaughtPass, "événement Caught (passe)");
        t.Check(log.Disarmed == 0 && a2.HandsState != HandsState.Disarmed, "un grip trop tôt ne désarme pas");
        t.Check(a1.HandsState != HandsState.Stunned, "le passeur n'est pas étourdi");
        t.Check(log.Hits == 0, "une passe ne touche personne");

        // passe décisive : relance dans la seconde, verrou immédiat (cône 30°) sans armer
        var (e1, de1) = CT.Mk(t, Team.Bleu, new Vector3(8, 2.05f, 0), Vector3.Left);
        t.Check(a2.RelayReady, "reprise de volée disponible après réception");
        d2.Script = null; d2.GripR = false;
        d2.LookAtPoint(e1.Torso);
        yield return 0.05f;
        t.Check(a2.LockTarget == e1, "passe décisive : verrou immédiat sans armer");
        var hd = a2.HeldHand;
        a2.Release(hd, (e1.Torso - a2.HandPos(hd)).Normalized() * 14f, Vector3.Zero);
        t.Check(b.Target == e1, "balle verrouillée sur l'adversaire sans armé ni charge");
        t.Check(b.Tier == 2 && !a2.RelayReady, "relance immédiate au palier 2 et bonus consommé");
    }
}

public sealed class CombatParryTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "parade_a_la_paume_et_punition";
    public IEnumerable Run(TestContext t)
    {
        // parade : la main avance vers la balle à > 1,5 m/s
        var log = new CT.Log();
        var (th, td, df, dd) = CT.Duel(t, 9f);
        var b = CT.Hold(t, th);
        bool moving = false;
        dd.HandR = new Vector3(0.15f, -0.3f, -0.1f);
        dd.Script = (d, p, dt) =>
        {
            if (!moving && b.State == BallState.Flying && b.GlobalPosition.DistanceTo(p.HandPos(HandSide.Right)) < 3.2f) moving = true;
            if (moving) d.HandR += new Vector3(0, 0, -0.05f);     // ~3,6 m/s vers l'avant (vers la balle)
        };
        yield return null;
        CT.ArmRight(td);
        yield return 0.1f;
        th.Release(HandSide.Right, (df.Torso - b.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.0f;
        t.Check(log.Parried == 1, "parade à la paume");
        t.Check(log.Hits == 0 && df.Hearts == 2, "la parade évite le coup");
        t.Check(log.Caught == 0 && log.Disarmed == 0, "ni attrape ni désarmé");
        t.Check(b.State == BallState.Loose && df.HeldBall == null, "la balle est déviée, pas gagnée");
        t.Check(th.HandsState != HandsState.Stunned, "la parade n'étourdit personne");

        // punition : une paume qui balaie sans toucher quand une balle adverse passe à < 1 m
        var log2 = new CT.Log();
        var (th2, td2) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 20), Vector3.Right);
        var (df2, dd2) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 20), Vector3.Left);
        td2.LookAtPoint(df2.Torso);
        var b2 = CT.Hold(t, th2);
        bool moving2 = false;
        dd2.HandR = new Vector3(0.85f, -0.3f, -0.1f);      // à 0,85 m de l'axe : à moins de 1 m mais hors du volume de la main
        dd2.Script = (d, p, dt) =>
        {
            if (!moving2 && b2.State == BallState.Flying && b2.GlobalPosition.DistanceTo(p.HandPos(HandSide.Right)) < 3.2f) moving2 = true;
            if (moving2) d.HandR += new Vector3(0, 0, -0.04f);
        };
        yield return null;
        CT.ArmRight(td2);
        yield return 0.1f;
        th2.Release(HandSide.Right, (df2.Torso - b2.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.0f;
        t.Check(log2.Parried == 0, "rien à parer");
        t.Check(log2.Disarmed >= 1, "paume qui balaie sans toucher : désarmé 0,6 s");
        t.Check(log2.Hits == 1, "le coup est pris");

        // en dehors de toute balle, bouger les mains ne coûte rien
        var log3 = new CT.Log();
        var (th3, td3) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 40), Vector3.Right);
        var (df3, dd3) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 40), Vector3.Left);
        dd3.Script = (d, p, dt) => d.HandR += new Vector3(0, 0, -0.05f * Mathf.Sign(Mathf.Sin((float)GameClock.Now * 8f)));
        yield return 1.0f;
        t.Check(log3.Disarmed == 0, "bras qui se balancent sans balle : jamais puni");
    }
}

public sealed class CombatKnockOutTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "ko_fantome_balle_lachee_et_pickup";
    public IEnumerable Run(TestContext t)
    {
        var log = new CT.Log();
        var (th, td, df, dd) = CT.Duel(t, 8f);
        df.Hearts = 1;
        var held = CT.Hold(t, df, HandSide.Left);
        var b = CT.Hold(t, th);
        yield return null;
        CT.ArmRight(td);
        yield return 0.2f;
        th.Release(HandSide.Right, (df.Torso - b.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.0f;
        t.Check(log.Hits == 1 && log.KO == 1, "touché au dernier cœur : KnockedOut");
        t.Check(df.Position == PositionState.Ghost && df.Hearts == 0, "fantôme");
        t.Check(df.HeldBall == null && held.State == BallState.Loose, "la balle tenue est lâchée");
        // fantôme intouchable, mains coupées
        t.Check(!df.Touchable && !df.HandsActive, "fantôme : intouchable, mains coupées");

        // ramassage d'une balle libre à < 0,3 m : sans recharge ; réservée à l'adversaire : refusé
        var (p, d) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 30), Vector3.Right);
        var free = Ball.Spawn(t.Root, p.HandPos(HandSide.Right) + new Vector3(0.1f, 0, 0));
        free.State = BallState.Loose;
        free.Reserve(df, 2f);
        yield return null;
        d.GripR = true;
        yield return 0.1f;
        t.Check(p.HeldBall == null, "balle réservée pour l'autre équipe : ramassage refusé");
        d.GripR = false; yield return 1.2f;      // fenêtre écoulée et désarmé terminé
        free.ReservedFor = null;
        free.State = BallState.Loose; free.GlobalPosition = p.HandPos(HandSide.Right) + new Vector3(0.1f, 0, 0);
        d.GripR = true;
        yield return 0.1f;
        t.Check(p.HeldBall == free, "balle libre ramassée");
        yield return 0.8f;
        t.Check(p.HandsState != HandsState.Disarmed, "un ramassage n'ouvre aucune fenêtre d'attrape et ne désarme pas");
    }
}

public sealed class CombatBombShieldPerchTest : IAreneTest
{
    public string Suite => "combat";
    public string Name => "bombe_deux_mains_bouclier_et_perche";
    public IEnumerable Run(TestContext t)
    {
        Ball? exploded = null; Player? shielded = null;
        Ball.BombDetonate = (b, at) => exploded = b;
        Ball.ShieldHit = (p, b) => shielded = p;
        var log = new CT.Log();
        // bombe à une main : elle explose
        var (th, td, df, dd) = CT.Duel(t, 9f);
        var bomb = CT.Hold(t, th, HandSide.Right, BallKind.Bomb);
        foreach (var x in DefenseScenario.Run(t, log, th, td, df, dd, 0.1f, 0.15f, false, true, bomb)) yield return x;
        t.Check(exploded == bomb, "bombe prise à une main : elle explose (BombDetonate)");
        t.Check(log.Caught == 0, "pas d'attrape");
        exploded = null;
        // bombe à deux mains : prise (jamais parfaite)
        var log2 = new CT.Log();
        var (th2, td2) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 20), Vector3.Right);
        var (df2, dd2) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 20), Vector3.Left);
        td2.LookAtPoint(df2.Torso);
        var bomb2 = CT.Hold(t, th2, HandSide.Right, BallKind.Bomb);
        foreach (var x in DefenseScenario.Run(t, log2, th2, td2, df2, dd2, 0.1f, 0.15f, true, false, bomb2)) yield return x;
        t.Check(exploded == null && log2.Caught == 1 && log2.Perfect == 0, "bombe à deux mains : prise, jamais parfaite");
        t.Check(df2.HandsState == HandsState.BombCarrier, "porteur de bombe");

        // bouclier : dévie tout (même sans geste)
        var log3 = new CT.Log();
        var (th3, td3) = CT.Mk(t, Team.Orange, new Vector3(0, 1.7f, 40), Vector3.Right);
        var (df3, dd3) = CT.Mk(t, Team.Bleu, new Vector3(9, 1.7f, 40), Vector3.Left);
        df3.ActiveItem = ItemKind.Shield;
        dd3.HandL = new Vector3(-0.1f, -0.3f, -0.3f);
        td3.LookAtPoint(df3.Torso);
        var b3 = CT.Hold(t, th3);
        yield return null;
        CT.ArmRight(td3);
        yield return 0.1f;
        th3.Release(HandSide.Right, (df3.Torso - b3.GlobalPosition).Normalized() * 15f, Vector3.Zero);
        yield return 1.0f;
        t.Check(shielded == df3, "le bouclier dévie la balle (ShieldHit)");
        t.Check(log3.Hits == 0 && df3.Hearts == 2, "aucun dégât");

        // perché : +1 palier sur le premier tir de chaque montée
        var (pp, pd) = CT.Mk(t, Team.Orange, new Vector3(0, 4.1f, -30), Vector3.Right);
        pp.Level = 2;
        var pb = CT.Hold(t, pp);
        yield return null;
        pp.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Check(pb.Tier == 1, "perché : +1 palier au premier tir");
        var pb2 = CT.Hold(t, pp);
        yield return null;
        pp.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Check(pb2.Tier == 0, "le deuxième tir de la même montée n'a pas le bonus");
        pp.Level = 0; yield return null; pp.Level = 2; yield return null;
        var pb3 = CT.Hold(t, pp);
        yield return null;
        pp.Release(HandSide.Right, Vector3.Right * 12f, Vector3.Zero);
        t.Check(pb3.Tier == 1, "nouvelle montée : le bonus revient");
        Ball.BombDetonate = null; Ball.ShieldHit = null;
    }
}
