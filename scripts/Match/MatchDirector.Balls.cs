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
        public Vector3? ReturnPoint;
    }

    readonly Dictionary<Ball, BallTrack> tracks = new();
    float padTimer;
    bool thirdBallDone, specialAnnounced, specialDone, altBall, altBomb;

    void ResetBallRules()
    {
        tracks.Clear();
        padTimer = 0f;
        thirdBallDone = specialAnnounced = specialDone = false;
        nextCannonCan = Tuning.C.Can.CannonFirst;
    }

    // ------------------------------------------------------------------ Comptes

    static bool Alive(Ball b) => GodotObject.IsInstanceValid(b) && !b.IsQueuedForDeletion();

    /// <summary>Balles normales encore en jeu (plots, vol, mains, sol, bouches).</summary>
    public int NormalBallCount() => Ball.All.Count(b => Alive(b) && b.Kind == BallKind.Normal);

    int OwnedBalls(Team t) => Ball.All.Count(b => Alive(b) && b.Kind == BallKind.Normal && b.OwnerTeam == t);

    /// <summary>Maximum de balles normales à cet instant : 2 avant la balle 3 du lanceur, puis 3.</summary>
    public int MaxBallsNow => Binome ? 1 :
        !Practice && RoundTime < Tuning.C.Match.ThirdBallAt ? Tuning.C.Match.MaxBallsEarly : Tuning.C.Match.MaxBalls;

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
        foreach (var t in l.Balconies) if (t.ContainsXZ(p)) Consider(t.Height);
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
        // Réutiliser l'emplacement libéré, y compris au milieu de deux balles.
        float diameter = Tuning.C.Throw.BallRadius * 2f;
        for (int i = 0; i <= Ball.All.Count; i++)
        {
            int offset = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
            var spot = pos + Vector3.Back * (offset * (diameter + .02f));
            if (!Ball.All.Any(b => Alive(b) && b.State == BallState.OnPad &&
                                  b.GlobalPosition.DistanceTo(spot) < diameter)) return spot;
        }
        return pos;
    }

    // ------------------------------------------------------------------ Boucle

    void TickBalls(float dt)
    {
        var m = Tuning.C.Match;

        // Balle 3 : une fois par manche, à ThirdBallAt, si moins de MaxBalls en jeu.
        if (!Practice && !thirdBallDone && RoundTime >= m.ThirdBallAt)
        {
            thirdBallDone = true;
            if (NormalBallCount() < m.MaxBalls) LaunchNormalBall(TeamWithFewestBalls());
        }

        // Plots : moins de balles que le maximum pendant PadRespawnDelay → une balle sur le plot de l'équipe qui en a le moins.
        if (NormalBallCount() < MaxBallsNow)
        {
            padTimer += dt;
            if (padTimer >= (Practice ? Tuning.C.Practice.SupplyDelay : m.PadRespawnDelay))
            {
                padTimer = 0f;
                var placed = SpawnOnPad(TeamWithFewestBalls());
                if (Practice && WaitingForPracticeBall(placed) is { } receiver)
                {
                    var track = new BallTrack { Anchor = placed.GlobalPosition, AnchorSince = GameClock.Now };
                    tracks[placed] = track;
                    BeginCourtReturn(placed, track, receiver);
                }
            }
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

        TickCannonCans();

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
            if (b.Kind is BallKind.Bomb or BallKind.Can) b.Despawn(); else ReturnToPad(b, tr);
            return;
        }
        if (b.Kind == BallKind.Bomb) return;
        if (b.Kind == BallKind.Can) { TickCan(b, tr, now, dt); return; }

        if (b.State != tr.LastState)
        {
            tr.LastState = b.State; tr.Anchor = pos; tr.AnchorSince = now;
            tr.LowSince = -1; tr.ReturnPoint = null;
        }

        switch (b.State)
        {
            case BallState.Held:
                TickHeld(b, tr, now);
                break;
            case BallState.Loose:
                {
                    float h = pos.Y - FloorAt(pos);
                    if (arena.GroundCourt || Practice)
                    {
                        // Le premier contact bas démarre le délai. Les petits
                        // rebonds et le roulage ne le remettent jamais à zéro.
                        if (h < m.GroundHeight && tr.LowSince < 0) tr.LowSince = now;
                        if (tr.LowSince >= 0 && now - tr.LowSince >= (Practice ? Tuning.C.Practice.GroundReturn : m.CourtReturnAfter) &&
                            (!Practice || CanRecyclePracticeBall(b)))
                            BeginCourtReturn(b, tr, Practice ? WaitingForPracticeBall(b) : null);
                        else TickIdle(b, tr, pos, now);
                        break;
                    }
                    if (h < m.GroundHeight)
                    {
                        if (tr.LowSince < 0) tr.LowSince = now;
                        else if (now - tr.LowSince >= m.GroundFloatAfter) { FloatUp(b, tr); break; }
                    }
                    else tr.LowSince = -1;
                    TickIdle(b, tr, pos, now);
                    break;
                }
            case BallState.OnPad:
            case BallState.Floating:
                {
                    if (tr.ReturnPoint is { } to)
                    {
                        MoveCourtReturn(b, tr, to, dt);
                        break;
                    }
                    // Un casque rejoint la partie ou la balle est restée loin
                    // de son destinataire. Réutiliser la même instance libre.
                    if (Practice && now - tr.AnchorSince >= Tuning.C.Practice.SupplyDelay)
                    {
                        tr.AnchorSince = now;
                        if (CanRecyclePracticeBall(b) && WaitingForPracticeBall(b) is { } receiver)
                        {
                            BeginCourtReturn(b, tr, receiver);
                            break;
                        }
                    }
                    if (b.State == BallState.OnPad) break;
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

    // La balle reste la même instance libre, ramassable à l'index. Elle rejoint
    // un point fixe devant le receveur et ne poursuit pas ses déplacements.
    void BeginCourtReturn(Ball b, BallTrack tr, Player? practiceReceiver = null)
    {
        var team = practiceReceiver?.Team ?? TeamWithFewestBalls();
        Player? receiver = practiceReceiver;
        float nearest = float.MaxValue;
        foreach (var p in players)
        {
            if (practiceReceiver != null) break;
            if (p.Team != team || p.HeldBall != null || !p.HandsActive || p.GuardOpen ||
                p.GateBusy || !p.HandTracked[0] && !p.HandTracked[1]) continue;
            if (Ball.All.Any(other => other != b && Alive(other) && other.IsFree &&
                other.ReservedFor == p && other.ReservedUntil > GameClock.Now)) continue;
            // Un joueur en Test 2 m ne peut pas traverser la salle à pied.
            float d = p.HeadPos.DistanceSquaredTo(b.GlobalPosition);
            bool compact = p.IsHuman && (p.Compact || p.Arcade);
            bool preferred = receiver != null && receiver.IsHuman && (receiver.Compact || receiver.Arcade);
            if (receiver != null && (preferred != compact ? preferred : d >= nearest)) continue;
            receiver = p;
            nearest = d;
        }
        if (receiver == null) { ReturnToPad(b, tr, team); return; }
        Vector3 ahead = receiver.Gaze;
        ahead.Y = 0;
        if (ahead.LengthSquared() < .04f) ahead = Vector3.Up.Cross(receiver.Head.Basis.X);
        var to = receiver.Torso + ahead.Normalized() * .42f - Vector3.Up * .08f;
        to.Y = Mathf.Max(receiver.FloorY + .4f, to.Y);
        if (Mathf.Abs(to.X) > arena!.Layout.HalfX - b.Radius || Mathf.Abs(to.Z) > arena.Layout.HalfZ - b.Radius ||
            arena.DistanceToShotObstacle(to) < b.Radius || !arena.LineOfSight(receiver.HeadPos, to) ||
            Ball.All.Any(other => other != b && Alive(other) && other.IsFree &&
                other.GlobalPosition.DistanceTo(to) < 2f * b.Radius))
        {
            ReturnToPad(b, tr, team);
            return;
        }

        PrepareReturn(b);
        b.State = tr.LastState = BallState.Floating;
        tr.ReturnPoint = to;
        tr.FloatTarget = to.Y;
        tr.LowSince = -1;
        float duration = b.GlobalPosition.DistanceTo(to) / Mathf.Max(.1f, Tuning.C.Match.CourtReturnSpeed);
        // Si un casque ne saisit pas le ballon, le prochain service libre
        // revient au suivant dans la file et le premier peut toujours le prendre.
        if (practiceReceiver != null) practiceWaiting[practiceReceiver] = GameClock.Now;
        b.Reserve(receiver, duration + Tuning.C.Match.ReserveSeconds);
    }

    void MoveCourtReturn(Ball b, BallTrack tr, Vector3 to, float dt)
    {
        var receiver = b.ReservedFor;
        var next = b.GlobalPosition.MoveToward(to, Mathf.Max(.1f, Tuning.C.Match.CourtReturnSpeed) * dt);
        if (receiver == null || !receiver.HandsActive || receiver.HeldBall != null)
        {
            ReturnToPad(b, tr, receiver?.Team);
            return;
        }
        if (arena!.DistanceToShotObstacle(next) + .002f < b.Radius || !arena.LineOfSight(b.GlobalPosition, next))
        {
            // Un muret entre la balle au sol et le joueur ne doit pas obliger
            // à traverser la salle. Faire réapparaître la même balle à portée.
            if (receiver.Torso.DistanceTo(to)>.95f || !arena.LineOfSight(receiver.HeadPos,to) ||
                Ball.All.Any(other => other!=b && Alive(other) && other.IsFree &&
                    other.GlobalPosition.DistanceTo(to)<2*b.Radius))
            {
                ReturnToPad(b,tr,receiver.Team);
                return;
            }
            next=to;
            b.ReservedUntil=GameClock.Now+Tuning.C.Match.ReserveSeconds;
        }
        b.GlobalPosition = next;
        if (next != to) return;
        tr.ReturnPoint = null;
        tr.Anchor = to;
        tr.AnchorSince = GameClock.Now;
    }

    static void PrepareReturn(Ball b)
    {
        b.EndThreat();
        b.LastThrower = b.Holder = b.Target = b.ReservedFor = null;
        b.ReservedUntil = 0;
        b.Tier = 0;
        b.IsPass = b.IsCounter = false;
        b.Velocity = b.Spin = Vector3.Zero;
    }

    void ReturnToPad(Ball b, BallTrack tr, Team? destination = null)
    {
        var team = destination ?? TeamWithFewestBalls();
        var spot = PadSpot(team);
        PrepareReturn(b);
        tr.ReturnPoint = null;
        b.PlaceOnPad(spot);
        tr.LastState = BallState.OnPad; tr.LowSince = -1; tr.Anchor = spot; tr.AnchorSince = GameClock.Now;
        ReserveFor(b, team, spot);
    }

    /// <summary>Anti-attente : avertissement à HoldWarnAfter, la balle s'échappe vers le plot adverse à HoldEscapeAfter.</summary>
    void TickHeld(Ball b, BallTrack tr, double now)
    {
        if (Binome) return; // On peut attendre le partenaire, balle en main.
        var holder = b.Holder;
        if (holder == null) return;
        var m = Tuning.C.Match;
        double held = now - b.HeldSince;
        float escapeAfter = Practice && holder.IsHuman ? Tuning.C.Practice.HumanHold : m.HoldEscapeAfter;
        float warnAfter = Practice && holder.IsHuman ? escapeAfter - 2f : m.HoldWarnAfter;
        if (held >= warnAfter && tr.WarnedFor != b.HeldSince)
        {
            tr.WarnedFor = b.HeldSince;
            GameEvents.RaiseBallHoldWarning(b);
        }
        if (held < escapeAfter) return;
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

    Ball SpawnOnPad(Team team)
    {
        var spot = PadSpot(team);
        var b = Ball.Spawn(ballsRoot!, spot);
        b.PlaceOnPad(spot);
        ReserveFor(b, team, spot);
        return b;
    }

    /// <summary>Balle 3 : tir en cloche du lanceur central vers le plot, réservée au plus proche de l'équipe destinataire.</summary>
    void LaunchNormalBall(Team team) => LaunchFromCannon(team, BallKind.Normal);

    void LaunchBomb(Team team)
    {
        LaunchFromCannon(team, BallKind.Bomb);
        GameEvents.RaiseAnnounce("bombe");
    }

    /// <summary>
    /// Canette libre : disparaît après Can.Life s sans être tenue ni lancée ; tenue, elle ne compte pas pour l'anti-attente.
    /// Le tireur humain qui l'a fait sortir la voit venir flotter devant lui après Can.DeliverAfter s.
    /// </summary>
    void TickCan(Ball b, BallTrack tr, double now, float dt)
    {
        var C = Tuning.C.Can;
        // seule une canette libre vieillit : tenue ou en vol, son compteur repart
        if (b.State is BallState.Held or BallState.Flying) b.CanBorn = now;
        // ramassée par quelqu'un : la promesse de livraison tombe
        if (b.State == BallState.Held) b.CanFor = null;
        else if (now - b.CanBorn > C.Life) { b.Despawn(); return; }
        if (b.CanFor is { } p && b.State == BallState.Loose && now - b.CanBorn > C.DeliverAfter)
        {
            var ahead = p.Gaze; ahead.Y = 0;
            if (ahead.LengthSquared() < .04f) ahead = Vector3.Up.Cross(p.Head.Basis.X);
            var to = p.Torso + ahead.Normalized() * .42f - Vector3.Up * .08f;
            to.Y = Mathf.Max(p.FloorY + .4f, to.Y);
            // mains pleines ou vue bouchée : on réessaie plus tard (jusqu'à Can.Life), la récompense n'est pas perdue
            if (p.HeldBall == null && p.HandsActive && arena!.LineOfSight(p.HeadPos, to))
            {
                b.CanFor = null;
                PrepareReturn(b);
                b.State = tr.LastState = BallState.Floating;
                tr.ReturnPoint = to;
                b.Reserve(p, C.Life);
            }
        }
        if (b.State == BallState.Floating && tr.ReturnPoint is { } goal)
        {
            if (b.ReservedFor is not { HandsActive: true, HeldBall: null }) { b.State = tr.LastState = BallState.Loose; tr.ReturnPoint = null; return; }
            b.GlobalPosition = b.GlobalPosition.MoveToward(goal, Mathf.Max(.1f, Tuning.C.Match.CourtReturnSpeed) * dt);
            if (b.GlobalPosition.IsEqualApprox(goal)) tr.ReturnPoint = null;
        }
    }

    /// <summary>Canettes à lancer encore en jeu.</summary>
    public int LiveCans() => Ball.All.Count(b => Alive(b) && b.Kind == BallKind.Can);

    /// <summary>
    /// Canette à lancer crachée par un distributeur (Le Quartier) : libre, lancée depuis <paramref name="from"/> à la
    /// vitesse donnée. Refusée hors d'une manche en cours, sur un casque client, ou au-delà de Can.MaxAlive.
    /// </summary>
    public Ball? SpawnCan(Vector3 from, Vector3 velocity, Player? shooter = null)
    {
        var C = Tuning.C.Can;
        if (!C.Enabled || ballsRoot == null || RoomClient.Current != null || Phase != MatchPhase.Playing) return null;
        // plein : un tir humain visé remplace une canette orpheline (au sol, sans destinataire), sinon refus
        if (LiveCans() >= C.MaxAlive && !(shooter is { IsHuman: true } && FreeOrphanCan()))
            return null;
        var b = Ball.Spawn(ballsRoot, from, BallKind.Can);
        b.State = BallState.Loose;
        b.Velocity = velocity;
        b.LastThrower = null;
        // la récompense d'un tir visé : la canette vient flotter devant le tireur humain, dans tous les modes
        if (shooter is { IsHuman: true }) b.CanFor = shooter;
        return b;
    }

    bool FreeOrphanCan()
    {
        var orphan = Ball.All.Where(b => Alive(b) && b.Kind == BallKind.Can && b.State == BallState.Loose && b.CanFor == null)
            .OrderBy(b => b.CanBorn).FirstOrDefault();
        if (orphan == null) return false;
        orphan.Despawn();
        return true;
    }

    /// <summary>
    /// Cartes sans distributeur : le lanceur central tire une canette en cloche vers le plot de l'équipe menée
    /// (Can.CannonFirst puis toutes les Can.CannonEvery s), pour que la canette existe sur toutes les cartes.
    /// </summary>
    void TickCannonCans()
    {
        var C = Tuning.C.Can;
        if (Practice || !C.Enabled || C.CannonEvery <= 0f || Quartier.Active || RoomClient.Current != null || Phase != MatchPhase.Playing) return;
        if (RoundTime < nextCannonCan) return;
        nextCannonCan += C.CannonEvery;
        if (LiveCans() >= C.MaxAlive) return;
        // en cloche vers le milieu de la moitié de l'équipe menée, au sol : à qui ira la chercher le premier
        var from = arena!.LauncherMuzzle;
        // une fois chaque camp : celui qui mène y a droit aussi
        altCan = !altCan;
        var team = altCan ? Team.Orange : Team.Bleu;
        var pad = arena.PadBallPosition(team);
        var to = from.Lerp(pad, C.CannonReach);
        to.Y = 0.25f;
        var b = Ball.Spawn(ballsRoot!, from, BallKind.Can);
        b.LaunchArc(from, to, Tuning.C.Match.LauncherApex);
        AudioDirector.Current?.Play3D("lancer_fort", from, -2f, 1.15f);
        // un joueur qui ne marche pas (Test 2 m) se la fait apporter
        b.CanFor = Player.All.FirstOrDefault(p => p.IsHuman && p.Compact && p.Team == team && !p.IsGhost);
    }

    float nextCannonCan = float.MaxValue;
    bool altCan;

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
