using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Règles des balles du match (GDD § 2) : balle 3 au lanceur central, plots, réservation 2 s, balle au sol, balle immobile,
/// anti-attente 6 s / 8 s, balle hors carte, balle spéciale (bombe) à 1:00. Les bombes sont gérées par ItemSystem.
/// </summary>
public partial class MatchDirector
{
    sealed class BallTrack
    {
        public double LowSince = -1;
        public Vector3 Anchor;
        public double AnchorSince;
        public BallState LastState = BallState.Loose;
        public double WarnedFor = -1;
        public float FloatTarget;
    }

    readonly Dictionary<Ball, BallTrack> tracks = new();
    float padTimer;
    bool thirdBallDone, specialAnnounced, specialDone, altBall, altBomb;

    void ResetBallRules()
    {
        tracks.Clear();
        padTimer = 0f;
        thirdBallDone = specialAnnounced = specialDone = false;
    }

    // ------------------------------------------------------------------ Comptes

    static bool Alive(Ball b) => GodotObject.IsInstanceValid(b) && !b.IsQueuedForDeletion();

    /// <summary>Balles normales encore en jeu (plots, vol, mains, sol, bouches).</summary>
    public int NormalBallCount() => Ball.All.Count(b => Alive(b) && b.Kind == BallKind.Normal);

    int OwnedBalls(Team t) => Ball.All.Count(b => Alive(b) && b.Kind == BallKind.Normal && b.OwnerTeam == t);

    /// <summary>Maximum de balles normales à cet instant : 2 avant la balle 3 du lanceur, puis 3.</summary>
    public int MaxBallsNow => RoundTime < Tuning.C.Match.ThirdBallAt ? Tuning.C.Match.MaxBallsEarly : Tuning.C.Match.MaxBalls;

    /// <summary>Équipe qui a le moins de balles ; égalité : équipe menée (moins de KO marqués), sinon à tour de rôle.</summary>
    public Team TeamWithFewestBalls()
    {
        int o = OwnedBalls(Team.Orange), b = OwnedBalls(Team.Bleu);
        if (o != b) return o < b ? Team.Orange : Team.Bleu;
        return TrailingOrAlternate(ref altBall);
    }

    Team TrailingOrAlternate(ref bool alt)
    {
        if (RoundKo[0] != RoundKo[1]) return RoundKo[0] < RoundKo[1] ? Team.Orange : Team.Bleu;
        alt = !alt;
        return alt ? Team.Orange : Team.Bleu;
    }

    /// <summary>Joueur le plus proche (plan horizontal) de l'équipe, hors fantômes ; égalité : plus bas Id.</summary>
    public Player? NearestOfTeam(Team t, Vector3 at)
    {
        Player? best = null; float bd = float.MaxValue;
        foreach (var p in players)
        {
            if (p.Team != t || p.IsGhost) continue;
            float d = new Vector2(p.HeadPos.X - at.X, p.HeadPos.Z - at.Z).Length();
            if (best == null || d < bd - 0.01f || (Mathf.Abs(d - bd) <= 0.01f && p.Id < best.Id)) { best = p; bd = d; }
        }
        return best;
    }

    void ReserveFor(Ball b, Team t, Vector3 at, float extra = 0f)
    {
        var p = NearestOfTeam(t, at);
        if (p != null) b.Reserve(p, Tuning.C.Match.ReserveSeconds + extra);
    }

    /// <summary>Durée de vol approximative d'un tir en cloche (même hauteur départ/arrivée), ajoutée à la réservation.</summary>
    static float ArcFlightTime(float apex) => 2f * Mathf.Sqrt(2f * Mathf.Max(apex, 0.1f) / 9.81f);

    // ------------------------------------------------------------------ Sol virtuel

    /// <summary>Hauteur du sol virtuel sous un point : la plus haute surface (sol, terrasse, tour, passerelle) au plus à 0,15 m au-dessus de lui.</summary>
    public float FloorAt(Vector3 p)
    {
        float best = 0f;
        if (arena == null) return best;
        var l = arena.Layout;
        void Consider(float h) { if (h <= p.Y + 0.15f && h > best) best = h; }
        foreach (var t in l.Terraces) if (t.ContainsXZ(p)) Consider(t.Height);
        foreach (var t in l.Towers) if (t.ContainsXZ(p)) Consider(t.Height);
        if (arena.GroundCourt) return best;
        var a = new Vector2(l.Catwalk.From[0], l.Catwalk.From[1]);
        var b = new Vector2(l.Catwalk.To[0], l.Catwalk.To[1]);
        var q = new Vector2(p.X, p.Z);
        var ab = b - a;
        float len2 = ab.LengthSquared();
        float k = len2 > 1e-6f ? Mathf.Clamp((q - a).Dot(ab) / len2, 0f, 1f) : 0f;
        if ((a + ab * k).DistanceTo(q) <= l.Catwalk.Width * 0.5f) Consider(l.Catwalk.Height);
        return best;
    }

    Vector3 PadSpot(Team t)
    {
        var pos = arena!.PadBallPosition(t);
        int near = Ball.All.Count(b => Alive(b) && b.State == BallState.OnPad && b.GlobalPosition.DistanceTo(pos) < 0.3f);
        return pos + new Vector3(0, 0, 0.18f * near);
    }

    // ------------------------------------------------------------------ Boucle

    void TickBalls(float dt)
    {
        var m = Tuning.C.Match;

        // Balle 3 : une fois par manche, à ThirdBallAt, si moins de MaxBalls en jeu.
        if (!thirdBallDone && RoundTime >= m.ThirdBallAt)
        {
            thirdBallDone = true;
            if (NormalBallCount() < m.MaxBalls) LaunchNormalBall(TeamWithFewestBalls());
        }

        // Plots : moins de balles que le maximum pendant PadRespawnDelay → une balle sur le plot de l'équipe qui en a le moins.
        if (NormalBallCount() < MaxBallsNow)
        {
            padTimer += dt;
            if (padTimer >= m.PadRespawnDelay) { padTimer = 0f; SpawnOnPad(TeamWithFewestBalls()); }
        }
        else padTimer = 0f;

        // Balle spéciale (bombe) : seulement à partir de la manche des objets.
        if (ItemsUnlocked)
        {
            if (!specialAnnounced && RoundTime >= m.SpecialAnnounceAt)
            {
                specialAnnounced = true;
                GameEvents.RaiseSpecialIncoming(Mathf.Max(0f, m.SpecialAt - m.SpecialAnnounceAt));
                GameEvents.RaiseAnnounce("balle_speciale");
            }
            if (!specialDone && RoundTime >= m.SpecialAt)
            {
                specialDone = true;
                LaunchBomb(TrailingOrAlternate(ref altBomb));
            }
        }

        foreach (var b in Ball.All.ToArray())
        {
            if (!Alive(b)) continue;
            if (!tracks.TryGetValue(b, out var tr)) { tr = new BallTrack { Anchor = b.GlobalPosition, AnchorSince = GameClock.Now }; tracks[b] = tr; }
            TickBall(b, tr, dt);
        }
        foreach (var k in tracks.Keys.Where(k => !Alive(k)).ToArray()) tracks.Remove(k);
    }

    void TickBall(Ball b, BallTrack tr, float dt)
    {
        var m = Tuning.C.Match;
        double now = GameClock.Now;
        var pos = b.GlobalPosition;

        // Hors de la carte : retour au plot (une bombe perdue disparaît).
        float lx = arena!.Layout.HalfX + m.OutOfMapMargin, lz = arena.Layout.HalfZ + m.OutOfMapMargin;
        if (b.State != BallState.Held && b.State != BallState.InPipe && (Mathf.Abs(pos.X) > lx || Mathf.Abs(pos.Z) > lz || pos.Y < -1f || pos.Y > 12f))
        {
            if (b.Kind == BallKind.Bomb) b.Despawn(); else ReturnToPad(b, tr);
            return;
        }
        if (b.Kind == BallKind.Bomb) return;

        if (b.State != tr.LastState) { tr.LastState = b.State; tr.Anchor = pos; tr.AnchorSince = now; tr.LowSince = -1; }

        switch (b.State)
        {
            case BallState.Held:
                TickHeld(b, tr, now);
                break;
            case BallState.Loose:
                {
                    float h = pos.Y - FloorAt(pos);
                    if (h < m.GroundHeight)
                    {
                        if (tr.LowSince < 0) tr.LowSince = now;
                        else if (now - tr.LowSince >= m.GroundFloatAfter) { FloatUp(b, tr); break; }
                    }
                    else tr.LowSince = -1;
                    TickIdle(b, tr, pos, now);
                    break;
                }
            case BallState.Floating:
                {
                    if (pos.Y < tr.FloatTarget)
                        b.GlobalPosition = new Vector3(pos.X, Mathf.Min(tr.FloatTarget, pos.Y + m.RiseSpeed * dt), pos.Z);
                    TickIdle(b, tr, b.GlobalPosition, now);
                    break;
                }
        }
    }

    /// <summary>Balle immobile (hors main et hors plot) depuis IdleReturnAfter : retour au plot de l'équipe qui a le moins de balles.</summary>
    void TickIdle(Ball b, BallTrack tr, Vector3 pos, double now)
    {
        if (pos.DistanceTo(tr.Anchor) > Tuning.C.Match.StillMove) { tr.Anchor = pos; tr.AnchorSince = now; return; }
        if (now - tr.AnchorSince >= Tuning.C.Match.IdleReturnAfter) ReturnToPad(b, tr);
    }

    void FloatUp(Ball b, BallTrack tr)
    {
        b.State = BallState.Floating;
        b.Velocity = Vector3.Zero;
        tr.FloatTarget = FloorAt(b.GlobalPosition) + Tuning.C.Match.FloatHeight;
        tr.LowSince = -1; tr.LastState = BallState.Floating;
        tr.Anchor = b.GlobalPosition; tr.AnchorSince = GameClock.Now;
        ReserveFor(b, TeamWithFewestBalls(), b.GlobalPosition);
    }

    void ReturnToPad(Ball b, BallTrack tr)
    {
        var team = TeamWithFewestBalls();
        var spot = PadSpot(team);
        b.PlaceOnPad(spot);
        tr.LastState = BallState.OnPad; tr.LowSince = -1; tr.Anchor = spot; tr.AnchorSince = GameClock.Now;
        ReserveFor(b, team, spot);
    }

    /// <summary>Anti-attente : avertissement à HoldWarnAfter, la balle s'échappe vers le plot adverse à HoldEscapeAfter.</summary>
    void TickHeld(Ball b, BallTrack tr, double now)
    {
        var holder = b.Holder;
        if (holder == null) return;
        var m = Tuning.C.Match;
        double held = now - b.HeldSince;
        if (held >= m.HoldWarnAfter && tr.WarnedFor != b.HeldSince)
        {
            tr.WarnedFor = b.HeldSince;
            GameEvents.RaiseBallHoldWarning(b);
        }
        if (held < m.HoldEscapeAfter) return;
        var opp = TeamColors.Other(holder.Team);
        var from = holder.HandPos(b.HolderHand);
        var to = arena!.PadBallPosition(opp);
        if (holder.HeldBall == b) holder.HeldBall = null;
        b.Holder = null; b.State = BallState.Loose; b.LastThrower = null; b.ThrownAt = now;
        b.LaunchArc(from, to, m.LauncherApex);
        ReserveFor(b, opp, to, ArcFlightTime(m.LauncherApex));
        tr.LastState = BallState.Loose; tr.Anchor = from; tr.AnchorSince = now;
    }

    // ------------------------------------------------------------------ Apparitions

    void SpawnOnPad(Team team)
    {
        var spot = PadSpot(team);
        var b = Ball.Spawn(ballsRoot!, spot);
        b.PlaceOnPad(spot);
        ReserveFor(b, team, spot);
    }

    /// <summary>Balle 3 : tir en cloche du lanceur central vers le plot, réservée au plus proche de l'équipe destinataire.</summary>
    void LaunchNormalBall(Team team) => LaunchFromCannon(team, BallKind.Normal);

    void LaunchBomb(Team team)
    {
        LaunchFromCannon(team, BallKind.Bomb);
        GameEvents.RaiseAnnounce("bombe");
    }

    void LaunchFromCannon(Team team, BallKind kind)
    {
        var m = Tuning.C.Match;
        var from = arena!.LauncherMuzzle;
        var to = arena.PadBallPosition(team);
        var b = Ball.Spawn(ballsRoot!, from, kind);
        b.LaunchArc(from, to, m.LauncherApex);
        GameEvents.RaiseCannonFired(b, to);
        ReserveFor(b, team, to, ArcFlightTime(m.LauncherApex));
    }
}
