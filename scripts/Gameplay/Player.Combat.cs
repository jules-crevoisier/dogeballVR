using Godot;

namespace EvaArene;

/// <summary>
/// Lot « cœur de jeu » : armer, verrouiller (F2), charger, lâcher (F3) d'un joueur.
/// GDD design/gdd/eva-vr-arene-partagee.md § 3 « Lancer », formules F2, F3, F6, Edge Cases.
/// Tout est jugé ici à partir de la pose (tête + mains) écrite par le pilote ; le pilote appelle seulement <see cref="Release"/>.
/// </summary>
public partial class Player
{
    // Le pilote VR fournit un front d’appui puis un relâchement. Aucun geste requis en salon.
    internal bool Compact;
    internal bool Arcade;
    internal bool ArcadeCharging;
    internal bool Assisted => IsHuman && (Compact || Arcade);
    internal float Charge01 => RoomClient.Current != null ? RemoteCharge :
        Mathf.Clamp(chargeTime / Mathf.Max(.001f, Tuning.C.Throw.TierEvery * Tuning.C.Throw.ChargeMaxTier), 0, 1);
    internal float RemoteCharge;
    internal bool RemoteHuman;
    internal bool PassPossible(Player mate) => HeldBall != null && HandsActive && IsMateLockable(mate)
        && mate.HeldBall == null && HandTracked[(int)HeldHand] && HasLos(mate);
    internal void ArcadeRelease()
    {
        if (!Arcade || !Armed || HeldBall == null || !HandsActive || !HandTracked[(int)HeldHand]) return;
        var aim = LockTarget != null && !LockBlocked ? (LockTarget.Torso - HeldBall.GlobalPosition).Normalized() : Gaze;
        Release(HeldHand, aim * 10f, Vector3.Zero);
    }

    // --- Armement ---
    Vector3 yawForward = Vector3.Zero;
    float frontTimer, trackLostTime, chargeTime, timeAtMax, switchTimer;
    bool chargeFrozen;
    double throwGraceUntil;
    Player? threatened;
    bool perchAvailable = true;
    /// <summary>Fin de la fenêtre de passe décisive (verrou immédiat) ; réglée à la réception d'une passe.</summary>
    internal double AssistUntil;
    /// <summary>Fin de la fenêtre de contre (F6) ; réglée à l'attrape.</summary>
    internal double CounterUntil;

    /// <summary>Donne <paramref name="ball"/> à ce joueur dans <paramref name="hand"/> (ramassage, attrape, balle de départ). Remet palier de charge et verrou à zéro.</summary>
    public void GiveBall(Ball ball, HandSide hand)
    {
        HeldBall = ball; HeldHand = hand;
        ball.State = BallState.Held; ball.Holder = this; ball.HolderHand = hand; ball.HeldSince = GameClock.Now;
        ball.Velocity = Vector3.Zero; ball.Target = null; ball.IsPass = false; ball.IsCounter = false;
        ball.GlobalPosition = ball.HoldPosition(this, hand);
        ClearThrowState();
    }

    /// <summary>Lâche la balle tenue (KO, tests) : elle devient libre et tombe.</summary>
    public void DropBall()
    {
        var b = HeldBall;
        if (b == null) return;
        HeldBall = null;
        b.Holder = null; b.State = BallState.Loose; b.Velocity = new Vector3(0, 0.5f, 0); b.Tier = 0;
        ClearThrowState();
    }

    void TickCombat(double delta)
    {
        float dt = (float)delta; double now = GameClock.Now;
        if (IsGhost) { ResetCombat(); return; }
        if (Level != 2) perchAvailable = true;
        if (CounterTarget != null && (now > CounterUntil || CounterTarget.IsGhost)) CounterTarget = null;
        if (HeldBall != null && (HeldBall.State != BallState.Held || HeldBall.Holder != this)) HeldBall = null;
        TickHandsTimers(now);
        TickArm(now, dt);
        TickLock(now, dt);
        TickGrips(now);
        TickReceivePass(now);
        TickParryJudge(now);
        UpdateHandsState(now);
    }

    partial void OnTick(double delta) => TickCombat(delta);

    void ResetCombat()
    {
        ClearThrowState();
        windowOpen = false; sweepBall = null; CounterTarget = null; stunUntil = 0; disarmUntil = 0;
        if (HeldBall != null) DropBall();
    }

    bool AssistLive(double now) => HeldBall != null && HandsActive && now <= AssistUntil;

    // ------------------------------------------------------------------ armer + charger

    void TickArm(double now, float dt)
    {
        var T = Tuning.C.Throw;
        var ball = HeldBall;
        if (ball == null || !HandsActive) { ClearThrowState(); return; }
        int h = (int)HeldHand;
        if (!HandTracked[h])
        {
            // tolérance de perte de suivi : on garde l'état 0,5 s, sans le faire avancer
            trackLostTime += dt;
            if (trackLostTime > T.TrackingGrace) ClearThrowState();
            return;
        }
        trackLostTime = 0f;
        // En petit espace, garder la balle suffit. Pas de pose obligatoire ni de perte de charge.
        if (Compact && IsHuman)
        {
            if (!Armed) StartArm();
            if (ChargeTier < T.ChargeMaxTier) AdvanceCharge(dt);
            return;
        }
        if (Arcade)
        {
            if (!ArcadeCharging) { ClearThrowState(); return; }
            if (!Armed) StartArm();
            AdvanceCharge(dt);
            return;
        }
        var flat = new Vector3(Gaze.X, 0, Gaze.Z);
        if (flat.LengthSquared() > 0.04f) yawForward = flat.Normalized();
        else if (yawForward == Vector3.Zero) yawForward = Vector3.Right;
        var rel = Hands[h].Origin - HeadPos;
        float behind = -rel.Dot(yawForward);           // > 0 : derrière le plan des épaules
        bool heightOk = rel.Y >= -T.ArmMinBelowHead;
        float fwdSpeed = HandVelocity[h].Dot(yawForward);

        if (!Armed)
        {
            if (behind >= (Compact ? -.09f : T.ArmBehind) && heightOk) StartArm();
        }
        else if (!heightOk) Disarm(now);
        else
        {
            frontTimer = behind <= -T.DisarmFront ? frontTimer + dt : 0f;
            if (frontTimer >= T.DisarmFrontTime) Disarm(now);
        }

        if (Armed)
        {
            if (fwdSpeed > T.ChargeFreezeSpeed) chargeFrozen = true;     // le geste de lancer fige la charge
            else if (fwdSpeed < -0.3f) chargeFrozen = false;
            if (!chargeFrozen) AdvanceCharge(dt);
        }
        else if (now > throwGraceUntil && !AssistLive(now)) ClearThrowState();
        else if (now > throwGraceUntil) { ChargeTier = 0; }
    }

    void StartArm()
    {
        Armed = true; chargeTime = 0f; timeAtMax = 0f; frontTimer = 0f; chargeFrozen = false; switchTimer = 0f; throwGraceUntil = 0;
        ChargeTier = 0;
    }

    /// <summary>Désarmé : la charge et le verrou restent <c>ThrowGrace</c> s pour un lâcher tardif, puis c'est une feinte (charge à 0).</summary>
    void Disarm(double now)
    {
        Armed = false; chargeFrozen = false; frontTimer = 0f;
        throwGraceUntil = now + Tuning.C.Throw.ThrowGrace;
    }

    void AdvanceCharge(float dt)
    {
        var T = Tuning.C.Throw;
        chargeTime += dt;
        int tier = Mathf.Min(T.ChargeMaxTier, (int)(chargeTime / T.TierEvery + 1e-4f));
        if (tier >= T.ChargeMaxTier)
        {
            timeAtMax += dt;
            if (!Assisted && timeAtMax > T.OverheatAfter)
            {
                // surchauffe : retombe d'un palier, la montée reprend
                tier = T.ChargeMaxTier - 1; chargeTime = T.TierEvery * tier; timeAtMax = 0f;
                ChargeTier = tier;
                GameEvents.RaiseOverheat(this);
                GameEvents.RaiseChargeTier(this, tier);
                return;
            }
        }
        else timeAtMax = 0f;
        if (tier != ChargeTier) { ChargeTier = tier; GameEvents.RaiseChargeTier(this, tier); }
    }

    /// <summary>Remet armé, charge, verrou à zéro (événements compris).</summary>
    void ClearThrowState(bool keepLock = false)
    {
        if (!Armed && ChargeTier == 0 && LockTarget == null && !LockBlocked && throwGraceUntil == 0 && !chargeFrozen) return;
        Armed = false; chargeTime = 0f; timeAtMax = 0f; chargeFrozen = false; frontTimer = 0f; throwGraceUntil = 0; switchTimer = 0f;
        ChargeTier = 0;
        if (!keepLock) SetLock(null, false);
    }

    // ------------------------------------------------------------------ verrou (F2)

    void SetLock(Player? target, bool blocked)
    {
        if (target == null) blocked = false;
        if (target != LockTarget)
        {
            if (threatened != null) { GameEvents.RaiseThreatEnded(threatened, this); threatened = null; }
            LockTarget = target;
            GameEvents.RaiseLockChanged(this, target);
            if (target != null && target.Team != Team) { threatened = target; GameEvents.RaiseThreatStarted(target, this); }
        }
        if (blocked != LockBlocked) { LockBlocked = blocked; GameEvents.RaiseLockBlocked(this, blocked); }
    }

    bool IsEnemyLockable(Player p) => p != this && p.Team != Team && p.Touchable;
    bool IsMateLockable(Player p) => p != this && p.Team == Team && !p.IsGhost && p.Position != PositionState.TrackingLost;

    bool HasLos(Player target)
    {
        if (target.Position == PositionState.OutOfPlay) return true;   // une cible dans un décor reste verrouillable
        return Sight.Clear(this, Hands[(int)HeldHand].Origin, target.Torso);
    }

    /// <summary>Choisit la meilleure cible dans <paramref name="cone"/> degrés (F2). Adversaires d'abord ; sinon (si <paramref name="allowPass"/>) un coéquipier dans le cône de passe.</summary>
    Player? PickLock(float cone, bool allowPass, out bool blocked)
    {
        var T = Tuning.C.Throw;
        blocked = false;
        Player? best = null, bestBlocked = null; float bestScore = float.MaxValue, bestBlockedScore = float.MaxValue;
        var head = HeadPos; var gaze = Gaze;
        foreach (var p in All)
        {
            if (!IsEnemyLockable(p)) continue;
            var to = p.Torso - head; float d = to.Length();
            if (d < T.LockMinDist || d > T.LockMaxDist) continue;
            float a = ThrowMath.AngleDeg(gaze, to);
            if (a > cone) continue;
            float score = ThrowMath.LockScore(a, d);
            if (HasLos(p)) { if (score < bestScore) { bestScore = score; best = p; } }
            else if (score < bestBlockedScore) { bestBlockedScore = score; bestBlocked = p; }
        }
        if (best != null) return best;
        if (bestBlocked != null) { blocked = true; return bestBlocked; }
        if (!allowPass) return null;
        float bestA = float.MaxValue;
        foreach (var p in All)
        {
            if (!IsMateLockable(p)) continue;
            var to = p.Torso - head; float d = to.Length();
            if (d > T.LockMaxDist || d < 0.3f) continue;
            float a = ThrowMath.AngleDeg(gaze, to);
            if (a <= T.PassCone && a < bestA) { bestA = a; best = p; }
        }
        return best;
    }

    // La tête ou le torse servent de point de visée. Le lancer de passe utilise un bouton dédié.
    float AimAngle(Player p) => Mathf.Min(ThrowMath.AngleDeg(Gaze, p.Torso - HeadPos),
        ThrowMath.AngleDeg(Gaze, p.HeadPos - HeadPos));

    void AssistedLock(float dt)
    {
        Player? best = null;
        bool blocked = false;
        float score = float.MaxValue;
        foreach (var other in All)
        {
            if (!IsEnemyLockable(other)) continue;
            float d = HeadPos.DistanceTo(other.Torso);
            if (d < .65f || d > Tuning.C.Throw.LockMaxDist) continue;
            float angle = AimAngle(other);
            if (angle > (other == LockTarget ? 32f : 24f)) continue;
            bool hidden = !HasLos(other);
            float s = angle + .22f*d + (hidden ? 50 : 0) - (other == LockTarget ? 4 : 0);
            if (s >= score) continue;
            score = s;
            best = other;
            blocked = hidden;
        }
        if (LockTarget == best) { switchTimer = 0; SetLock(best, blocked); return; }
        if (LockTarget is { } old && IsEnemyLockable(old) && AimAngle(old) < 40 && HasLos(old))
        {
            switchTimer += dt;
            if (switchTimer < .075f) return;
        }
        switchTimer = 0;
        SetLock(best, blocked);
    }

    void TickLock(double now, float dt)
    {
        var T = Tuning.C.Throw;
        if (Assisted && Armed) { AssistedLock(dt); return; }
        bool assist = AssistLive(now) && !Armed;
        bool searching = Armed && !chargeFrozen;
        if (!searching && !assist)
        {
            // verrou gelé pendant le geste / la grâce ; hors de ça il tombe
            if (!Armed && now > throwGraceUntil && !AssistLive(now) && LockTarget != null) SetLock(null, false);
            return;
        }
        float cone = assist ? T.AssistCone : T.LockCone;
        var head = HeadPos; var gaze = Gaze;
        var cur = LockTarget;
        bool keep = false;
        if (cur != null && (cur.Team != Team ? IsEnemyLockable(cur) : IsMateLockable(cur)))
        {
            var to = cur.Torso - head; float d = to.Length();
            bool mate = cur.Team == Team;
            float leave = mate ? T.PassCone + (T.LockSwitchCone - T.LockCone) : T.LockSwitchCone;
            bool inside = ThrowMath.AngleDeg(gaze, to) <= leave && d <= T.LockMaxDist && (mate || d >= T.LockMinDist);
            if (inside) { switchTimer = 0f; keep = true; }
            else { switchTimer += dt; keep = switchTimer < T.LockSwitchTime; }
            if (keep) SetLock(cur, !mate && !HasLos(cur));
        }
        if (!keep)
        {
            switchTimer = 0f;
            var best = PickLock(cone, !assist, out bool blocked);
            SetLock(best, blocked);
        }
    }

    // ------------------------------------------------------------------ lâcher (F3, F6)

    /// <summary>Plus proche adversaire dans un cône autour de <paramref name="dir"/> et à plus de 1,2 m (torse), pour le ralentissement de F3.</summary>
    Player? NearestInCone(Vector3 origin, Vector3 dir, float cone, out float dist)
    {
        var T = Tuning.C.Throw;
        Player? best = null; dist = float.MaxValue;
        foreach (var p in All)
        {
            if (p == this || p.Team == Team || p.IsGhost) continue;
            var to = p.Torso - origin; float d = to.Length();
            if (d <= T.IntangibleFirst) continue;
            if (ThrowMath.AngleDeg(dir, to) > cone) continue;
            if (d < dist) { dist = d; best = p; }
        }
        return best;
    }

    internal bool PassToMate()
    {
        if (HeldBall == null || !HandsActive || IsGhost || !HandTracked[(int)HeldHand]) return false;
        foreach (var mate in All)
        {
            if (!PassPossible(mate)) continue;
            var dir = (mate.Torso - HeldBall.GlobalPosition).Normalized();
            if (dir == Vector3.Zero) continue;
            CounterTarget = null;
            SetLock(mate, false);
            throwGraceUntil = GameClock.Now + .1;
            var b = HeldBall;
            Release(HeldHand, dir * Tuning.C.Throw.PassVMax, Vector3.Zero);
            return b.IsPass;
        }
        return false;
    }

    partial void OnRelease(HandSide hand, Vector3 velocity, Vector3 spin)
    {
        var ball = HeldBall;
        if (ball == null || HeldHand != hand || !HandsActive || IsGhost) return;
        var T = Tuning.C.Throw; double now = GameClock.Now;
        var v = velocity;
        float gesture = v.Length();
        if (IsHuman && !Arcade && gesture < .01f)
        {
            // Ouvrir la main au repos, même en charge, ne crée ni tir ni touche.
            DropBall();
            CounterTarget = null;
            return;
        }
        if (gesture < 0.01f) { v = Vector3.Down * 0.1f; gesture = 0.1f; }
        var dir = v / gesture;
        // Une ouverture tardive garde le verrou si le lancer était armé et pointé.
        bool shortThrow = Compact && IsHuman && !Arcade && gesture >= 1.2f && dir.Dot(Gaze) > .30f;
        if (shortThrow && LockTarget == null && CounterTarget == null)
        {
            // Un petit geste à hauteur de poitrine n'a pas toujours le temps d'armer.
            AssistedLock(0);
            var quick = LockTarget;
            bool obscured = LockBlocked;
            if (quick != null && !obscured)
            {
                SetLock(quick, false);
                throwGraceUntil = now + .05;
            }
        }
        if ((shortThrow || ((Compact || IsHuman) && !Arcade && gesture >= 1.5f && dir.Dot(Gaze) > .32f)) &&
            (CounterTarget != null || (LockTarget != null && !LockBlocked)))
        {
            gesture = Mathf.Max(gesture, T.VMinLocked + .1f);
            if (LockTarget != null)
                dir = dir.Lerp((LockTarget.Torso - ball.GlobalPosition).Normalized(), .55f).Normalized();
        }
        else if (shortThrow && LockTarget == null)
        {
            // Sans cible, conserver le geste libre et donner de la portée aux petits tirs.
            dir = dir.Lerp(Gaze, .50f).Normalized();
            gesture = Mathf.Max(gesture, 8.5f + ChargeTier * 1.65f);
        }
        var origin = ball.GlobalPosition;

        bool armedNow = Armed || now <= throwGraceUntil;
        bool assist = now <= AssistUntil;
        Player? lt = armedNow || assist ? LockTarget : null;
        bool blocked = lt != null && LockBlocked;
        if (lt == null && !armedNow && assist) { lt = PickLock(T.AssistCone, false, out blocked); }   // passe décisive : verrou immédiat

        int tier = ball.Tier + (armedNow ? ChargeTier : 0);
        if (Level == 2 && perchAvailable) { tier++; perchAvailable = false; }
        tier = Mathf.Clamp(tier, 0, 3);

        Player? target = null; bool pass = false, counter = false, guided = false;
        float speed; Vector3 vel;
        float dTarget;
        if (CounterTarget != null && now <= CounterUntil && gesture > T.VMinLocked && !CounterTarget.IsGhost)
        {
            // contre : 19 m/s fixes sur le lanceur étourdi, sans t_min ni zone intangible
            target = CounterTarget; counter = true; speed = T.CounterSpeed;
            vel = (ball.Anticipate(origin, target, speed) - origin).Normalized() * speed;
        }
        else if (lt != null && lt.Team == Team && !blocked && gesture >= T.PassVMin && !lt.IsGhost && lt.HeldBall == null
                 && ThrowMath.AngleDeg(dir, lt.Torso - origin) <= T.ReleaseKeepLockCone)
        {
            // passe guidée en cloche vers les mains, plafonnée au palier 1
            target = lt; pass = true; guided = true; tier = Mathf.Min(tier, 1); speed = ThrowMath.PassSpeed(gesture);
            vel = (lt.Torso - origin).Normalized() * speed;
        }
        else if (lt != null && lt.Team != Team && !blocked && gesture >= T.VMinLocked && (dTarget = (lt.Torso - origin).Length()) >= (Assisted ? .55f : T.LockMinDist)
                 && ThrowMath.AngleDeg(dir, lt.Torso - origin) <= T.ReleaseKeepLockCone)
        {
            target = lt;
            speed = Assisted ? ThrowMath.HomeSpeed(gesture, tier) : ThrowMath.LockedSpeed(gesture, tier, dTarget);
            vel = (ball.Anticipate(origin, target, speed) - origin).Normalized() * speed;
        }
        else
        {
            // physique pure, ralentie pour l'adversaire le plus proche dans 30°
            var near = NearestInCone(origin, dir, T.SlowdownCone, out float dMin);
            speed = ThrowMath.FreeSpeed(gesture, !Assisted && near != null ? dMin : float.MaxValue);
            vel = dir * speed;
            if (near != null) ball.PendingThreat = near;
        }
        if (pass) tier = Mathf.Min(tier, 1);

        // mise en vol
        HeldBall = null;
        ball.Holder = null; ball.State = BallState.Flying; ball.Velocity = vel; ball.Spin = spin;
        ball.Tier = tier; ball.IsPass = pass; ball.IsCounter = counter; ball.Target = target;
        ball.LastThrower = this; ball.ThrownAt = now; ball.ThrowOrigin = origin;
        ball.BeginFlight(speed, guided, hand);
        if (counter) CounterTarget = null;

        // l'alerte de menace suit la balle jusqu'à son issue
        if (target != null && target.Team != Team)
        {
            ball.ThreatVictim = target;
            if (threatened == target) threatened = null;      // transmise à la balle, pas de ThreatEnded
            else GameEvents.RaiseThreatStarted(target, this);
        }
        else if (ball.PendingThreat != null)
        {
            ball.ThreatVictim = ball.PendingThreat; GameEvents.RaiseThreatStarted(ball.PendingThreat, this);
        }
        ball.PendingThreat = null;
        ClearThrowState();
        GameEvents.RaiseBallThrown(ball, this, target, tier, pass, counter);
    }
}
