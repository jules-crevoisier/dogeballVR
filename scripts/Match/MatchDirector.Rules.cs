using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Déroulé du match (GDD § 2, States, Edge Cases) : phases, manches, KO et fantômes, régénération, coup d'envoi.
/// Les balles (plots, lanceur, réservation, anti-attente) sont dans MatchDirector.Balls.cs, les objets dans scripts/Items.
/// Machine à états : Boot → WaitingMarks → Countdown → Playing → (Overtime) → RoundEnd → Pause → WaitingMarks … → MatchEnd.
/// </summary>
public partial class MatchDirector
{
    /// <summary>Caisses, montre, bombe, bouclier (créé par Setup).</summary>
    public ItemSystem? Items { get; private set; }
    public Arena? ArenaRef => arena;
    public Team? LastRoundWinner { get; private set; }
    public Team? MatchWinner { get; private set; }
    /// <summary>Temps passé dans la phase courante (s) : la prolongation et la pause s'y lisent.</summary>
    public float PhaseTime { get; private set; }
    public float OvertimeLeft => Phase == MatchPhase.Overtime ? Mathf.Max(0f, Tuning.C.Match.OvertimeSeconds - PhaseTime) : 0f;
    /// <summary>Tirages du match (objets), graine <see cref="Main.Seed"/> à chaque StartMatch.</summary>
    public Random Rng { get; private set; } = new Random(1);

    /// <summary>
    /// Joueurs absents de leur marque au coup d'envoi (15 s d'attente écoulées) : mains COUPÉES jusqu'à ce qu'ils touchent leur marque.
    /// Le lot cœur de jeu / intégration doit refuser lancer et attrape si <see cref="IsAbsent"/>.
    /// </summary>
    public readonly HashSet<Player> AbsentPlayers = new();
    public bool IsAbsent(Player p) => AbsentPlayers.Contains(p);

    readonly Dictionary<Player, double> ghostSince = new();
    readonly Dictionary<Player, double> invulnUntil = new();
    readonly Dictionary<Player, double> lastDamage = new();
    readonly Dictionary<Player, int> lastHearts = new();
    readonly Dictionary<Team, Player> pendingKick = new();
    Node3D? ballsRoot;
    Node3D? itemsRoot;
    bool subscribed;
    int lastCountdownTick;

    /// <summary>Pile ou face déterministe de la graine (dernier départage d'une prolongation).</summary>
    public static Team CoinFlip(int seed, int round) => new Random(seed * 31 + round).Next(2) == 0 ? Team.Orange : Team.Bleu;

    partial void OnSetup()
    {
        if (ballsRoot == null)
        {
            ballsRoot = new Node3D { Name = "Balles" };
            AddChild(ballsRoot);
            itemsRoot = new Node3D { Name = "Objets" };
            AddChild(itemsRoot);
        }
        Items = new ItemSystem(this, itemsRoot!, ballsRoot);
        // Objets : le vol de balle (lot combat) appelle les règles du lot match.
        Ball.BombDetonate = BombRules.Detonate;
        Ball.ShieldHit = ShieldRules.OnHit;
        Player.GripTakesCrate = (p, h) => Items != null && Items.GripOnCrate(p, h);
        if (!subscribed)
        {
            subscribed = true;
            GameEvents.KnockedOut += OnKnockedOutEvent;
            GameEvents.Caught += OnCaughtEvent;
            TreeExiting += Unsubscribe;
        }
    }

    void Unsubscribe()
    {
        if (!subscribed) return;
        subscribed = false;
        GameEvents.KnockedOut -= OnKnockedOutEvent;
        GameEvents.Caught -= OnCaughtEvent;
    }

    // L'atelier peut démarrer dans la scène d'un match qui vient de finir.
    // Les fantômes, l'étage, l'invulnérabilité et le gel de fin de manche
    // n'ont aucune place dans cet exercice.
    internal void BeginTraining()
    {
        Round=0; RoundTime=0;
        MatchWinner=LastRoundWinner=null;
        ResetPoint();
        RoundsWon[0]=RoundsWon[1]=RoundKo[0]=RoundKo[1]=RoundCatches[0]=RoundCatches[1]=0;
        ghostSince.Clear(); invulnUntil.Clear(); pendingKick.Clear(); AbsentPlayers.Clear();
        lastHearts.Clear(); lastDamage.Clear();
        ResetBallRules();
        foreach (var b in Ball.All.ToArray())
            if (!b.IsQueuedForDeletion()) { b.EndThreat(); b.Despawn(); }
        Items?.ResetRound();
        foreach (var p in players)
        {
            p.ChangeDeck(0,0);
            p.GateCharge=0; p.GateLatched=p.GateBusy=p.OffDeck=false;
            p.Hearts=Tuning.C.Match.Hearts;
            p.Invulnerable=false;
            if (p.Position is PositionState.Ghost or PositionState.Terrace or PositionState.Perched)
                p.Position=PositionState.InPlay;
            p.ResetForLesson();
        }
        SetPhase(MatchPhase.Tutorial);
    }

    internal void EndTraining()
    {
        if (Phase!=MatchPhase.Tutorial) return;
        foreach (var p in players) p.ResetForLesson();
        SetPhase(MatchPhase.Boot);
    }

    partial void OnStartMatch()
    {
        if (arena == null) return;
        ClearPractice();
        // La régie a déjà négocié et chargé les paniers pendant l'accueil.
        // Conserver ces meshes au service évite de les recréer à la première passe.
        SyncHoops(Hoops != null || !RoomHost.Wanted && RoomClient.Current == null);
        Hoops?.ResetScores();
        Rng = new Random(Main.Seed);
        RoundsWon[0] = RoundsWon[1] = 0;
        MatchWinner = null; LastRoundWinner = null;
        Round = 0;
        BeginRound(1);
    }

    void SetPhase(MatchPhase p)
    {
        Phase = p; PhaseTime = 0f;
        GameEvents.RaisePhaseChanged(p);
    }

    // ------------------------------------------------------------------ Manche

    /// <summary>Prépare la manche n : balles retirées, cœurs remis, objets perdus, puis attente des marques.</summary>
    void BeginRound(int n)
    {
        Round = n;
        ResetPoint();
        RoundKo[0] = RoundKo[1] = 0;
        RoundCatches[0] = RoundCatches[1] = 0;
        RoundTime = 0f;
        ResetBallRules();
        foreach (var b in Ball.All.ToArray()) if (!b.IsQueuedForDeletion()) b.Despawn();
        ghostSince.Clear(); invulnUntil.Clear(); pendingKick.Clear(); AbsentPlayers.Clear();
        double now = GameClock.Now;
        foreach (var p in players)
        {
            p.Hearts = Tuning.C.Match.Hearts;
            p.Invulnerable = false;
            if (p.Position == PositionState.Ghost) p.Position = PositionState.InPlay;
            p.HeldBall = null;
            lastHearts[p] = p.Hearts; lastDamage[p] = now;
        }
        Items?.ResetRound();
        if (Practice)
        {
            StartPractice();
            return;
        }
        SetPhase(MatchPhase.WaitingMarks);
        GameEvents.RaiseRoundStarted(n);
        GameEvents.RaiseAnnounce($"manche_{n}");
        if (n == Tuning.C.Match.ItemsFromRound) GameEvents.RaiseAnnounce("objets_debloques");
    }

    /// <summary>Vrai si la tête du joueur est sur sa marque de départ à MarkRadius près (plan horizontal).</summary>
    public bool OnMark(Player p)
    {
        if (arena == null) return true;
        if (arena.Gallery && p.Level>0) return false;
        if ((p.Compact || p.Arcade) && p.IsHuman) return true;
        if (arena.Station && p.IsHuman && p.Driver is PcDriver && Main.Salon) return true;
        var m = arena.StartMark(p.Team, p.Slot);
        var h = p.HeadPos;
        return new Vector2(h.X - m.X, h.Z - m.Z).Length() <= Tuning.C.Match.MarkRadius;
    }

    void TickWaiting()
    {
        bool all = true;
        foreach (var p in players) if (!OnMark(p)) { all = false; break; }
        if (all || PhaseTime >= Tuning.C.Match.StartWaitMax) BeginCountdown();
    }

    void BeginCountdown()
    {
        AbsentPlayers.Clear();
        foreach (var p in players) if (!OnMark(p)) AbsentPlayers.Add(p);
        GiveKickoffBalls();
        lastCountdownTick = int.MaxValue;
        SetPhase(MatchPhase.Countdown);
        TickCountdown(0f);
    }

    void TickCountdown(float dt)
    {
        float left = Tuning.C.Match.CountdownSeconds - PhaseTime;
        TickAbsent(); TickPending();
        if (left > 0f)
        {
            int tick = Mathf.CeilToInt(left);
            if (tick < lastCountdownTick) { lastCountdownTick = tick; GameEvents.RaiseCountdownTick(tick); }
            return;
        }
        RoundTime = 0f;
        foreach (var b in Ball.All) if (b.State == BallState.Held) b.HeldSince = GameClock.Now;   // la règle des 6 s/8 s court depuis GO
        SetPhase(MatchPhase.Playing);
        GameEvents.RaiseCountdownTick(0);
        GameEvents.RaiseAnnounce("go");
    }

    /// <summary>Un absent qui touche sa marque retrouve ses mains.</summary>
    void TickAbsent()
    {
        if (AbsentPlayers.Count == 0) return;
        foreach (var p in AbsentPlayers.ToArray()) if (OnMark(p)) AbsentPlayers.Remove(p);
    }

    void TickPlay(float dt)
    {
        RoundTime += dt;
        if (Practice) TickPracticeSeats();
        TickAbsent(); TickPending();
        TickGhosts(); TickInvulnerability(); TickRegen();
        TickBalls(dt);
        if (Practice) return;
        Items?.Tick(dt);
        CheckRoundEnd();
    }

    void CheckRoundEnd()
    {
        var m = Tuning.C.Match;
        int o = RoundKo[0], b = RoundKo[1];
        if (Phase == MatchPhase.Overtime)
        {
            if (o != b) { EndRound(o > b ? Team.Orange : Team.Bleu); return; }   // mort subite : le premier KO gagne
            if (PhaseTime >= m.OvertimeSeconds) EndRound(ResolveTie());
            return;
        }
        if (o >= m.KoToWinRound || b >= m.KoToWinRound)
        {
            if (o != b) EndRound(o > b ? Team.Orange : Team.Bleu); else StartOvertime();
            return;
        }
        if (RoundTime >= m.RoundSeconds)
        {
            if (o != b) EndRound(o > b ? Team.Orange : Team.Bleu); else StartOvertime();
        }
    }

    void StartOvertime()
    {
        SetPhase(MatchPhase.Overtime);
        GameEvents.RaiseAnnounce("prolongation");
    }

    /// <summary>Égalité en fin de prolongation : plus d'attrapes dans la manche, puis pile ou face (graine Main.Seed).</summary>
    Team ResolveTie()
    {
        if (RoundCatches[0] != RoundCatches[1]) return RoundCatches[0] > RoundCatches[1] ? Team.Orange : Team.Bleu;
        return CoinFlip(Main.Seed, Round);
    }

    void EndRound(Team winner)
    {
        RoundsWon[(int)winner]++;
        LastRoundWinner = winner;
        SetPhase(MatchPhase.RoundEnd);
        // Le recyclage au plot ne tourne plus pendant les écrans de score.
        foreach (var b in Ball.All.ToArray())
        {
            if (b.IsQueuedForDeletion()) continue;
            b.EndThreat();
            b.SetPhysicsProcess(false);
            b.Despawn();
        }
        GameEvents.RaiseRoundEnded(Round, winner);
        GameEvents.RaiseAnnounce(winner == Team.Orange ? "point_orange" : "point_bleu");
    }

    void AfterRoundEnd()
    {
        var m = Tuning.C.Match;
        bool decided = IsDecided;
        if (!decided) { SetPhase(MatchPhase.Pause); return; }
        Team w = RoundsWon[0] == RoundsWon[1] ? CoinFlip(Main.Seed, 100 + Round) : (RoundsWon[0] > RoundsWon[1] ? Team.Orange : Team.Bleu);
        MatchWinner = w;
        SetPhase(MatchPhase.MatchEnd);
        GameEvents.RaiseMatchEnded(w);
        GameEvents.RaiseAnnounce(w == Team.Orange ? "victoire_orange" : "victoire_bleu");
    }

    partial void OnPhysics(double delta)
    {
        if (arena == null || Phase is MatchPhase.Boot or MatchPhase.Tutorial) return;
        float dt = (float)delta;
        PhaseTime += dt;
        switch (Phase)
        {
            case MatchPhase.WaitingMarks: TickWaiting(); break;
            case MatchPhase.Countdown: TickCountdown(dt); break;
            case MatchPhase.Playing:
            case MatchPhase.Overtime: TickPlay(dt); break;
            case MatchPhase.RoundEnd: if (PhaseTime >= Tuning.C.Match.RoundEndSeconds) AfterRoundEnd(); break;
            case MatchPhase.Pause: if (PhaseTime >= Tuning.C.Match.PauseSeconds) BeginRound(Round + 1); break;
        }
    }

    // ------------------------------------------------------------------ Coup d'envoi

    /// <summary>Balle en main d'un joueur par équipe : slot 0 à la manche 1, slot 1 à la manche 2, etc. Absent → coéquipier.</summary>
    void GiveKickoffBalls()
    {
        int slot = (Round - 1) % 2;
        foreach (var t in new[] { Team.Orange, Team.Bleu })
        {
            var team = players.Where(p => p.Team == t).ToList();
            var pref = team.FirstOrDefault(p => p.Slot == slot) ?? team.FirstOrDefault();
            if (pref == null) continue;
            if (!IsAbsent(pref)) { GiveBallInHand(pref); continue; }
            var mate = team.FirstOrDefault(p => p != pref && !IsAbsent(p));
            if (mate != null) GiveBallInHand(mate); else pendingKick[t] = pref;
        }
    }

    /// <summary>La balle de départ d'un joueur qui n'était pas sur sa marque arrive dans sa main dès qu'il la touche.</summary>
    void TickPending()
    {
        if (pendingKick.Count == 0) return;
        foreach (var kv in pendingKick.ToArray())
            if (!IsAbsent(kv.Value)) { GiveBallInHand(kv.Value); pendingKick.Remove(kv.Key); }
    }

    /// <summary>Crée une balle tenue dans la main droite (le cœur de jeu la colle ensuite à la main).</summary>
    public Ball? GiveBallInHand(Player p, BallKind kind = BallKind.Normal)
    {
        if (ballsRoot == null || p.HeldBall != null) return null;
        var side = p.IsHuman && (RoomHost.Wanted ? p.LeftServe : ShowcaseSettings.LeftHanded) ? HandSide.Left : HandSide.Right;
        var ball = Ball.Spawn(ballsRoot, p.HandPos(side), kind);
        p.GiveBall(ball, side);
        GameEvents.RaiseBallPicked(ball, p);
        return ball;
    }

    // ------------------------------------------------------------------ KO, fantômes, régénération

    void OnKnockedOutEvent(Player victim, Player? by)
    {
        if (RoomClient.Current!=null) return; // l'hôte a déjà compté le point
        if (Phase is not (MatchPhase.Playing or MatchPhase.Overtime)) return;
        if (!players.Contains(victim) || ghostSince.ContainsKey(victim)) return;   // Player.Defense passe en Ghost AVANT l'événement : on teste le registre, pas IsGhost
        var scoringTeam = TeamColors.Other(victim.Team);
        RoundKo[(int)scoringTeam]++;
        RememberPoint(scoringTeam);
        victim.Position = PositionState.Ghost;
        victim.Invulnerable = false;
        invulnUntil.Remove(victim);
        ghostSince[victim] = GameClock.Now;
        var held = victim.HeldBall;
        if (held != null)   // la balle tombe (le cœur de jeu l'a peut-être déjà lâchée)
        {
            held.State = BallState.Loose; held.Holder = null; held.Velocity = Vector3.Zero;
            victim.HeldBall = null;
        }
        Items?.OnKnockedOut(victim);
    }

    void OnCaughtEvent(Player receiver, Player? from, Ball ball, bool perfect, bool pass)
    {
        if (RoomClient.Current!=null) return;
        if (Phase is MatchPhase.Playing or MatchPhase.Overtime) RoundCatches[(int)receiver.Team]++;
        Items?.OnCaught(ball);
    }

    bool InOwnHalf(Player p) => p.Team == Team.Orange ? p.HeadPos.X < 0f : p.HeadPos.X > 0f;

    /// <summary>
    /// Fantôme : rentre à pied dans sa bande de départ, retour en jeu à son entrée après GhostMinTime ; au bout de GhostMaxTime,
    /// retour sur place (2 s d'invulnérabilité seulement dans sa moitié de carte, GDD § States).
    /// </summary>
    void TickGhosts()
    {
        if (ghostSince.Count == 0) return;
        var m = Tuning.C.Match;
        double now = GameClock.Now;
        foreach (var kv in ghostSince.ToArray())
        {
            var p = kv.Key;
            double t = now - kv.Value;
            if (Practice)
            {
                if (t >= Tuning.C.Practice.RespawnAfter) Respawn(p, true);
                continue;
            }
            if (t >= m.GhostMinTime && arena!.InStartBand(p.Team, p.HeadPos)) Respawn(p, false);
            else if (t >= m.GhostMaxTime) Respawn(p, InOwnHalf(p));
        }
    }

    void Respawn(Player p, bool invulnerable)
    {
        ghostSince.Remove(p);
        p.Position = PositionState.InPlay;
        p.Hearts = Tuning.C.Match.Hearts;
        lastHearts[p] = p.Hearts; lastDamage[p] = GameClock.Now;
        if (invulnerable)
        {
            p.Invulnerable = true;
            invulnUntil[p] = GameClock.Now + Tuning.C.Match.RespawnInvuln;
        }
        GameEvents.RaiseRespawned(p);
    }

    // La première perte de cœur démarre seule le délai. Une deuxième balle
    // au même pas physique ne consomme rien et ne prolonge pas la protection.
    internal void ProtectAfterDamage(Player p)
    {
        if (RoomClient.Current != null || Phase is not (MatchPhase.Playing or MatchPhase.Overtime) ||
            p.Hearts <= 0 || p.Invulnerable || !players.Contains(p) || Tuning.C.Match.HitProtection <= 0) return;
        p.Invulnerable = true;
        invulnUntil[p] = GameClock.Now + Tuning.C.Match.HitProtection;
    }

    void TickInvulnerability()
    {
        if (invulnUntil.Count == 0) return;
        double now = GameClock.Now;
        foreach (var kv in invulnUntil.ToArray())
            if (now >= kv.Value) { kv.Key.Invulnerable = false; invulnUntil.Remove(kv.Key); }
    }

    /// <summary>Un cœur revient après RegenAfter s sans perdre de cœur (la baisse de Hearts est lue, d'où qu'elle vienne).</summary>
    void TickRegen()
    {
        var m = Tuning.C.Match;
        double now = GameClock.Now;
        foreach (var p in players)
        {
            if (p.IsGhost || p.Hearts <= 0) continue;
            if (!lastHearts.TryGetValue(p, out int h)) { lastHearts[p] = p.Hearts; lastDamage[p] = now; continue; }
            if (p.Hearts < h) lastDamage[p] = now;
            lastHearts[p] = p.Hearts;
            if (p.Hearts < m.Hearts && now - lastDamage[p] >= (Practice ? Tuning.C.Practice.RegenAfter : m.RegenAfter))
            {
                p.Hearts++;
                lastHearts[p] = p.Hearts; lastDamage[p] = now;
                GameEvents.RaiseHeartRegen(p);
            }
        }
    }
}
