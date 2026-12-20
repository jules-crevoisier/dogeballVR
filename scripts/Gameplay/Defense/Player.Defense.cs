using Godot;

namespace EvaArene;

/// <summary>Résultat de l'évaluation de défense d'un joueur face à une balle (attrape, bouclier, parade, bombe, coup à la main).</summary>
internal struct DefenseHit
{
    public const int None = 0, Catch = 1, Shield = 2, Parry = 3, BombBlow = 4, HandHit = 5;
    public int Kind;
    public Player? Who;
    public HandSide Hand;
    public bool Perfect, IsTarget;
    public float S;

    public int Rank => Kind switch { Catch => 100 + (Perfect ? 10 : 0) + (IsTarget ? 1 : 0), Shield => 60, Parry => 50, BombBlow => 40, HandHit => 30, _ => 0 };
}

/// <summary>
/// Lot « cœur de jeu » : défense (GDD § 4 « Défense », § States « Attrape »). Machine Prêt → Garde → Attrapé / Désarmé :
/// fermer le grip ouvre une fenêtre de 0,45 s ; la balle qui entre dans le volume de la main pendant la fenêtre est attrapée
/// si le nombre de touches suffit ; sinon (ou fenêtre écoulée sans balle) on est désarmé 0,6 s.
/// </summary>
public partial class Player
{
    // --- Fenêtre d'attrape ---
    bool windowOpen, windowTwo;
    double windowStart, windowEnd;
    HandSide windowFirst;
    readonly double[] gripAt = { -10, -10 };
    readonly bool[] prevGrip = new bool[2];
    // --- États de mains ---
    double stunUntil, disarmUntil, disarmStart;
    // --- Parade ---
    Ball? sweepBall; double sweepPunishAt;
    double shieldMovedAt = -10;

    public bool GuardOpen => windowOpen;

    /// <summary>Branchée par le lot objets : le grip de cette main prend une caisse (GDD : « prendre une caisse n'ouvre aucune fenêtre d'attrape et ne désarme jamais »).</summary>
    public static System.Func<Player, HandSide, bool>? GripTakesCrate;

    void TickHandsTimers(double now)
    {
        if (Compact && windowOpen && !Grip[0] && !Grip[1]) windowOpen = false;
        if (windowOpen && now > windowEnd)
        {
            windowOpen = false;
            // Une prise à vide en petit espace ne doit pas neutraliser les deux mains.
            if (!Compact) StartDisarm(now);
        }
        if (HandVelocity[0].Length() >= Tuning.C.Items.ShieldRaiseSpeed) shieldMovedAt = now;
    }

    void UpdateHandsState(double now)
    {
        var D = Tuning.C.Defense;
        HandsState s;
        if (now < stunUntil) s = HandsState.Stunned;
        else if (now < disarmUntil) s = HandsState.Disarmed;
        else if (windowOpen) s = HandsState.Guard;
        else if (HeldBall != null && HeldBall.Kind == BallKind.Bomb) s = HandsState.BombCarrier;
        else s = HandsState.Free;
        // le lot objets peut poser Defusing : on ne l'écrase pas tant qu'aucun état plus fort ne s'applique
        if (HandsState == HandsState.Defusing && s is HandsState.Free or HandsState.BombCarrier) s = HandsState.Defusing;
        HandsState = s;
        CatchReady01 = s == HandsState.Stunned ? 0f
            : s == HandsState.Disarmed ? Mathf.Clamp((float)((now - disarmStart) / D.Disarm), 0f, 0.99f)
            : windowOpen ? 0.5f : 1f;
    }

    void StartDisarm(double now)
    {
        disarmStart = now; disarmUntil = now + Tuning.C.Defense.Disarm;
        HandsState = HandsState.Disarmed;
        GameEvents.RaiseDisarmed(this);
    }

    /// <summary>Étourdit ce joueur (sa balle vient d'être attrapée) : mains grisées, ni attrape, ni parade, ni lancer.</summary>
    internal void ApplyStun(float seconds)
    {
        double now = GameClock.Now;
        stunUntil = now + seconds; HandsState = HandsState.Stunned;
        windowOpen = false; sweepBall = null;
        ClearThrowState();
        GameEvents.RaiseStunned(this, seconds);
    }

    void CloseWindowCaught() { windowOpen = false; sweepBall = null; }

    // ------------------------------------------------------------------ grips : ramassage, passe, fenêtre

    bool HandCounts(int h) => !(h == (int)HandSide.Left && ActiveItem == ItemKind.Shield);

    internal bool TryHandOff(HandSide receiving)
    {
        int to = (int)receiving, from = (int)HeldHand;
        if (!IsHuman || HeldBall == null || from == to || !Grip[to] || !HandCounts(to) ||
            !HandTracked[from] || !HandTracked[to] || !HandsActive ||
            Hands[to].Origin.DistanceTo(Hands[from].Origin) > .32f) return false;
        // Attraper à deux mains ne doit jamais voler la balle à la première main.
        if (!Arcade && Grip[from]) return false;
        var since = HeldBall.HeldSince;
        GiveBall(HeldBall, receiving);
        HeldBall.HeldSince = since;
        return true;
    }

    internal float CatchWindow => Tuning.C.Defense.Window * (Compact ? 1.15f : IsHuman && !Arcade ? .78f : 1f);

    bool IncomingSoon()
    {
        foreach (var b in Ball.All)
        {
            if (b.State != BallState.Flying || b.IsPass || b.LastThrower == null || b.LastThrower.Team == Team) continue;
            var rel = b.GlobalPosition - Torso;
            float t = -rel.Dot(b.Velocity) / Mathf.Max(1f, b.Velocity.LengthSquared());
            if (t >= 0 && t <= CatchWindow && (b.Target == this || (rel + b.Velocity * t).Length() < .85f)) return true;
        }
        return false;
    }

    void TickGrips(double now)
    {
        var D = Tuning.C.Defense;
        for (int h = 0; h < 2; h++)
        {
            bool edge = Grip[h] && !prevGrip[h];
            prevGrip[h] = Grip[h];
            if (!edge) continue;
            if (IsGhost || !HandsActive || !HandCounts(h)) continue;
            if (HeldBall != null)
            {
                TryHandOff((HandSide)h);
                continue;
            }
            gripAt[h] = now;
            if (windowOpen)
            {
                if (h != (int)windowFirst && !windowTwo && now - gripAt[(int)windowFirst] <= D.TwoHandGap)
                {
                    windowTwo = true; GameEvents.RaiseGuardOpened(this, true);
                }
                continue;
            }
            // La grande portée du ramassage 2 m ne doit pas prendre une balle au sol à la place du catch.
            var free = Compact && IncomingSoon() ? null : FindFreeBallNear((HandSide)h);
            if (free != null)
            {
                // ramassage d'une balle libre : pas de recharge
                GiveBall(free, (HandSide)h);
                GameEvents.RaiseBallPicked(free, this);
                continue;
            }
            if (GripTakesCrate != null && GripTakesCrate(this, (HandSide)h)) continue;   // caisse à portée : ni fenêtre, ni désarmement
            if (PassInbound()) continue;                      // un grip trop tôt devant une passe ne désarme pas
            windowOpen = true; windowTwo = false; windowFirst = (HandSide)h;
            windowStart = now; windowEnd = now + CatchWindow;
            GameEvents.RaiseGuardOpened(this, false);
        }
    }

    Ball? FindFreeBallNear(HandSide h)
    {
        var D = Tuning.C.Defense;
        Ball? best = null; float bd = Arcade || Compact ? Mathf.Max(1.15f, D.PickupRadius) : D.PickupRadius;
        foreach (var b in Ball.All)
        {
            if (!b.IsFree || b.IsReservedAgainst(this)) continue;
            float d = b.GlobalPosition.DistanceTo(Hands[(int)h].Origin);
            if (d <= bd && (!(Arcade || Compact) || Sight.Clear(this, Hands[(int)h].Origin, b.GlobalPosition))) { bd = d; best = b; }
        }
        return best;
    }

    bool PassInbound()
    {
        foreach (var b in Ball.All)
            if (b.State == BallState.Flying && b.IsPass && b.Target == this && b.LastThrower != null && b.LastThrower.Team == Team) return true;
        return false;
    }

    /// <summary>Réception d'une passe d'un coéquipier : grip fermé et balle à moins de 0,5 m d'une main libre, sans recharge.</summary>
    void TickReceivePass(double now)
    {
        if (HeldBall != null || !HandsActive) return;
        var D = Tuning.C.Defense;
        foreach (var b in Ball.All)
        {
            if (b.State != BallState.Flying || !b.IsPass || b.LastThrower == null || b.LastThrower.Team != Team || b.LastThrower == this) continue;
            for (int h = 0; h < 2; h++)
            {
                if (!HandCounts(h) || (IsHuman && !HandTracked[h])) continue;
                if (!Grip[h] && (b.Target != this || Hands[h].Origin.DistanceTo(b.GlobalPosition) > .19f)) continue;
                if (Hands[h].Origin.DistanceTo(b.GlobalPosition) > D.PassCatchDist) continue;
                ReceivePass(b, (HandSide)h);
                return;
            }
        }
    }

    void ReceivePass(Ball ball, HandSide hand)
    {
        var thrower = ball.LastThrower;
        int tier = Mathf.Min(1, ball.Tier + 1);                 // +1 palier, plafonné au palier 1 (décision n° 1)
        windowOpen = false;
        ball.EndThreat();
        GiveBall(ball, hand);
        ball.Tier = tier;
        AssistUntil = GameClock.Now + Tuning.C.Throw.AssistWindow;
        GameEvents.RaiseCaught(this, thrower, ball, false, true);
    }

    // ------------------------------------------------------------------ évaluation (appelée par la balle à chaque pas)

    Vector3 ShieldCenter => Hands[0].Origin + Hands[0].Basis * new Vector3(0, 0, 0.15f);

    internal DefenseHit EvaluateDefense(Ball ball, Vector3 a, Vector3 b, double now)
    {
        var none = new DefenseHit();
        if (IsGhost) return none;
        var thrower = ball.LastThrower;
        if (thrower != null && thrower.Team == Team) return none;
        var D = Tuning.C.Defense;
        var tgt = ball.Target;
        // garde du corps : pas de « bouclier humain » à moins de 0,8 m du coéquipier visé
        if (tgt != null && tgt != this && tgt.Team == Team && tgt.Torso.DistanceTo(Torso) < D.TargetOnlyNear) return none;
        bool isTarget = tgt == this;

        if (ActiveItem == ItemKind.Shield)
        {
            float ds = ThrowMath.SegmentPointDist(a, b, ShieldCenter, out float ss);
            if (ds <= D.ShieldRadius + ball.Radius) return new DefenseHit { Kind = DefenseHit.Shield, Who = this, S = ss, IsTarget = isTarget };
        }
        if (!HandsActive) return none;

        if (windowOpen && HeldBall == null)
        {
            int bestH = -1; float bestD = float.MaxValue, bestS = 0;
            for (int h = 0; h < 2; h++)
            {
                if (!HandCounts(h)) continue;
                // En prise à une main, ne pas transférer la balle à la paume ouverte la plus proche.
                if (IsHuman && (!HandTracked[h] || !Grip[h] || (!Compact && !windowTwo && h != (int)windowFirst))) continue;
                float d = ThrowMath.SegmentPointDist(a, b, Hands[h].Origin, out float s);
                if (d <= D.CatchMagnet + (Arcade ? .15f : Compact ? .035f : IsHuman ? -.1f : 0f) && d < bestD) { bestD = d; bestH = h; bestS = s; }
            }
            if (bestH < 0) return none;
            bool needTwo = ball.Kind == BallKind.Bomb || (!Arcade && !Compact && ball.Tier >= 2);
            bool two = windowTwo && (!IsHuman || Grip[0] && Grip[1] && HandTracked[0] && HandTracked[1]) && Hands[0].Origin.DistanceTo(Hands[1].Origin) <= D.TwoHandMaxDist;
            if (needTwo && !two)
                return new DefenseHit { Kind = ball.Kind == BallKind.Bomb ? DefenseHit.BombBlow : DefenseHit.HandHit, Who = this, Hand = (HandSide)bestH, S = bestS, IsTarget = isTarget };
            bool perfect = ball.Kind != BallKind.Bomb && !(two && !needTwo) && now - windowStart <= D.Perfect + 1e-4;
            return new DefenseHit { Kind = DefenseHit.Catch, Who = this, Hand = (HandSide)bestH, Perfect = perfect, IsTarget = isTarget, S = bestS };
        }

        // hors fenêtre : parade de la paume (main libre qui avance), bombe ou palier 3 touchent la main
        for (int h = 0; h < 2; h++)
        {
            if (HeldBall != null && (int)HeldHand == h) continue;
            if (!HandCounts(h)) continue;
            float d = ThrowMath.SegmentPointDist(a, b, Hands[h].Origin, out float s);
            if (IsHuman && (Grip[h] || !HandTracked[h])) continue;
            if (d > D.CatchRadius) continue;
            if (ball.Kind == BallKind.Bomb) return new DefenseHit { Kind = DefenseHit.BombBlow, Who = this, Hand = (HandSide)h, S = s, IsTarget = isTarget };
            if (ball.Tier > D.ParryMaxTier) return new DefenseHit { Kind = DefenseHit.HandHit, Who = this, Hand = (HandSide)h, S = s, IsTarget = isTarget };
            var toBall = ball.GlobalPosition - Hands[h].Origin;
            var dirToBall = toBall.LengthSquared() > 1e-6f ? toBall.Normalized() : -ball.Velocity.Normalized();
            if (HandVelocity[h].Dot(dirToBall) >= D.ParryMinSpeed)
                return new DefenseHit { Kind = DefenseHit.Parry, Who = this, Hand = (HandSide)h, S = s, IsTarget = isTarget };
        }
        return none;
    }

    // ------------------------------------------------------------------ effets (appelés par la balle)

    internal void ApplyCatch(Ball ball, HandSide hand, bool perfect)
    {
        var D = Tuning.C.Defense;
        double now = GameClock.Now;
        var thrower = ball.LastThrower;
        bool pass = ball.IsPass;
        ball.EndThreat();
        CloseWindowCaught();
        bool live = thrower != null && thrower.Team != Team && !pass && !thrower.IsGhost;
        GiveBall(ball, hand);
        ball.Tier = ball.Kind == BallKind.Bomb ? 0 : (perfect ? 1 : 0);       // repart au palier 0 (+1 si parfaite)
        GameEvents.RaiseCaught(this, thrower, ball, perfect, pass);
        if (live)
        {
            thrower!.ApplyStun(perfect ? D.StunPerfect : D.StunNormal);
            CounterTarget = thrower; CounterUntil = now + Tuning.C.Throw.CounterWindow;
            GameEvents.RaiseCounterReady(this, thrower);
        }
    }

    internal void ApplyParry(Ball ball)
    {
        var dir = ball.GlobalPosition - Hands[0].Origin;   // remplacé ci-dessous par la main la plus proche
        float bd = float.MaxValue;
        for (int h = 0; h < 2; h++)
        {
            float d = ball.GlobalPosition.DistanceTo(Hands[h].Origin);
            if (d < bd) { bd = d; dir = ball.GlobalPosition - Hands[h].Origin; }
        }
        float speed = ball.Velocity.Length();
        dir = dir.LengthSquared() > 1e-6f ? dir.Normalized() : -ball.Velocity.Normalized();
        dir = (-ball.Velocity.Normalized() + dir * .4f + Vector3.Up * .38f).Normalized();
        ball.EndThreat();
        ball.Target = null; ball.IsPass = false; ball.IsCounter = false;
        ball.Velocity = dir * Mathf.Max(4f, speed * .74f);
        ball.State = BallState.Loose;
        sweepBall = null;
        GameEvents.RaiseParried(this, ball);
    }

    /// <summary>Touche du corps : un cœur de moins ; à 0, fantôme, balle lâchée, KnockedOut (le lot match gère la suite).</summary>
    internal void TakeHit(Ball ball, Player? by, Vector3 at)
    {
        Hearts--;
        GameEvents.RaiseHit(this, by, ball, at);
        if (Hearts <= 0)
        {
            Hearts = 0;
            ResetCombat();
            Position = PositionState.Ghost;
            GameEvents.RaiseKnockedOut(this, by);
        }
    }

    // ------------------------------------------------------------------ parade dans le vide (punition)

    void TickParryJudge(double now)
    {
        var D = Tuning.C.Defense;
        if (sweepBall != null && now >= sweepPunishAt)
        {
            sweepBall = null;
            if (HandsActive && !windowOpen) StartDisarm(now);
            return;
        }
        if (sweepBall != null || windowOpen || !HandsActive) return;
        for (int h = 0; h < 2; h++)
        {
            if (HeldBall != null && (int)HeldHand == h) continue;
            if (IsHuman && (Grip[h] || !HandTracked[h])) continue;
            if (!HandCounts(h) || HandVelocity[h].Length() < D.ParryMinSpeed) continue;
            foreach (var b in Ball.All)
            {
                if (b.State != BallState.Flying || b.LastThrower == null || b.LastThrower.Team == Team || b.IsPass) continue;
                var rel = b.GlobalPosition - Hands[h].Origin; var v = b.Velocity; float vv = v.LengthSquared();
                if (vv < 1f) continue;
                float tca = Mathf.Clamp(-rel.Dot(v) / vv, 0f, D.Window);
                if ((rel + v * tca).Length() > D.ParryJudgeDist) continue;
                sweepBall = b; sweepPunishAt = now + tca + D.SweepSlack;
                return;
            }
        }
    }

    // ------------------------------------------------------------------ bouclier

    internal bool ShieldRaisedRecently(double now) => now - shieldMovedAt <= Tuning.C.Items.ShieldRaiseWindow;
}
