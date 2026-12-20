using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Ce que fait le bot à grande échelle (lisible : une seule valeur à la fois).</summary>
public enum BotMode { Idle, GoMark, Fetch, Position, Shoot, Cover, GhostReturn, Lift, Perch, Wander }

/// <summary>Phase du geste de lancer.</summary>
public enum ThrowAct { None, Aim, Swing, Follow }

/// <summary>
/// Pilote d'un bot : « joue avec un corps ». Chaque pas il écrit une pose tête + 2 mains crédible (repère carte) et les boutons,
/// et appelle <see cref="Player.Release"/> au lâcher, exactement comme le casque. Il ne décide d'aucune règle : armer, verrouiller,
/// charger, attraper, toucher sont jugés par Player/Ball. Décision par petite machine à états + utilités, déterministe avec
/// <c>Main.Seed</c>. Réglages : <c>Tuning.C.Bots</c>. Fichiers : BotDriver.cs (cerveau), BotDriver.Pose.cs (corps), BotDriver.Defense.cs.
/// </summary>
public sealed partial class BotDriver : IPlayerDriver
{
    // ------------------------------------------------------------------ données partagées
    static MapQuery? sharedMap;
    static NavGrid? sharedNav;
    /// <summary>Carte géométrique partagée par tous les bots (construite une fois depuis maps/pans_de_bois.json).</summary>
    public static MapQuery Map => sharedMap ??= new MapQuery(Arena.Current?.Layout is { Blocks.Count: > 0 } l ? l : MapLayout.Load());
    public static NavGrid Nav => sharedNav ??= new NavGrid(Map, Tuning.C.Bots.NavCell, Tuning.C.Bots.AgentRadius);
    /// <summary>Oublie la carte et la grille (tests, changement de carte).</summary>
    public static void ResetNav() { sharedMap = null; sharedNav = null; }

    // ------------------------------------------------------------------ état public (lecture : tests, caméra TV, HUD de debug)
    public readonly Player P;
    /// <summary>Compétence (0..1) imposée par la vitrine / le spectacle ; null = <c>Tuning.C.Bots.Skill</c>.</summary>
    public float? SkillOverride;
    public float Skill => Mathf.Clamp(SkillOverride ?? Tuning.C.Bots.Skill, 0f, 1f);
    /// <summary>Force la phase de match (tests) ; null = lue sur le MatchDirector (sans lui : Playing).</summary>
    public MatchPhase? PhaseOverride;
    public BotMode Mode { get; private set; } = BotMode.Idle;
    public ThrowAct Act { get; private set; } = ThrowAct.None;
    public Player? ShotTarget { get; private set; }
    public bool ShotIsPass { get; private set; }
    public HandSide ThrowHand { get; private set; }
    /// <summary>Vitesse horizontale actuelle de la tête (m/s).</summary>
    public float Speed => new Vector2(vel.X, vel.Z).Length();
    /// <summary>Lancer effectué : main, vitesse, effet (avant l'appel à Player.Release). Écoute de test et d'effets.</summary>
    public event Action<HandSide, Vector3, Vector3>? Released;
    /// <summary>Instant de la fermeture du dernier grip d'attrape et de l'impact prévu (tests de défense).</summary>
    public double LastCatchCloseAt = -1, LastCatchImpactAt = -1;

    public string Describe() => $"{P.DisplayName}: {Mode}/{Act} v={Speed:0.0} cible={ShotTarget?.DisplayName ?? "-"} def={def.Kind}";

    // ------------------------------------------------------------------ interne
    readonly Random rng;
    Vector3 vel;                       // vitesse de marche (repère carte, horizontale)
    Vector3 goal; bool hasGoal;
    List<Vector3> path = new();
    int pathIdx;
    double nextThink, nextReplan, counterSince = -1;
    bool counterGo;
    Vector3 lastPathGoal = new(1e6f, 0, 1e6f);
    double actT0, holdFireUntil, cooldownUntil;
    float chargeWanted;
    bool feinting; int feintsDone;
    bool releasedThisSwing;
    MatchPhase lastPhase = MatchPhase.Boot;
    int lastRound = -1;
    bool liftPlan; double perchUntil, liftCrouchUntil;
    bool crouchWanted;
    Ball? fetchBall;
    /// <summary>Balle que le bot va chercher (les coéquipiers évitent de viser la même).</summary>
    public Ball? FetchTarget => fetchBall;
    double fetchSince;
    float crouchAmt;                 // 0 debout .. 1 accroupi
    HandSide prefHand;
    int shotsThisRound;
    bool passPlan, wasHolding;
    /// <summary>Multiplicateur de PassChance (vitrine : le coéquipier de l'humain passe plus souvent).</summary>
    public float PassBias = 0.4f;
    /// <summary>Cible imposée (tuto : le mannequin lance sur l'humain) ; null = choix libre.</summary>
    public Player? ForcedTarget;

    public BotDriver(Player p)
    {
        P = p;
        rng = new Random(unchecked(Main.Seed * 7919 + p.Id * 104729 + 13));
        prefHand = rng.NextDouble() < Tuning.C.Bots.LeftHandedChance ? HandSide.Left : HandSide.Right;
        InitPose();
    }

    MatchPhase Phase => PhaseOverride ?? MatchDirector.Current?.Phase ?? MatchPhase.Playing;

    float Gauss() { double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(); return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2)); }

    // ------------------------------------------------------------------ boucle
    /// <summary>Un pas : perçoit, décide (toutes les ThinkInterval), marche, écrit pose et boutons.</summary>
    public void Drive(Player player, double delta)
    {
        float dt = (float)delta;
        double now = GameClock.Now;
        var ph = Phase;
        if (ph != lastPhase)
        {
            if (ph is MatchPhase.Playing or MatchPhase.Overtime && lastPhase is not (MatchPhase.Playing or MatchPhase.Overtime))
                holdFireUntil = now + 0.8 + rng.NextDouble() * 1.7;   // coup d'envoi : duel de positionnement, pas de tir immédiat
            lastPhase = ph;
        }
        int round = MatchDirector.Current?.Round ?? 0;
        if (round != lastRound) { lastRound = round; shotsThisRound = 0; liftPlan = rng.NextDouble() < Tuning.C.Bots.LiftChance; }

        SenseDefense(now);
        if (now >= nextThink) { Think(now); nextThink = now + Tuning.C.Bots.ThinkInterval * (0.8 + 0.4 * rng.NextDouble()); }
        UpdateThrow(now, dt);
        Walk(dt, now);
        ComposePose(now, dt);
    }

    // ------------------------------------------------------------------ décision
    IEnumerable<Player> Enemies()
    {
        foreach (var o in Player.All)
            if (o != P && o.Team != P.Team && o.GetParent() == P.GetParent() && !o.IsGhost) yield return o;
    }

    Player? Mate()
    {
        foreach (var o in Player.All)
            if (o != P && o.Team == P.Team && o.GetParent() == P.GetParent()) return o;
        return null;
    }

    Vector3 EyePos => P.Head.Origin;

    /// <summary>Vrai si rien ne coupe la vue entre ma main de tir et le torse de la cible.</summary>
    bool CanSee(Player t) => !Map.SegmentBlocked(EyePos, t.Torso);

    /// <summary>Choix de la cible : proche, en vue, sans balle ou sans mains, étourdie de préférence.</summary>
    Player? PickTarget()
    {
        if (ForcedTarget != null && GodotObject.IsInstanceValid(ForcedTarget) && !ForcedTarget.IsGhost) return ForcedTarget;
        Player? best = null; float bestScore = float.MaxValue;
        foreach (var e in Enemies())
        {
            float d = (e.Head.Origin - EyePos).Length();
            float s = Mathf.Abs(d - 6f) * 0.5f;
            if (!CanSee(e)) s += 3f;
            if (e.HandsState is HandsState.Stunned or HandsState.Disarmed) s -= 2f;
            if (e.HeldBall == null) s -= 0.8f;
            if (!e.Touchable) s += 6f;
            if (e == ShotTarget) s -= 0.7f;       // hystérésis : on ne change pas de cible toutes les 150 ms
            if (s < bestScore) { bestScore = s; best = e; }
        }
        return best;
    }

    void Think(double now)
    {
        if (P.IsGhost) { Mode = BotMode.GhostReturn; GoToBand(); return; }
        var ph = Phase;
        if (ph is not (MatchPhase.Playing or MatchPhase.Overtime))
        {
            Mode = ph is MatchPhase.Boot or MatchPhase.Tutorial or MatchPhase.MatchEnd ? BotMode.Idle : BotMode.GoMark;
            crouchWanted = false;
            if (Mode == BotMode.GoMark) SetGoal(StartMarkPos()); else { hasGoal = false; }
            if (Act != ThrowAct.None && Act != ThrowAct.Follow) Act = ThrowAct.None;
            return;
        }
        if (P.Level > 0) { ThinkPerched(now); return; }
        if (def.Kind is DefKind.Catch or DefKind.Dodge && def.Active(now)) return;   // la défense prime

        bool holding = P.HeldBall != null;
        crouchWanted = false;
        if (holding && !wasHolding) passPlan = rng.NextDouble() < Tuning.C.Bots.PassChance * PassBias;
        wasHolding = holding;

        if (!holding) counterSince = -1;
        if (holding && P.CounterTarget != null && !P.CounterTarget.IsGhost && now <= P.CounterUntil)
        {
            // Contre : une attrape vient d'ouvrir la fenêtre ; on renvoie sur le lanceur étourdi (réaction + chance, pas de triche).
            if (counterSince < 0) { counterSince = now; counterGo = rng.NextDouble() < Tuning.C.Bots.CounterChance; }
            if (counterGo && now - counterSince >= Tuning.C.Bots.CounterDelay * (0.7 + 0.6 * rng.NextDouble()))
            { cooldownUntil = 0; holdFireUntil = 0; BeginShot(P.CounterTarget, false, now); return; }
        }
        if (holding)
        {
            var mate = Mate();
            var target = PickTarget();
            ShotIsPass = false;
            if (target == null) { Mode = BotMode.Wander; Wander(); return; }
            // Passe : décidée une fois par possession (PassChance, plus souvent pour le coéquipier de l'humain), si le coéquipier est libre et en vue.
            if (passPlan && mate != null && mate.HeldBall == null && !mate.IsGhost && CanSee(mate) && (EyePos - mate.Head.Origin).Length() is > 1.5f and < 8f)
            { passPlan = false; BeginShot(mate, true, now); return; }
            float dist = (target.Head.Origin - EyePos).Length();
            bool ok = CanSee(target) && dist >= Tuning.C.Bots.ShootMin && dist <= Tuning.C.Bots.ShootMax;
            if (ok) { BeginShot(target, false, now); return; }
            // Sortir de l'abri pour tirer : cherche une case avec vue.
            Mode = BotMode.Position;
            if (Act == ThrowAct.Aim) Act = ThrowAct.None;
            ShotTarget = target;
            SetGoal(FindFirePosition(target));
            return;
        }

        // Sans balle : menace -> abri ; sinon balle libre ; sinon rôder.
        var threat = FindThreat();
        if (threat != null && !Filmed && rng.NextDouble() < Tuning.C.Bots.CoverChance)
        {
            Mode = BotMode.Cover;
            var (cell, crouch) = FindCover(threat);
            SetGoal(cell);
            crouchWanted = crouch && (new Vector2(cell.X - P.Head.Origin.X, cell.Z - P.Head.Origin.Z)).Length() < 0.5f;
            return;
        }
        var ball = ChooseBall();
        if (ball != null)
        {
            if (ball != fetchBall) { fetchBall = ball; fetchSince = now; }
            Mode = BotMode.Fetch;
            var bxz = new Vector3(ball.GlobalPosition.X, 0, ball.GlobalPosition.Z);
            var mexz = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
            var toB = bxz - mexz;
            // On s'arrête à 0,35 m de la balle (la main fait le reste) : jamais dans le plot.
            SetGoal(toB.Length() > 0.5f ? bxz - toB.Normalized() * 0.35f : mexz);
            // Balle au ras du sol et à portée : on s'accroupit pour la ramasser (le bras ne descend pas à 0,9 m sous la tête).
            crouchWanted = ball.GlobalPosition.Y < P.FloorY + 0.9f && toB.Length() < 0.9f;
            return;
        }
        fetchBall = null;
        if (liftPlan && P.Level == 0 && now > 8.0 && StartLift()) return;
        Mode = BotMode.Wander;
        Wander();
    }

    /// <summary>Balle libre atteignable (non réservée contre moi), la plus proche de moi.</summary>
    Ball? ChooseBall()
    {
        Ball? best = null; float bd = float.MaxValue;
        foreach (var b in Ball.All)
        {
            if (b.Kind != BallKind.Normal || !b.IsFree || b.IsReservedAgainst(P) || !b.IsInsideTree()) continue;
            if (b.GetParent() != P.GetParent() && b.GetParent()?.GetParent() != P.GetParent()) { /* balles sous un autre nœud : accepté */ }
            var bp = b.GlobalPosition;
            float d = new Vector2(bp.X - P.Head.Origin.X, bp.Z - P.Head.Origin.Z).Length();
            // Un adversaire bien plus proche la prendra : on laisse (sauf si c'est la seule).
            foreach (var e in Enemies()) if (new Vector2(bp.X - e.Head.Origin.X, bp.Z - e.Head.Origin.Z).Length() + Tuning.C.Bots.EnemyCloserMargin < d) { d += Tuning.C.Bots.EnemyCloserPenalty; break; }
            // Le coéquipier qui va déjà vers cette balle (et en est plus proche) la garde : on prend une autre balle.
            if (Mate()?.Driver is BotDriver md && md.FetchTarget == b && md.P.HeldBall == null
                && new Vector2(bp.X - md.P.Head.Origin.X, bp.Z - md.P.Head.Origin.Z).Length() < d) d += Tuning.C.Bots.MateBallPenalty;
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    /// <summary>Adversaire armé qui me regarde (alerte de menace) et qui me voit.</summary>
    Player? FindThreat()
    {
        Player? worst = null; float wd = float.MaxValue;
        foreach (var e in Enemies())
        {
            if (e.HeldBall == null) continue;
            var to = (P.Head.Origin - e.Head.Origin);
            float d = to.Length();
            if (d > 12f) continue;
            float ang = Mathf.RadToDeg(e.Gaze.AngleTo(to));
            bool aimed = e.Armed && ang < 35f || e.LockTarget == P || ang < 20f && d < 9f;
            if (!aimed || !CanSee(e)) continue;
            if (d < wd) { wd = d; worst = e; }
        }
        return worst;
    }

    void BeginShot(Player target, bool pass, double now)
    {
        ShotTarget = target; ShotIsPass = pass;
        Mode = BotMode.Shoot;
        crouchWanted = false;
        if (Act != ThrowAct.None || now < cooldownUntil || now < holdFireUntil) return;
        float charge;
        if (pass) charge = 0.15f;
        else if (target.HandsState is HandsState.Stunned or HandsState.Disarmed) charge = 0f;
        else
        {
            float dist = (target.Head.Origin - EyePos).Length();
            // Plus loin et plus de temps : charge plus longue ; les débutants chargent peu.
            float k = Mathf.Clamp(dist / Tuning.C.Bots.ShootMax, 0.2f, 1f);
            charge = Mathf.Lerp(Tuning.C.Bots.ChargeMin, Tuning.C.Bots.ChargeMax, (float)rng.NextDouble() * k * (0.4f + 0.6f * Skill));
        }
        chargeWanted = charge;
        ThrowHand = P.HeldBall != null ? P.HeldHand : prefHand;
        Act = ThrowAct.Aim; actT0 = now; feinting = false; feintsDone = 0; releasedThisSwing = false;
        hasGoal = false;
    }

    void ThinkPerched(double now)
    {
        // Sur un niveau surélevé (tour, passerelle, terrasse) : on reste, on regarde, on tire ; la descente est faite à l'heure.
        Mode = BotMode.Perch;
        crouchWanted = false;
        if (P.HeldBall != null)
        {
            var t = PickTarget();
            if (t != null && CanSee(t)) { BeginShot(t, false, now); return; }
        }
        if (now >= perchUntil && P.Level == 2) StartLift(true);
    }

    bool StartLift(bool descend = false)
    {
        MapLayout.LiftT? lift = null;
        foreach (var l in Map.Layout.Lifts) if (MapLayout.ParseTeam(l.Team) == P.Team) lift = l;
        if (lift == null) return false;
        Mode = BotMode.Lift;
        var c = lift.Center();
        SetGoal(c);
        double now = GameClock.Now;
        float dist = new Vector2(c.X - P.Head.Origin.X, c.Z - P.Head.Origin.Z).Length();
        if (dist < 0.3f)
        {
            if (liftCrouchUntil < now) liftCrouchUntil = now + Tuning.C.Vertical.LiftCrouchTime + 0.35;
            crouchWanted = true;
        }
        if (!descend && P.Level == 2) perchUntil = now + Tuning.C.Bots.PerchSeconds;
        if (!descend) liftPlan = P.Level == 0 ? liftPlan : false;
        return true;
    }

    void Wander()
    {
        // Garde une position de couvert dans sa moitié, regarde l'adversaire le plus proche, petits pas de côté.
        if (hasGoal && (goal - new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z)).Length() > Tuning.C.Bots.ArriveRadius * 2f) return;
        float sign = P.Team == Team.Orange ? -1f : 1f;
        var cand = new Vector3(sign * (1.5f + (float)rng.NextDouble() * 3.5f), 0, (float)(rng.NextDouble() * 2 - 1) * 3f);
        SetGoal(cand);
    }

    Vector3 StartMarkPos()
    {
        foreach (var s in Map.Layout.Starts)
            if (MapLayout.ParseTeam(s.Team) == P.Team && s.Marks.Count > 0) return MapLayout.V(s.Marks[P.Slot % s.Marks.Count]);
        return Vector3.Zero;
    }

    void GoToBand()
    {
        foreach (var s in Map.Layout.Starts)
            if (MapLayout.ParseTeam(s.Team) == P.Team)
            {
                float x = s.Band[0] + (s.Band[1] - s.Band[0]) * 0.5f;
                float z = s.Marks.Count > 0 ? s.Marks[P.Slot % s.Marks.Count][1] : 0f;
                SetGoal(new Vector3(x, 0, z));
                return;
            }
    }

    void SetGoal(Vector3 g) { goal = new Vector3(g.X, 0, g.Z); hasGoal = true; }

    // ------------------------------------------------------------------ positions (tir, abri)
    Vector3 FindFirePosition(Player target)
    {
        var me = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
        Vector3 best = new(target.Head.Origin.X, 0, target.Head.Origin.Z); float bs = float.MaxValue;
        var nav = Nav;
        for (float dz = -4f; dz <= 4f; dz += 0.5f)
            for (float dx = -4f; dx <= 4f; dx += 0.5f)
            {
                var c = new Vector3(me.X + dx, 0, me.Z + dz);
                if (!nav.IsWalkable(c) || !Map.InBounds(c.X, c.Z)) continue;
                var eye = new Vector3(c.X, P.FloorY + P.StandingHeight, c.Z);
                float d = (eye - target.Torso).Length();
                if (d < Tuning.C.Bots.ShootMin + 0.5f || d > Tuning.C.Bots.ShootMax - 0.5f) continue;
                if (Map.SegmentBlocked(eye, target.Torso)) continue;
                // On préfère sortir de l'abri d'un pas (StepOutDistance) plutôt que traverser la carte.
                float s = Mathf.Abs(new Vector2(dx, dz).Length() - Tuning.C.Bots.StepOutDistance) + (float)rng.NextDouble() * 0.3f;
                // et rester à couvert des autres adversaires armés
                foreach (var e in Enemies()) if (e != target && e.HeldBall != null && !Map.SegmentBlocked(e.Head.Origin, eye)) s += 0.8f;
                if (s < bs) { bs = s; best = c; }
            }
        return best;
    }

    /// <summary>Case à couvert de la menace (vue coupée par un décor) ; accroupi si seul un étal protège.</summary>
    (Vector3 pos, bool crouch) FindCover(Player threat)
    {
        var me = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
        var src = threat.Head.Origin;
        float h = P.StandingHeight;
        Vector3 best = me; bool bestCrouch = false; float bs = float.MaxValue;
        var nav = Nav;
        for (float dz = -5f; dz <= 5f; dz += 0.5f)
            for (float dx = -5f; dx <= 5f; dx += 0.5f)
            {
                var c = new Vector3(me.X + dx, 0, me.Z + dz);
                if (!nav.IsWalkable(c) || !Map.InBounds(c.X, c.Z)) continue;
                bool stand = Map.SegmentBlocked(src, new Vector3(c.X, P.FloorY + h * 0.5f, c.Z)) && Map.SegmentBlocked(src, new Vector3(c.X, P.FloorY + h * 0.8f, c.Z)) && Map.SegmentBlocked(src, new Vector3(c.X, P.FloorY + h * 0.95f, c.Z));
                bool crouch = !stand && Map.SegmentBlocked(src, new Vector3(c.X, P.FloorY + h * 0.35f, c.Z)) && Map.SegmentBlocked(src, new Vector3(c.X, P.FloorY + h * 0.62f, c.Z));
                if (!stand && !crouch) continue;
                float s = new Vector2(dx, dz).Length() + (crouch ? 0.6f : 0f) + (float)rng.NextDouble() * 0.4f;
                if (s < bs) { bs = s; best = c; bestCrouch = crouch; }
            }
        return (best, bestCrouch);
    }

    // ------------------------------------------------------------------ lancer
    void UpdateThrow(double now, float dt)
    {
        if (Act == ThrowAct.None) return;
        if (P.IsGhost || !P.HandsActive && Act is ThrowAct.Aim) { Act = ThrowAct.None; return; }
        double t = now - actT0;
        switch (Act)
        {
            case ThrowAct.Aim:
            {
                if (P.HeldBall == null || ShotTarget == null || ShotTarget.IsGhost || !CanSee(ShotTarget)) { Act = ThrowAct.None; return; }
                bool locked = P.LockTarget == ShotTarget;
                // Armé et verrouillé : on garde la charge voulue ; sans verrou (pas de réponse du jeu), on tire après LockWait.
                bool ready = t >= 0.25 && (locked ? t >= chargeWanted : t >= chargeWanted + Tuning.C.Bots.LockWait);
                if (ready && Speed < 0.6f)
                {
                    feinting = !ShotIsPass && feintsDone == 0 && rng.NextDouble() < Tuning.C.Bots.FeintChance;
                    Act = ThrowAct.Swing; actT0 = now; releasedThisSwing = false;
                }
                break;
            }
            case ThrowAct.Swing:
            {
                float u = (float)(t / Tuning.C.Bots.SwingTime);
                if (!feinting && !releasedThisSwing && u >= 0.7f) DoRelease();
                if (u >= 1f)
                {
                    if (feinting) { feintsDone++; Act = ThrowAct.Aim; actT0 = now - 0.0; chargeWanted = 0.25f; feinting = false; }
                    else { Act = ThrowAct.Follow; actT0 = now; }
                }
                break;
            }
            case ThrowAct.Follow:
                if (t >= 0.25) { Act = ThrowAct.None; cooldownUntil = now + Tuning.C.Bots.RecoverTime; shotsThisRound++; }
                break;
        }
    }

    void DoRelease()
    {
        releasedThisSwing = true;
        var target = ShotTarget!;
        var from = P.HandPos(ThrowHand);
        float speed = ShotIsPass ? Tuning.C.Bots.PassSpeed
            : Mathf.Lerp(Tuning.C.Bots.ThrowSpeedMin, Tuning.C.Bots.ThrowSpeedMax, Mathf.Clamp(0.25f + 0.55f * Skill + 0.2f * (float)rng.NextDouble(), 0f, 1f));
        // Point visé : le torse, anticipé du déplacement de la cible (les débutants n'anticipent qu'à moitié).
        var aim = target.Torso;
        float flight = Mathf.Max(0.1f, (aim - from).Length() / speed);
        aim += target.HeadVelocity * flight * Mathf.Lerp(0.3f, 0.9f, Skill) * 0.5f;
        if (ShotIsPass) aim = target.HandPos(HandSide.Right) + new Vector3(0, 0.1f, 0);
        var dir = (aim - from).Normalized();
        // Erreur d'angle : large pour un débutant, faible pour un fort.
        float err = Mathf.DegToRad(Mathf.Lerp(5.5f, 0.6f, Skill)) * Gauss();
        dir = dir.Rotated(Vector3.Up, err);
        var v = dir * speed;
        var spin = Vector3.Zero;
        Released?.Invoke(ThrowHand, v, spin);
        P.Release(ThrowHand, v, spin);
    }

    // ------------------------------------------------------------------ marche
    void Walk(float dt, double now)
    {
        var pos = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
        bool still = Act is ThrowAct.Aim or ThrowAct.Swing || P.IsCrouched && crouchAmt > 0.9f && Mode == BotMode.Cover
                     || P.Level > 0 && Mode != BotMode.Lift;
        Vector3 desired = Vector3.Zero;
        float maxSpeed = Tuning.C.Bots.WalkSpeed;

        if (def.Kind == DefKind.Dodge && def.Active(now) && now >= def.StartAt)
        {
            desired = def.DodgeDir * Tuning.C.Bots.DodgeSpeed;
            maxSpeed = Tuning.C.Bots.DodgeSpeed;
        }
        else if (!still && hasGoal)
        {
            if (path.Count == 0 || pathIdx >= path.Count || (goal - lastPathGoal).LengthSquared() > 0.16f || now >= nextReplan)
            {
                if ((goal - lastPathGoal).LengthSquared() > 0.04f || now >= nextReplan || pathIdx >= path.Count)
                {
                    path = P.Level > 0 ? new List<Vector3> { goal } : Nav.FindPath(pos, goal);
                    pathIdx = 0; lastPathGoal = goal; nextReplan = now + 0.7;
                }
            }
            while (pathIdx < path.Count && (path[pathIdx] - pos).Length() < 0.12f) pathIdx++;
            if (pathIdx < path.Count)
            {
                var to = path[pathIdx] - pos;
                float dist = to.Length();
                float stop = pathIdx == path.Count - 1 ? Tuning.C.Bots.ArriveRadius * 0.5f : 0f;
                float sp = pathIdx == path.Count - 1 ? Mathf.Min(maxSpeed, Mathf.Max(0.15f, (dist - stop) * 2.5f)) : maxSpeed;
                if (dist > stop) desired = to / dist * sp;
            }
            if (crouchWanted || crouchAmt > 0.5f) desired *= 0.5f;
        }
        else if (still) { desired = Vector3.Zero; }

        vel = vel.MoveToward(desired, Tuning.C.Bots.WalkAccel * (def.Kind == DefKind.Dodge ? 3f : 1f) * dt);
        if (vel.Length() > maxSpeed) vel = vel.Normalized() * maxSpeed;
        var np = pos + vel * dt;
        // Les avatars se traversent ; seuls les décors arrêtent le bot (glissement par axe).
        float r = Tuning.C.Bots.AgentRadius * 0.8f;
        bool lvl0 = P.Level == 0;
        if (lvl0 && Map.Blocked(np.X, np.Z, r))
        {
            if (!Map.Blocked(np.X, pos.Z, r)) { np.Z = pos.Z; vel.Z = 0; }
            else if (!Map.Blocked(pos.X, np.Z, r)) { np.X = pos.X; vel.X = 0; }
            else { np = pos; vel = Vector3.Zero; }
        }
        newPos = np;
    }
    Vector3 newPos;
}
