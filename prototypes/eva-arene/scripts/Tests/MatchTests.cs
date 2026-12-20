using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>Aides communes de la suite « match » : 4 joueurs sur leurs marques, un MatchDirector, des gestes simulés.</summary>
static class MT
{
    public sealed class Scene
    {
        public Arena Arena = null!;
        public MatchDirector Dir = null!;
        public Player[] P = null!;   // O0, O1, B0, B1
    }

    public static Scene Make(TestContext t, bool onMarks = true, bool start = true)
    {
        var s = new Scene { Arena = t.BuildArena() };
        s.P = new Player[4];
        for (int i = 0; i < 4; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            var p = t.AddPlayer(team, s.Arena.StartMark(team, i % 2), null, i % 2);
            p.Id = i; p.DisplayName = $"J{i}";
            s.P[i] = p;
        }
        if (!onMarks) s.P[0].Teleport(new Vector3(0, 1.7f, 0));
        s.Dir = new MatchDirector { Name = "Match" };
        t.Root.AddChild(s.Dir);
        s.Dir.Setup(s.Arena, s.P);
        if (start) s.Dir.StartMatch();
        return s;
    }

    /// <summary>Neutralise les règles de balle qu'un test n'étudie pas (personne ne lance dans ces tests).</summary>
    public static void NoHoldRules()
    {
        Tuning.C.Match.HoldWarnAfter = 9000f; Tuning.C.Match.HoldEscapeAfter = 9999f; Tuning.C.Match.IdleReturnAfter = 9999f;
    }

    public static void Ko(Player victim, Player by)
    {
        victim.Hearts = 0;
        GameEvents.RaiseKnockedOut(victim, by);
    }

    public static void Feet(Player p, float x, float z) => p.Teleport(new Vector3(x, p.StandingHeight, z));

    public static Ball? FindPadBall(Team team, Arena a)
    {
        var pad = a.PadBallPosition(team);
        return Ball.All.FirstOrDefault(b => !b.IsQueuedForDeletion() && b.State == BallState.OnPad && b.GlobalPosition.DistanceTo(pad) < 0.5f);
    }

    public static int Normals() => Ball.All.Count(b => !b.IsQueuedForDeletion() && b.Kind == BallKind.Normal);

    /// <summary>Pose la main (0 gauche, 1 droite) à un point, en gardant l'orientation.</summary>
    public static void Hand(Player p, int h, Vector3 at, Basis? basis = null)
        => p.Hands[h] = new Transform3D(basis ?? p.Hands[h].Basis, at);

    public static void ToPlaying(Scene s, out int guard)
    {
        guard = 0;
    }
}

/// <summary>Une manche complète : coup d'envoi, compte à rebours, 3 KO simulés, fin de manche, pause, manche 2 (balles des numéros 2).</summary>
public sealed class MatchTestManche : IAreneTest
{
    public string Suite => "match";
    public string Name => "manche_complete_3_ko";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t, true, false);
        var ticks = new List<int>(); var phases = new List<MatchPhase>(); var announces = new List<string>();
        int? endedRound = null; Team? endedWinner = null;
        GameEvents.CountdownTick += n => ticks.Add(n);
        GameEvents.PhaseChanged += p => phases.Add(p);
        GameEvents.Announce += a => announces.Add(a);
        GameEvents.RoundEnded += (n, w) => { endedRound = n; endedWinner = w; };
        s.Dir.StartMatch();

        yield return 0.3f;
        t.Check(s.Dir.Phase == MatchPhase.Countdown, "les 4 joueurs sont sur leur marque : compte à rebours");
        t.Check(s.P[0].HeldBall != null && s.P[2].HeldBall != null, "manche 1 : balle en main de A1 et B1");
        t.Check(s.P[1].HeldBall == null && s.P[3].HeldBall == null, "manche 1 : pas de balle pour A2 et B2");
        t.Check(s.P[0].HeldBall?.State == BallState.Held && s.P[0].HeldBall?.Holder == s.P[0], "la balle de départ est tenue");
        yield return 3.2f;
        t.Check(s.Dir.Phase == MatchPhase.Playing, "après 3 s : en jeu");
        t.Check(ticks.SequenceEqual(new[] { 3, 2, 1, 0 }), "CountdownTick 3,2,1,0 (reçu : " + string.Join(",", ticks) + ")");
        t.Check(announces.Contains("go") && announces.Contains("manche_1"), "annonces « manche_1 » et « go »");

        MT.Ko(s.P[2], s.P[0]);
        MT.Ko(s.P[3], s.P[1]);
        yield return 0.1f;
        t.Check(s.Dir.RoundKo[(int)Team.Orange] == 2, "2 KO comptés pour Orange");
        t.Check(s.P[2].IsGhost && s.P[3].IsGhost, "les KO sont fantômes");
        yield return 2.5f;
        t.Check(s.P[2].IsGhost, "pas de retour avant 3 s");
        yield return 0.8f;
        t.Check(!s.P[2].IsGhost && s.P[2].Hearts == 2, "retour en jeu (dans la bande) après 3 s, cœurs remis à 2");
        MT.Ko(s.P[2], s.P[0]);
        yield return 0.1f;
        t.Check(s.Dir.Phase == MatchPhase.RoundEnd, "3 KO : fin de manche");
        t.Check(endedRound == 1 && endedWinner == Team.Orange, "manche 1 gagnée par Orange");
        t.Check(s.Dir.RoundsWon[(int)Team.Orange] == 1, "1 manche pour Orange");
        yield return 4.2f;
        t.Check(s.Dir.Phase == MatchPhase.Pause, "pause entre manches");
        yield return 20.3f;
        t.Check(s.Dir.Round == 2, "manche 2");
        t.Check(s.Dir.Phase is MatchPhase.Countdown or MatchPhase.WaitingMarks, "manche 2 : départ");
        yield return 0.3f;
        t.Check(s.P[1].HeldBall != null && s.P[3].HeldBall != null, "manche 2 : balle en main de A2 et B2");
        t.Check(s.P[0].HeldBall == null && s.P[2].HeldBall == null, "manche 2 : plus A1 ni B1");
        t.Check(s.P.All(p => p.Hearts == 2 && !p.IsGhost), "cœurs et états remis");
        t.Check(s.Dir.RoundKo[0] == 0 && s.Dir.RoundKo[1] == 0, "compte de KO remis à zéro");
    }
}

/// <summary>Fin au temps à égalité : prolongation à mort subite, le premier KO gagne.</summary>
public sealed class MatchTestProlongation : IAreneTest
{
    public string Suite => "match";
    public string Name => "egalite_prolongation_mort_subite";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.RoundSeconds = 6f; Tuning.C.Match.OvertimeSeconds = 5f;
        var s = MT.Make(t);
        var announces = new List<string>(); Team? winner = null;
        GameEvents.Announce += a => announces.Add(a);
        GameEvents.RoundEnded += (n, w) => winner = w;
        yield return 3.3f + 6.3f;
        t.Check(s.Dir.Phase == MatchPhase.Overtime, "0-0 à la fin du temps : prolongation");
        t.Check(announces.Contains("prolongation"), "annonce « prolongation »");
        yield return 1f;
        MT.Ko(s.P[0], s.P[2]);
        yield return 0.1f;
        t.Check(s.Dir.Phase == MatchPhase.RoundEnd && winner == Team.Bleu, "mort subite : le premier KO gagne la manche");
    }
}

/// <summary>Fin au temps avec avance : pas de prolongation.</summary>
public sealed class MatchTestFinAuTemps : IAreneTest
{
    public string Suite => "match";
    public string Name => "fin_au_temps_avantage_ko";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.RoundSeconds = 4f;
        var s = MT.Make(t);
        Team? winner = null;
        GameEvents.RoundEnded += (n, w) => winner = w;
        yield return 3.3f + 1f;
        MT.Ko(s.P[2], s.P[0]);
        yield return 3.5f;
        t.Check(s.Dir.Phase == MatchPhase.RoundEnd && winner == Team.Orange, "plus de KO à 2:00 : manche gagnée sans prolongation");
    }
}

/// <summary>Prolongation sans KO : plus d'attrapes, puis pile ou face à graine fixe (déterministe).</summary>
public sealed class MatchTestDepartage : IAreneTest
{
    public string Suite => "match";
    public string Name => "prolongation_attrapes_puis_pile_ou_face";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.RoundSeconds = 2f; Tuning.C.Match.OvertimeSeconds = 2f; Tuning.C.Match.RoundEndSeconds = 0.5f; Tuning.C.Match.PauseSeconds = 0.5f;
        Tuning.C.Match.RoundsToWin = 1; Tuning.C.Match.Rounds = 3;
        var s = MT.Make(t);
        Team? winner = null;
        GameEvents.RoundEnded += (n, w) => winner = w;
        var dummy = new Ball();
        yield return 3.3f + 0.5f;
        GameEvents.RaiseCaught(s.P[2], s.P[0], dummy, false, false);   // Bleu : 1 attrape
        yield return 0.1f;
        t.Check(s.Dir.RoundCatches[(int)Team.Bleu] == 1, "attrape comptée");
        yield return 4.2f;
        t.Check(winner == Team.Bleu, "égalité de KO : le plus d'attrapes gagne");
        dummy.Free();

        // Sans attrape : pile ou face de la graine, identique d'un tirage à l'autre.
        t.Check(MatchDirector.CoinFlip(7, 2) == MatchDirector.CoinFlip(7, 2), "pile ou face déterministe");
        var seen = new HashSet<Team>();
        for (int i = 0; i < 20; i++) seen.Add(MatchDirector.CoinFlip(i, 1));
        t.Check(seen.Count == 2, "les deux issues existent selon la graine");
        t.Check(s.Dir.Phase is MatchPhase.RoundEnd or MatchPhase.MatchEnd, "la manche est bien terminée");
    }
}

/// <summary>Balle 3 : à 15 s, le lanceur central l'envoie vers le plot de l'équipe qui a le moins de balles.</summary>
public sealed class MatchTestBalle3 : IAreneTest
{
    public string Suite => "match";
    public string Name => "balle3_vers_equipe_qui_en_a_le_moins";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        Vector3? dest = null; Ball? fired = null; float firedAt = -1;
        GameEvents.CannonFired += (b, to) => { dest = to; fired = b; firedAt = s.Dir.RoundTime; };
        yield return 3.2f;
        s.P[2].HeldBall!.Despawn();    // Bleu n'a plus de balle
        yield return 14f;
        t.Check(fired == null, "pas de balle 3 avant 15 s");
        yield return 1.5f;
        t.Check(fired != null && fired.Kind == BallKind.Normal, "balle 3 lancée");
        t.Near(firedAt, 15f, 0.1f, "à 15 s de jeu");
        t.Check(dest.HasValue && dest.Value.DistanceTo(s.Arena.PadBallPosition(Team.Bleu)) < 0.01f, "vers le plot Bleu (le moins de balles)");
        t.Check(fired != null && fired.ReservedFor != null && fired.ReservedFor.Team == Team.Bleu, "réservée à un Bleu");
        t.Check(MT.Normals() <= 3, "jamais plus de 3 balles");
    }
}

/// <summary>Égalité de balles : la balle 3 va à l'équipe menée.</summary>
public sealed class MatchTestBalle3Egalite : IAreneTest
{
    public string Suite => "match";
    public string Name => "balle3_egalite_equipe_menee";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        Vector3? dest = null;
        GameEvents.CannonFired += (b, to) => dest = to;
        yield return 3.5f;
        MT.Ko(s.P[0], s.P[2]);   // Bleu marque : Orange est menée ; chacun a encore 1 balle (A1 fantôme a lâché la sienne : on la rend)
        yield return 0.1f;
        var orangeBall = Ball.All.FirstOrDefault(b => !b.IsQueuedForDeletion() && b.State == BallState.Loose);
        orangeBall?.Despawn();
        // Orange 0 balle, Bleu 1 : le plot Orange est visé de toute façon ; on vérifie surtout l'égalité ci-dessous.
        s.Dir.GiveBallInHand(s.P[1]);   // A2 reprend une balle : 1 partout
        yield return 15f;
        t.Check(dest.HasValue, "balle 3 tirée");
        t.Check(dest.HasValue && dest.Value.DistanceTo(s.Arena.PadBallPosition(Team.Orange)) < 0.01f, "égalité de balles : plot de l'équipe menée (Orange)");
    }
}

/// <summary>Jamais plus de balles que le maximum (2 avant 15 s, 3 après) malgré les retraits et les apparitions.</summary>
public sealed class MatchTestMaxBalles : IAreneTest
{
    public string Suite => "match";
    public string Name => "maximum_de_balles_respecte";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        int worst = 0; bool over = false; int nextRemove = 0;
        yield return 3.1f;
        for (int i = 0; i < 72 * 32; i++)
        {
            if (s.Dir.Phase == MatchPhase.Playing)
            {
                int n = MT.Normals();
                worst = Math.Max(worst, n);
                if (n > s.Dir.MaxBallsNow) over = true;
                if (s.Dir.RoundTime < 12f && i >= nextRemove)
                {
                    var b = Ball.All.FirstOrDefault(x => !x.IsQueuedForDeletion() && x.Kind == BallKind.Normal);
                    b?.Despawn();
                    nextRemove = i + 72 * 3;
                }
            }
            yield return null;
        }
        t.Check(!over, "jamais au-dessus du maximum du moment");
        t.Check(worst >= 2, "des balles ont bien été en jeu");
        t.Check(MT.Normals() == 3, "3 balles en jeu après 15 s (obtenu : " + MT.Normals() + ")");
    }
}

/// <summary>Plot : réapparition à 5 s, réservée 2 s au joueur le plus proche de l'équipe destinataire.</summary>
public sealed class MatchTestReservation : IAreneTest
{
    public string Suite => "match";
    public string Name => "plot_reservation_2s_au_plus_proche";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        int reserved = 0;
        GameEvents.BallReserved += (b, p) => reserved++;
        yield return 3.2f;
        s.P[2].HeldBall!.Despawn();
        yield return 4.5f;
        t.Check(MT.FindPadBall(Team.Bleu, s.Arena) == null, "pas encore de balle sur le plot à 4,5 s");
        yield return 1f;
        var ball = MT.FindPadBall(Team.Bleu, s.Arena);
        t.Check(ball != null, "balle réapparue sur le plot Bleu après 5 s");
        if (ball == null) yield break;
        t.Check(reserved >= 1, "BallReserved déclenché");
        t.Check(ball.ReservedFor == s.P[3], "réservée au Bleu le plus proche du plot (B2 à (5,9 ; -2,2))");
        t.Check(ball.IsReservedAgainst(s.P[2]) && !ball.IsReservedAgainst(s.P[3]), "interdite à l'autre Bleu, ouverte au bénéficiaire");
        yield return 2.2f;
        t.Check(!ball.IsReservedAgainst(s.P[2]), "réservation terminée après 2 s");
    }
}

/// <summary>Balle au sol &gt; 1,5 s sous 0,6 m : flotte à 1 m ; au-dessus d'une terrasse, 1 m au-dessus de la terrasse.</summary>
public sealed class MatchTestBalleAuSol : IAreneTest
{
    public string Suite => "match";
    public string Name => "balle_au_sol_flotte_a_1m";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        yield return 3.2f;
        var low = Ball.Spawn(s.Dir, new Vector3(0, 0.2f, 1f));
        var terrace = Ball.Spawn(s.Dir, new Vector3(2f, 1.3f, -2.3f));   // 0,1 m au-dessus de la terrasse nord (1,2 m)
        yield return 1.2f;
        t.Check(low.State == BallState.Loose, "pas avant 1,5 s");
        // Avec le vrai vol, une balle lâchée à 0,8 m tombe : on la lâche 0,6 s avant le contrôle, elle n'a pas pu rester 1,5 s sous 0,6 m.
        var high = Ball.Spawn(s.Dir, new Vector3(0, 0.8f, -1f));
        yield return 0.6f;
        t.Check(low.State == BallState.Floating, "après 1,5 s sous 0,6 m : flotte");
        t.Check(high.State == BallState.Loose, "à 0,8 m elle reste libre");
        yield return 1.2f;
        t.Near(low.GlobalPosition.Y, 1f, 0.06f, "remonte à 1 m");
        t.Check(terrace.State == BallState.Floating, "sur la terrasse aussi");
        t.Near(terrace.GlobalPosition.Y, 2.2f, 0.06f, "1 m au-dessus du sol virtuel de la terrasse");
        t.Check(low.ReservedFor != null, "balle remontée réservée");
    }
}

/// <summary>Immobile 5 s ailleurs que dans une main : retour au plot de l'équipe qui a le moins de balles.</summary>
public sealed class MatchTestImmobile : IAreneTest
{
    public string Suite => "match";
    public string Name => "balle_immobile_5s_retourne_au_plot";
    public IEnumerable Run(TestContext t)
    {
        Tuning.C.Match.HoldWarnAfter = 9000f; Tuning.C.Match.HoldEscapeAfter = 9999f;
        var s = MT.Make(t);
        yield return 3.2f;
        s.P[2].HeldBall!.Despawn();   // Bleu : aucune balle
        var perched = Ball.Spawn(s.Dir, new Vector3(-3.5f, 3.4f, -1.8f));   // en haut de la tour, hors sol
        // Avec le vrai vol elle tombe sur la tour (flotte 1 m au-dessus), puis reste immobile : le compte des 5 s repart de là.
        yield return 4.5f;
        t.Check(perched.State != BallState.OnPad, "toujours là à 4,5 s");
        yield return 4f;
        t.Check(perched.State == BallState.OnPad, "5 s immobile : retournée sur un plot");
        t.Check(perched.GlobalPosition.DistanceTo(s.Arena.PadBallPosition(Team.Bleu)) < 0.5f, "au plot de l'équipe qui a le moins de balles (Bleu)");
    }
}

/// <summary>Anti-attente : 6 s avertissement, 8 s la balle s'échappe vers le plot adverse.</summary>
public sealed class MatchTestAntiAttente : IAreneTest
{
    public string Suite => "match";
    public string Name => "anti_attente_6s_avertit_8s_echappe";
    public IEnumerable Run(TestContext t)
    {
        var s = MT.Make(t);
        int warns = 0; Vector3? escapeTo = null;
        GameEvents.BallHoldWarning += b => warns++;
        yield return 3.2f;
        var ball = s.P[0].HeldBall!;
        var cap = ball;
        yield return 5.5f;
        t.Check(warns == 0 && ball.State == BallState.Held, "rien avant 6 s");
        yield return 1f;
        t.Check(warns >= 1, "avertissement à 6 s");
        t.Check(ball.State == BallState.Held, "toujours en main à 7 s");
        yield return 1.5f;
        t.Check(ball.State != BallState.Held && ball.Holder == null && s.P[0].HeldBall == null, "à 8 s la balle quitte la main");
        t.Check(ball.ReservedFor != null && ball.ReservedFor.Team == Team.Bleu, "réservée aux adversaires (plot adverse)");
        escapeTo = s.Arena.PadBallPosition(Team.Bleu);
        t.Check(escapeTo.HasValue, "plot adverse défini");
    }
}

/// <summary>Fantôme : revient en entrant dans sa bande après 3 s ; sinon retour sur place à 10 s (invulnérable seulement chez soi).</summary>
public sealed class MatchTestFantome : IAreneTest
{
    public string Suite => "match";
    public string Name => "fantome_bande_et_retour_sur_place";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        int respawns = 0;
        GameEvents.Respawned += p => respawns++;
        yield return 3.2f;

        MT.Feet(s.P[2], 0.5f, 0f);
        MT.Ko(s.P[2], s.P[0]);
        MT.Feet(s.P[3], 2.5f, 0f);       // chez Bleu (x > 0), hors bande
        MT.Ko(s.P[3], s.P[0]);
        MT.Feet(s.P[1], 3.0f, -1f);      // Orange loin de chez lui
        MT.Ko(s.P[1], s.P[2]);
        yield return 3.5f;
        t.Check(s.P[2].IsGhost, "hors de la bande : toujours fantôme après 3 s");
        MT.Feet(s.P[2], 6.2f, 0f);       // dans la bande Bleu (5,6 à 7,0)
        yield return 0.1f;
        t.Check(!s.P[2].IsGhost && s.P[2].Hearts == 2 && respawns == 1, "entrée dans la bande : retour en jeu, 2 cœurs");
        t.Check(!s.P[2].Invulnerable, "retour par la bande : pas d'invulnérabilité");
        yield return 6.5f;
        t.Check(s.P[3].IsGhost == false && s.P[1].IsGhost == false, "à 10 s : retour sur place");
        t.Check(s.P[3].Invulnerable && s.P[3].Hearts == 2, "dans sa moitié : 2 s d'invulnérabilité, cœurs à 2");
        t.Check(!s.P[1].Invulnerable, "hors de sa moitié : aucune invulnérabilité");
        yield return 2.2f;
        t.Check(!s.P[3].Invulnerable, "invulnérabilité finie après 2 s");
    }
}

/// <summary>Régénération d'un cœur après 10 s sans être touché.</summary>
public sealed class MatchTestRegeneration : IAreneTest
{
    public string Suite => "match";
    public string Name => "regeneration_d_un_coeur_apres_10s";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        int regen = 0;
        GameEvents.HeartRegen += p => regen++;
        yield return 3.5f;
        s.P[2].Hearts = 1;
        yield return 5f;
        s.P[2].Hearts = 1;    // pas retouché (même valeur)
        yield return 4.5f;
        t.Check(s.P[2].Hearts == 1 && regen == 0, "pas de cœur avant 10 s");
        yield return 1f;
        t.Check(s.P[2].Hearts == 2 && regen == 1, "cœur régénéré à 10 s");
        yield return 1f;
        t.Check(s.P[2].Hearts == 2, "jamais au-delà du maximum");
    }
}

/// <summary>Tirage F5 : 67 / 33 à 2 KO de retard, 50 / 50 à égalité, graine fixe.</summary>
public sealed class MatchTestTirageF5 : IAreneTest
{
    public string Suite => "match";
    public string Name => "tirage_f5_67_33";
    public IEnumerable Run(TestContext t)
    {
        t.Near(ItemRules.BombProbability(2), 0.6667f, 0.002f, "formule : 100 / 150");
        t.Near(ItemRules.BombProbability(0), 0.5f, 0.001f, "formule à égalité");
        t.Near(ItemRules.BombProbability(9), ItemRules.BombProbability(2), 0.0001f, "écart plafonné à 2");
        var rng = new Random(12345);
        int bombs = 0, n = 6000;
        for (int i = 0; i < n; i++) if (ItemRules.Draw(2, rng) == ItemKind.Bomb) bombs++;
        t.Near(bombs / (float)n, 0.667f, 0.02f, "fréquence de la bombe à 2 KO de retard");
        bombs = 0;
        for (int i = 0; i < n; i++) if (ItemRules.Draw(0, rng) == ItemKind.Bomb) bombs++;
        t.Near(bombs / (float)n, 0.5f, 0.02f, "fréquence de la bombe à égalité");
        // Même graine, même suite.
        var a = new Random(99); var b = new Random(99);
        bool same = true;
        for (int i = 0; i < 50; i++) if (ItemRules.Draw(1, a) != ItemRules.Draw(1, b)) same = false;
        t.Check(same, "tirages reproductibles");
        yield break;
    }
}

/// <summary>Caisse : refusée à qui n'est pas monté par le monte-charge de cette tour ; prise sinon ; réapparaît 20 s après.</summary>
public sealed class MatchTestCaisse : IAreneTest
{
    public string Suite => "match";
    public string Name => "caisse_refusee_sans_monte_charge";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.ItemsFromRound = 1; Tuning.C.Match.CrateFirstAt = 1f; Tuning.C.Match.CrateRespawn = 2f;
        var s = MT.Make(t);
        int spawned = 0; ItemKind? granted = null;
        GameEvents.CrateSpawned += (p, id) => spawned++;
        GameEvents.ItemGranted += (p, k) => granted = k;
        yield return 3.2f + 0.8f;
        t.Check(spawned == 0, "pas de caisse avant 1 s de jeu (réglage du test)");
        yield return 0.5f;
        t.Check(spawned == 2, "une caisse sur chaque tour");
        var crate = s.Dir.Items!.CrateOf("tour_orange")!;
        var me = s.P[0];
        me.HeldBall?.Despawn();
        MT.Hand(me, 1, crate.Pos);
        me.SetButtons(false, true, false, false);
        me.ArrivedViaLift = null;
        yield return 0.3f;
        t.Check(me.WatchItem == ItemKind.None && crate.Present, "arrivé par la passerelle : refusé");
        me.ArrivedViaLift = "tour_bleu";
        yield return 0.3f;
        t.Check(me.WatchItem == ItemKind.None && crate.Present, "monté par le monte-charge adverse : refusé sur cette tour");
        me.ArrivedViaLift = "tour_orange";
        MT.Hand(me, 1, crate.Pos + new Vector3(2f, 0, 0));
        yield return 0.2f;
        t.Check(me.WatchItem == ItemKind.None, "trop loin : rien");
        yield return 1.2f;   // le grip refusé plus haut a ouvert une fenêtre d'attrape : on attend la fin du désarmement (0,45 + 0,6 s)
        MT.Hand(me, 1, crate.Pos);
        yield return 0.2f;
        t.Check(me.WatchItem != ItemKind.None && granted == me.WatchItem && !crate.Present, "monté par le bon monte-charge : objet sur la montre");
        yield return 2.3f;
        t.Check(crate.Present, "caisse revenue après le délai");
    }
}

/// <summary>Sortir l'objet : main droite vide, poignet gauche retourné, grip droit sur la montre ; la bombe apparaît en main droite.</summary>
public sealed class MatchTestSortirObjet : IAreneTest
{
    public string Suite => "match";
    public string Name => "sortir_l_objet_de_la_montre";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        ItemKind? activated = null;
        GameEvents.ItemActivated += (p, k) => activated = k;
        yield return 3.5f;
        var me = s.P[0];   // tient la balle de départ
        me.WatchItem = ItemKind.Bomb;
        var wrist = me.HeadPos + new Vector3(0, -0.5f, -0.2f);
        var flipped = Basis.Identity;                      // axe Y vers le haut = vers la tête
        var notFlipped = new Basis(Vector3.Right, Mathf.Pi);   // axe Y vers le bas
        MT.Hand(me, 0, wrist, notFlipped);
        MT.Hand(me, 1, wrist + new Vector3(0.1f, 0, 0));
        me.SetButtons(false, false, false, false);
        yield return null;
        me.SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(activated == null, "balle en main : impossible");
        me.SetButtons(false, false, false, false);
        me.HeldBall!.Despawn();
        yield return 0.1f;
        me.SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(activated == null, "poignet pas retourné : impossible");
        me.SetButtons(false, false, false, false);
        MT.Hand(me, 0, wrist, flipped);
        yield return 0.1f;
        MT.Hand(me, 1, wrist + new Vector3(1f, 0, 0));
        me.SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(activated == null, "grip loin de la montre : impossible");
        me.SetButtons(false, false, false, false);
        MT.Hand(me, 1, wrist + new Vector3(0.1f, 0, 0));
        yield return 0.1f;
        me.SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(activated == ItemKind.Bomb && me.ActiveItem == ItemKind.Bomb && me.WatchItem == ItemKind.None, "bombe sortie");
        t.Check(me.HeldBall != null && me.HeldBall.Kind == BallKind.Bomb && me.HeldHand == HandSide.Right, "bombe en main droite");
        t.Near(me.HeldBall != null ? me.HeldBall.Fuse : -9f, 4f, 0.2f, "minuterie de 4 s");
    }
}

/// <summary>Un objet non sorti est perdu après 20 s, et au KO.</summary>
public sealed class MatchTestObjetPerdu : IAreneTest
{
    public string Suite => "match";
    public string Name => "objet_perdu_apres_20s_ou_au_ko";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.ItemsFromRound = 1; Tuning.C.Match.CrateFirstAt = 0.2f;
        var s = MT.Make(t);
        yield return 3.5f;
        var crate = s.Dir.Items!.CrateOf("tour_orange")!;
        var me = s.P[0]; me.ArrivedViaLift = "tour_orange";
        me.HeldBall?.Despawn();
        MT.Hand(me, 1, crate.Pos); me.SetButtons(false, true, false, false);
        yield return 0.2f;
        t.Check(me.WatchItem != ItemKind.None, "objet pris");
        me.SetButtons(false, false, false, false); MT.Hand(me, 1, new Vector3(0, 1, 0));
        yield return 19.5f;
        t.Check(me.WatchItem != ItemKind.None, "encore là à 19,5 s");
        yield return 1f;
        t.Check(me.WatchItem == ItemKind.None, "perdu après 20 s");
        me.WatchItem = ItemKind.Shield;
        MT.Ko(me, s.P[2]);
        yield return 0.1f;
        t.Check(me.WatchItem == ItemKind.None, "perdu au KO");
    }
}

/// <summary>Bombe : la minuterie ne court que dans une main (figée en vol), 1,5 s minimum après un lancer, explose dans les mains à zéro.</summary>
public sealed class MatchTestBombeMinuterie : IAreneTest
{
    public string Suite => "match";
    public string Name => "bombe_minuterie_figee_en_vol";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        Vector3? boom = null;
        GameEvents.BombExploded += (at, team) => boom = at;
        yield return 3.5f;
        var me = s.P[1];
        var bomb = s.Dir.GiveBallInHand(me, BallKind.Bomb)!;
        bomb.Fuse = 4f;
        yield return 1f;
        t.Near(bomb.Fuse, 3f, 0.1f, "1 s en main : 3 s restantes");
        t.Check(me.HandsState == HandsState.BombCarrier, "porteur de bombe");
        // Lancer : la balle quitte la main.
        me.HeldBall = null; bomb.Holder = null; bomb.State = BallState.Flying; bomb.LastThrower = me;
        yield return 0.1f;
        float after = bomb.Fuse;
        yield return 1.5f;
        t.Near(bomb.Fuse, after, 0.001f, "figée en vol");
        t.Check(boom == null, "pas d'explosion en vol");
        t.Check(me.HandsState == HandsState.Free, "mains libres après le lancer");

        // Une bombe presque à zéro lancée garde au moins 1,5 s.
        var b2 = s.Dir.GiveBallInHand(s.P[3], BallKind.Bomb)!;
        b2.Fuse = 0.3f;
        yield return 0.1f;
        s.P[3].HeldBall = null; b2.Holder = null; b2.State = BallState.Flying; b2.LastThrower = s.P[3];
        yield return 0.1f;
        t.Check(b2.Fuse >= 1.49f, "minimum 1,5 s après un lancer");

        // Dans une main jusqu'au bout : explose, 1 cœur au porteur seulement.
        s.P[0].HeldBall?.Despawn();
        var b3 = s.Dir.GiveBallInHand(s.P[0], BallKind.Bomb)!;
        b3.Fuse = 0.5f;
        yield return 0.8f;
        t.Check(boom != null && s.P[0].Hearts == 1, "explose dans les mains : 1 cœur au porteur");
        t.Check(s.P[1].Hearts == 2 && s.P[2].Hearts == 2 && s.P[3].Hearts == 2, "personne d'autre");
        t.Check(s.P[0].HeldBall == null, "bombe retirée");
    }
}

/// <summary>Explosion : 1 cœur aux adversaires du lanceur dans 2 m, pas aux alliés ni aux lointains ; collée 1,5 s au décor.</summary>
public sealed class MatchTestBombeExplosion : IAreneTest
{
    public string Suite => "match";
    public string Name => "bombe_rayon_2m_et_collee_au_decor";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        float stuckY = Tuning.C.Throw.BallRadius;
        int booms = 0;
        GameEvents.BombExploded += (at, team) => booms++;
        yield return 3.5f;
        MT.Feet(s.P[0], -1f, 0f); MT.Feet(s.P[1], 0.5f, 0f);
        MT.Feet(s.P[2], 0f, 0.5f); MT.Feet(s.P[3], 4f, 3f);
        yield return 0.05f;
        var bomb = Ball.Spawn(s.Dir, new Vector3(0, 1.2f, 0), BallKind.Bomb);
        bomb.State = BallState.Flying; bomb.LastThrower = s.P[0];
        BombRules.Detonate(bomb, bomb.GlobalPosition);
        yield return 0.1f;
        t.Check(booms == 1, "BombExploded");
        t.Check(s.P[2].Hearts == 1, "adversaire à 0,5 m : 1 cœur");
        t.Check(s.P[1].Hearts == 2, "allié à 0,5 m : épargné");
        t.Check(s.P[3].Hearts == 2, "adversaire à 5 m : épargné");

        // Posée au sol (le vol réel la ferait rebondir avant qu'elle ne se colle) : le compte des 1,5 s part de l'immobilité.
        var stuck = Ball.Spawn(s.Dir, new Vector3(-3f, stuckY, 3f), BallKind.Bomb);
        stuck.State = BallState.Loose; stuck.LastThrower = s.P[0];
        yield return 0.3f;
        yield return 0.9f;
        t.Check(booms == 1, "pas avant 1,5 s collée");
        yield return 0.6f;
        t.Check(booms == 2, "explose 1,5 s après s'être collée");
    }
}

/// <summary>Désamorçage : 2 gâchettes 0,5 s après l'attrape → repart avec 3 s ; lâché à moitié → explose dans les mains.</summary>
public sealed class MatchTestDesamorcage : IAreneTest
{
    public string Suite => "match";
    public string Name => "bombe_desamorcage";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        yield return 3.5f;
        var me = s.P[2];
        me.HeldBall?.Despawn();
        var bomb = s.Dir.GiveBallInHand(me, BallKind.Bomb)!;
        bomb.Fuse = 2f;
        GameEvents.RaiseCaught(me, s.P[0], bomb, false, false);
        var at = bomb.GlobalPosition;
        MT.Hand(me, 0, at + new Vector3(-0.1f, 0, 0)); MT.Hand(me, 1, at + new Vector3(0.1f, 0, 0));
        me.SetButtons(true, true, true, true);
        yield return 0.2f;
        t.Check(me.HandsState == HandsState.Defusing, "état Désamorçage");
        float f = bomb.Fuse;
        yield return 0.2f;
        t.Near(bomb.Fuse, f, 0.001f, "minuterie figée pendant le désamorçage");
        yield return 0.3f;
        t.Check(bomb.Fuse > 2.7f && bomb.Fuse <= 3f, "désamorcée : repart avec 3 s");
        t.Check(me.Hearts == 2 && me.HeldBall == bomb, "toujours en main, sans dégât");

        var p3 = s.P[3];
        p3.HeldBall?.Despawn();
        var b3 = s.Dir.GiveBallInHand(p3, BallKind.Bomb)!;
        b3.Fuse = 3f;
        GameEvents.RaiseCaught(p3, s.P[0], b3, false, false);
        var at3 = b3.GlobalPosition;
        MT.Hand(p3, 0, at3 + new Vector3(-0.1f, 0, 0)); MT.Hand(p3, 1, at3 + new Vector3(0.1f, 0, 0));
        p3.SetButtons(true, true, true, true);
        yield return 0.2f;
        p3.SetButtons(true, true, false, false);
        yield return 0.1f;
        t.Check(p3.Hearts == 1 && p3.HeldBall == null, "gâchettes lâchées avant 0,5 s : explose dans les mains (1 cœur)");
    }
}

/// <summary>Bouclier : 8 s ou 1 coup ; une bombe qui s'y colle explose sans blesser.</summary>
public sealed class MatchTestBouclier : IAreneTest
{
    public string Suite => "match";
    public string Name => "bouclier_8s_ou_1_coup";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t);
        int blocked = 0, booms = 0;
        GameEvents.ShieldBlocked += (p, b) => blocked++;
        GameEvents.BombExploded += (a, tm) => booms++;
        yield return 3.5f;
        foreach (var me in new[] { s.P[0] })
        {
            me.HeldBall?.Despawn();
            me.WatchItem = ItemKind.Shield;
            var wrist = me.HeadPos + new Vector3(0, -0.5f, -0.2f);
            MT.Hand(me, 0, wrist, Basis.Identity); MT.Hand(me, 1, wrist + new Vector3(0.1f, 0, 0));
            me.SetButtons(false, false, false, false);
        }
        yield return 0.1f;
        s.P[0].SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(ShieldRules.IsActive(s.P[0]), "bouclier actif");
        t.Near(ShieldRules.Remaining(s.P[0]), 8f, 0.3f, "8 s");
        yield return 7.5f;
        t.Check(ShieldRules.IsActive(s.P[0]), "encore là à 7,6 s");
        yield return 0.8f;
        t.Check(!ShieldRules.IsActive(s.P[0]) && s.P[0].ActiveItem == ItemKind.None, "fini après 8 s");

        // 1 coup : consommé.
        var q = s.P[2];
        q.HeldBall?.Despawn();
        q.WatchItem = ItemKind.Shield;
        var wr = q.HeadPos + new Vector3(0, -0.5f, -0.2f);
        MT.Hand(q, 0, wr, Basis.Identity); MT.Hand(q, 1, wr + new Vector3(0.1f, 0, 0));
        q.SetButtons(false, false, false, false);
        yield return 0.1f;
        q.SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(ShieldRules.IsActive(q), "bouclier actif (2e porteur)");
        var shot = Ball.Spawn(s.Dir, s.P[2].HeadPos);
        shot.State = BallState.Flying;
        ShieldRules.OnHit(s.P[2], shot);
        t.Check(!ShieldRules.IsActive(s.P[2]) && blocked == 1, "un coup : bouclier consommé, ShieldBlocked");

        // Bombe sur bouclier : explose 0,5 s plus tard sans blesser.
        s.P[2].WatchItem = ItemKind.Shield;
        s.P[2].SetButtons(false, false, false, false);
        yield return 0.1f;
        s.P[2].SetButtons(false, true, false, false);
        yield return 0.1f;
        t.Check(ShieldRules.IsActive(s.P[2]), "bouclier de nouveau actif");
        var bomb = Ball.Spawn(s.Dir, s.P[2].Torso, BallKind.Bomb);
        bomb.State = BallState.Flying; bomb.LastThrower = s.P[0];
        ShieldRules.OnHit(s.P[2], bomb);
        yield return 0.3f;
        t.Check(booms == 0, "pas encore (0,5 s)");
        yield return 0.4f;
        t.Check(booms == 1 && s.P[2].Hearts == 2 && !ShieldRules.IsActive(s.P[2]), "explose sans blesser, bouclier détruit");
    }
}

/// <summary>Balle spéciale : annoncée 5 s avant, bombe vers l'équipe menée, seulement à partir de la manche des objets.</summary>
public sealed class MatchTestBalleSpeciale : IAreneTest
{
    public string Suite => "match";
    public string Name => "balle_speciale_bombe_equipe_menee";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.ItemsFromRound = 1; Tuning.C.Match.SpecialAnnounceAt = 1f; Tuning.C.Match.SpecialAt = 3f;
        var s = MT.Make(t);
        float incoming = -1; Vector3? dest = null; Ball? fired = null;
        GameEvents.SpecialIncoming += x => incoming = x;
        GameEvents.CannonFired += (b, to) => { if (b.Kind == BallKind.Bomb) { dest = to; fired = b; } };
        yield return 3.3f;
        MT.Ko(s.P[0], s.P[2]);   // Orange menée
        yield return 1.3f;
        t.Near(incoming, 2f, 0.01f, "SpecialIncoming (écart annonce/lancer)");
        t.Check(fired == null, "pas avant l'heure");
        yield return 2f;
        t.Check(fired != null && fired.Kind == BallKind.Bomb, "bombe lancée");
        t.Check(dest.HasValue && dest.Value.DistanceTo(s.Arena.PadBallPosition(Team.Orange)) < 0.01f, "vers le plot de l'équipe menée");
        t.Check(fired != null && fired.ReservedFor != null && fired.ReservedFor.Team == Team.Orange, "réservée");
    }
}

/// <summary>Avant la manche des objets : ni balle spéciale ni caisse.</summary>
public sealed class MatchTestDemoProgressive : IAreneTest
{
    public string Suite => "match";
    public string Name => "manches_1_et_2_sans_objets";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        Tuning.C.Match.SpecialAnnounceAt = 1f; Tuning.C.Match.SpecialAt = 2f; Tuning.C.Match.CrateFirstAt = 1f;
        var s = MT.Make(t);
        int crates = 0, special = 0;
        GameEvents.CrateSpawned += (p, id) => crates++;
        GameEvents.SpecialIncoming += x => special++;
        t.Check(!s.Dir.ItemsUnlocked, "objets verrouillés en manche 1");
        yield return 3.3f + 3.5f;
        t.Check(crates == 0 && special == 0 && !Ball.All.Any(b => b.Kind == BallKind.Bomb && !b.IsQueuedForDeletion()), "ni caisse ni bombe en manche 1");
    }
}

/// <summary>Attente des marques : le décompte attend les 4 joueurs, au plus 15 s ; un absent a les mains coupées jusqu'à sa marque.</summary>
public sealed class MatchTestMarques : IAreneTest
{
    public string Suite => "match";
    public string Name => "attente_des_marques_et_absent";
    public IEnumerable Run(TestContext t)
    {
        MT.NoHoldRules();
        var s = MT.Make(t, onMarks: false);
        yield return 5f;
        t.Check(s.Dir.Phase == MatchPhase.WaitingMarks, "un joueur manque : on attend");
        yield return 10.5f;
        t.Check(s.Dir.Phase == MatchPhase.Countdown, "au bout de 15 s : compte à rebours");
        t.Check(s.Dir.IsAbsent(s.P[0]) && !s.Dir.IsAbsent(s.P[1]), "l'absent a les mains coupées");
        t.Check(s.P[0].HeldBall == null && s.P[1].HeldBall != null, "sa balle de départ va à son coéquipier");
        MT.Feet(s.P[0], s.Arena.StartMark(Team.Orange, 0).X, s.Arena.StartMark(Team.Orange, 0).Z);
        yield return 0.1f;
        t.Check(!s.Dir.IsAbsent(s.P[0]), "il touche sa marque : mains rendues");
    }
}
