using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>Entraînement en continu. La régie utilise les quatre mêmes places et les mêmes règles de contact que le match.</summary>
public partial class MatchDirector
{
    readonly HashSet<Player> practiceHumans = new();
    readonly Dictionary<Player, double> practiceWaiting = new();
    readonly Dictionary<Player, double> nextPracticeShot = new();
    bool practiceRunning;
    readonly HashSet<Player> vacant = new();

    // Garder les quatre identifiants du protocole Quest. Les places non utilisées
    // sont hors de la piste, sans pilote, sans cible et sans retour après un K.O.
    internal void Vacate(Player p)
    {
        if (p.Driver is BotDriver) p.Driver = null;
        if (vacant.Add(p))
        {
            foreach (var b in Ball.All)
                if (Alive(b) && (b.Holder == p || b.Target == p || b.ReservedFor == p))
                {
                    b.EndThreat();
                    b.Despawn();
                }
            p.ResetForLesson();
            p.ChangeDeck(0,0);
            p.HandTracked[0] = p.HandTracked[1] = false;
            p.Teleport(new Vector3(p.Team == Team.Orange ? -18 : 18, -8, 10 + p.Slot * 2));
            ghostSince.Remove(p);
            invulnUntil.Remove(p);
            practiceHumans.Remove(p);
            practiceWaiting.Remove(p);
            nextPracticeShot.Remove(p);
        }
        p.Visible = false;
        p.Position = PositionState.Ghost;
        AbsentPlayers.Add(p);
    }

    internal void Occupy(Player p)
    {
        if (!vacant.Remove(p)) return;
        AbsentPlayers.Remove(p);
        p.Visible = true;
        p.Position = PositionState.InPlay;
        p.HandTracked[0] = p.HandTracked[1] = true;
        p.Teleport(arena!.StartMark(p.Team, p.Slot) + Vector3.Up * p.StandingHeight);
        if (!p.IsHuman && p.Driver == null)
            p.Driver = new BotDriver(p) { SkillOverride = Tuning.C.Vitrine.StartSkill, PassBias = .45f };
    }

    void ClearPractice()
    {
        if (!Binome && vacant.Count > 0)
            foreach (var p in players) Occupy(p);
        if (!practiceRunning) return;
        // Transition de la régie vers le match sans débrancher les casques.
        // Le prochain service sera le même que pour une nouvelle compétition.
        practiceRunning = false;
        foreach (var b in Ball.All) if (Alive(b)) b.EndThreat();
        foreach (var p in players) p.ResetForLesson();
        practiceHumans.Clear();
        practiceWaiting.Clear();
        nextPracticeShot.Clear();
    }

    void StartPractice()
    {
        practiceRunning = true;
        TickPracticeSeats();
        if (Binome)
        {
            // Un seul service : l'autre joueur a les deux mains libres pour recevoir.
            if (players.FirstOrDefault(p => p.IsHuman) is { } firstPlayer) GiveBallInHand(firstPlayer);
            SetPhase(MatchPhase.Playing);
            return;
        }
        // Une balle par camp, en priorité au casque. Les partenaires restent
        // libres de recevoir une passe. Le troisième ballon arrive ensuite.
        foreach (var team in new[] { Team.Orange, Team.Bleu })
        {
            var first = players.FirstOrDefault(p => p.Team == team && p.IsHuman)
                ?? players.FirstOrDefault(p => p.Team == team);
            if (first != null) GiveBallInHand(first);
        }
        SetPhase(MatchPhase.Playing);
    }

    // Un casque peut reprendre la place d'un bot en pleine séance. Il garde
    // le ballon de ce poste mais ni son stun, ni son verrou, ni ses dégâts.
    void TickPracticeSeats()
    {
        double now = GameClock.Now;
        foreach (var p in players)
        {
            if (!p.IsHuman)
            {
                if (Binome) Vacate(p);
                if (practiceHumans.Remove(p))
                {
                    practiceWaiting.Remove(p);
                    nextPracticeShot.Remove(p);
                }
                continue;
            }
            if (practiceHumans.Add(p))
            {
                Occupy(p);
                var held = p.HeldBall;
                p.ResetForLesson();
                if (held != null && Alive(held))
                {
                    bool left = RoomHost.Wanted ? p.LeftServe : ShowcaseSettings.LeftHanded;
                    p.GiveBall(held, left ? HandSide.Left : HandSide.Right);
                }
                ghostSince.Remove(p);
                if (p.IsGhost) p.Position = PositionState.InPlay;
                p.Hearts = lastHearts[p] = Tuning.C.Match.Hearts;
                lastDamage[p] = now;
                p.Invulnerable = true;
                invulnUntil[p] = now + Tuning.C.Match.RespawnInvuln;
            }
            if (p.HeldBall != null || p.IsGhost) practiceWaiting.Remove(p);
            else practiceWaiting.TryAdd(p, now);
        }
    }

    // Les deux bots adverses laissent une seule fenêtre pour se remettre
    // en garde. Cela ne change ni l'invulnérabilité, ni les tirs entre humains.
    internal bool PracticeShotReady(Player target) =>
        !nextPracticeShot.TryGetValue(target, out var next) || GameClock.Now >= next;

    internal void RememberPracticeShot(Player target)
    {
        if (target.IsHuman) nextPracticeShot[target] = GameClock.Now + Tuning.C.Practice.BotShotGap;
    }

    // Servir d'abord le casque qui attend depuis le plus longtemps, y compris
    // après une arrivée tardive. Éviter les mains occupées et les doubles envois.
    Player? WaitingForPracticeBall(Ball ball)
    {
        Player? next = null;
        double oldest = double.MaxValue;
        foreach (var (p, since) in practiceWaiting)
        {
            if (since >= oldest || p.HeldBall != null || !p.HandsActive || p.GuardOpen ||
                p.GateBusy || !p.HandTracked[0] && !p.HandTracked[1]) continue;
            bool served = false;
            foreach (var other in Ball.All)
            {
                if (other == ball || !Alive(other)) continue;
                if (other.State == BallState.Flying && other.Target == p ||
                    other.IsFree && !other.IsReservedAgainst(p) &&
                    (other.ReservedFor == p && other.ReservedUntil > GameClock.Now ||
                     other.GlobalPosition.DistanceSquaredTo(p.Torso) < 1f))
                {
                    served = true;
                    break;
                }
            }
            if (!served) { next = p; oldest = since; }
        }
        return next;
    }

    // Ne jamais retirer un ballon qui vient d'être servi ou va être pris.
    bool CanRecyclePracticeBall(Ball ball)
    {
        if (ball.ReservedFor != null && ball.ReservedUntil > GameClock.Now) return false;
        foreach (var p in players)
        {
            if (p.HeldBall != null || !p.HandsActive) continue;
            if (p.HandPos(HandSide.Left).DistanceSquaredTo(ball.GlobalPosition) < .45f * .45f ||
                p.HandPos(HandSide.Right).DistanceSquaredTo(ball.GlobalPosition) < .45f * .45f)
                return false;
        }
        return true;
    }
}
