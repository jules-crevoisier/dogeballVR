using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Lot « cœur de jeu » : vol de la balle (F3/F4), balayage contre les décors, touches, attrapes, bouclier, visuel minimal.
/// GDD design/gdd/eva-vr-arene-partagee.md § 3 (vol), § 4 (volumes, ShapeCast), F3, F4, Edge Cases.
/// La balle avance par pas de physique, balayée par une sphère (CastMotion) contre Decor | Floor : à 19 m/s (0,26 m par pas
/// à 72 Hz) elle ne traverse jamais un pan de bois de 0,35 m. Sans sol physique, un sol plat à y = 0 sert de repli.
/// </summary>
public partial class Ball
{
    /// <summary>Branchée par le lot objets : une bombe touche un corps, une main non apte ou un bouclier (balle, point). Rien d'autre n'est fait ici.</summary>
    public static Action<Ball, Vector3>? BombDetonate;
    /// <summary>Branchée par le lot objets : le bouclier d'un joueur a dévié une balle (joueur, balle).</summary>
    public static Action<Player, Ball>? ShieldHit;

    // --- vol ---
    float cmdSpeed;
    bool homeShot;
    internal float Bend;
    internal bool IsLob;
    bool keepInCourt;
    ShotArc arc;
    float arcDistance;
    bool guidedPass, basketShot;
    internal bool BinomePass => IsPass && MatchDirector.Current?.Binome == true;
    Vector3 passStart; float passDur, passElapsed; HandSide passHand;
    Vector3 targetVelSmooth;
    float losLost;
    int decorBounces;
    bool ballistic, resting;
    Vector3 restPos;
    SphereShape3D? sweepShape;
    /// <summary>Menacé en cours (ThreatStarted envoyé) : ThreatEnded part quand la balle cesse de voler.</summary>
    internal Player? ThreatVictim;
    internal Player? PendingThreat;

    partial void OnSpawned() => BuildVisual();

    /// <summary>Point où une main tient la balle : au creux de la paume, un peu vers l'avant.</summary>
    public Vector3 HoldPosition(Player p, HandSide h)
    {
        var t = p.HandPose(h);
        return t.Origin + t.Basis * new Vector3(0, 0, -Tuning.C.Throw.HoldForward);
    }

    /// <summary>Point visé sur <paramref name="target"/> : centre du torse + 0,15 m, décalé de sa vitesse × temps de vol (F4).</summary>
    public Vector3 Anticipate(Vector3 from, Player target, float speed)
    {
        var aim = target.Torso + Vector3.Up * Tuning.C.Throw.AimAboveTorso;
        float t = aim.DistanceTo(from) / Mathf.Max(speed, 1f);
        var hv = target.HeadVelocity; hv.Y = 0;
        hv = hv.LimitLength(3.2f);
        return aim + hv * t;
    }

    internal void BeginFlight(float speed, bool guided, HandSide hand)
    {
        targetWasOutAtThrow = Target != null && Target.Position is PositionState.OutOfPlay or PositionState.OutOfZone;
        Bend = 0; IsLob=keepInCourt=basketShot=false;
        homeShot = LastThrower?.Assisted == true && !IsPass;
        cmdSpeed = speed; guidedPass = guided; losLost = 0; decorBounces = 0; ballistic = false; resting = false; passElapsed = 0;
        var hv = Target != null ? Target.HeadVelocity : Vector3.Zero; hv.Y = 0; targetVelSmooth = hv.LimitLength(3.2f);
        if (guided && Target != null)
        {
            var T = Tuning.C.Throw;
            passStart = GlobalPosition; passHand = NearestHand(Target, passStart);
            if (BinomePass && !Target.CanReceiveWith((int)passHand))
                passHand = passHand == HandSide.Left ? HandSide.Right : HandSide.Left;
            float dist = passStart.DistanceTo(Target.Hands[(int)passHand].Origin);
            passDur = Mathf.Max(dist / Mathf.Max(speed, 0.5f), 0.15f);
        }
    }

    internal void Curve(float input, Vector3 cap, Vector3? basket = null)
    {
        if (IsPass || IsCounter || Kind!=BallKind.Normal || cmdSpeed<.01f || State!=BallState.Flying) return;
        basketShot = basket.HasValue;
        var to = basket ?? (Target==null ? FreeEndpoint(GlobalPosition,cap,Velocity) : ArcEndpoint(GlobalPosition,Target,cmdSpeed));
        var court=Arena.Current;
        if (!ShotRoute.TryPlan(court,GlobalPosition,to,input,out var route)) return;
        // Le geste a déjà franchi le seuil de lancer dans Player.OnRelease.
        // Un petit geste libre conserve son effet sans flotter six secondes.
        // Pour un adversaire proche, le délai minimal de réaction reste prioritaire.
        const float minFreeSpeed=5.2f;
        if (Target==null && cmdSpeed<minFreeSpeed)
        {
            float distance=!homeShot && PendingThreat is { } near ?
                GlobalPosition.DistanceTo(near.Torso) : float.MaxValue;
            cmdSpeed=Mathf.Max(cmdSpeed,ThrowMath.FreeSpeed(minFreeSpeed,distance));
        }
        keepInCourt=court!=null;
        arc=route.Arc;
        IsLob=arc.IsLob;
        Bend=IsLob ? 0f : arc.Bend;
        arcDistance=0;
        Velocity=arc.Tangent(0)*cmdSpeed;
    }

    internal static Vector3 ArcEndpoint(Vector3 from, Player target, float speed)
    {
        var aim=target.Torso+Vector3.Up*Tuning.C.Throw.AimAboveTorso;
        var v=target.HeadVelocity;
        v.Y=0;
        // Un changement de poste ou la première pose réseau ne sont pas un sprint.
        if (v.LengthSquared()>4.6f*4.6f) return aim;
        float travel=from.DistanceTo(aim)/Mathf.Max(speed,3.6f);
        var lead=aim+(v*travel).LimitLength(.94f);
        // Ne pas avancer le point d'impact sous un plancher ou dans un abri.
        if (Arena.Current is { } court && court.DistanceToShotObstacle(lead)<Tuning.C.Throw.BallRadius+.03f)
            return aim;
        return lead;
    }

    internal static Vector3 FreeEndpoint(Vector3 from,Vector3 cap,Vector3 velocity)
    {
        // En visée libre avec effet, le cap dessiné avant le lâcher fixe
        // l'axe du tir. Le geste fournit sa vitesse, sans déformer le guide.
        var direction=cap.IsZeroApprox() ? velocity.Normalized() : cap.Normalized();
        return from+direction*8.45f;
    }

    static HandSide NearestHand(Player p, Vector3 from) =>
        p.Hands[0].Origin.DistanceSquaredTo(from) <= p.Hands[1].Origin.DistanceSquaredTo(from) ? HandSide.Left : HandSide.Right;

    internal void EndThreat()
    {
        Bend=0; IsLob=false;
        if (ThreatVictim == null) return;
        var v = ThreatVictim; ThreatVictim = null;
        if (LastThrower != null) GameEvents.RaiseThreatEnded(v, LastThrower);
    }

    partial void OnLaunchArc(Vector3 from, Vector3 to, float apex)
    {
        float g = Tuning.C.Throw.Gravity;
        float dy = to.Y - from.Y;
        apex = Mathf.Max(Mathf.Max(apex, dy + 0.1f), 0.1f);
        float vy = Mathf.Sqrt(2f * g * apex);
        float T = (vy + Mathf.Sqrt(Mathf.Max(0f, vy * vy - 2f * g * dy))) / g;
        var flat = new Vector3(to.X - from.X, 0, to.Z - from.Z);
        State = BallState.Loose; GlobalPosition = from; Holder = null; Target = null; IsPass = false; IsCounter = false; Tier = 0;
        Velocity = new Vector3(flat.X / T, vy, flat.Z / T);
        ballistic = true; resting = false; LastThrower = null;
    }

    partial void OnPhysics(double delta)
    {
        float dt = (float)delta;
        var before = GlobalPosition;
        switch (State)
        {
            case BallState.Held: FollowHand(); break;
            case BallState.Flying: StepFlying(dt); break;
            case BallState.Loose: StepLoose(dt); break;
        }
        if (State is BallState.Flying or BallState.Loose) CheckClashes(before);
        if (ThreatVictim != null && State != BallState.Flying) EndThreat();
        if (Kind == BallKind.Can)
        {
            if (RoomClient.Current == null && IsInsideTree()) TickCan(dt);
            if (IsQueuedForDeletion()) return;
            UpdateCanVisual(dt);
        }
        UpdateVisual();
    }

    // Deux masses égales. Chaque déplacement est testé contre les autres sphères
    // et seules les paires qui se rapprochent échangent une impulsion.
    internal double IgnoreClashesUntil;
    internal void CheckClashes(Vector3 before)
    {
        foreach (var other in All)
        {
            if (Now < IgnoreClashesUntil || Now < other.IgnoreClashesUntil || other == this || other.State is not (BallState.Flying or BallState.Loose)) continue;
            var diff = GlobalPosition - other.GlobalPosition;
            float size = Radius + other.Radius;
            if (diff.LengthSquared() > size * size || diff.Dot(Velocity - other.Velocity) >= 0)
            {
                // Une balle rapide peut parcourir plus d'un diamètre par pas de physique.
                var step = GlobalPosition - before;
                float len = step.Length();
                if (len < .0001f) continue;
                var dir = step / len;
                var start = before - other.GlobalPosition;
                float along = -start.Dot(dir);
                float disc = along * along - start.LengthSquared() + size * size;
                if (disc < 0) continue;
                float at = along - Mathf.Sqrt(disc);
                if (at < 0 || at > len) continue;
                diff = start + dir * at;
                if (diff.Dot(Velocity - other.Velocity) >= 0) continue;
                GlobalPosition = before + dir * at;
            }
            var relative = Velocity - other.Velocity;
            var n = diff.IsZeroApprox() ? -relative.Normalized() : diff.Normalized();
            float closing = -relative.Dot(n);
            if (closing <= .01f) continue;
            var push = n * ((size - diff.Length()) * .5f);
            GlobalPosition += push;
            other.GlobalPosition -= push;
            var impulse = n * (.91f * closing);
            Deflect(impulse);
            other.Deflect(-impulse);
            if (closing > 1.5f) GameEvents.RaiseBallBounced(this, GlobalPosition - n * Radius, n, closing);
        }
    }

    void Deflect(Vector3 impulse)
    {
        Velocity += impulse;
        if (BinomePass) State = BallState.Loose;
        resting = ballistic = guidedPass = IsPass = IsCounter = false;
        Target = null;
        EndThreat();
    }

    void FollowHand()
    {
        var p = Holder;
        if (p == null || p.IsGhost || p.HeldBall != this) { Holder = null; State = BallState.Loose; return; }
        GlobalPosition = HoldPosition(p, HolderHand);
        Velocity = Vector3.Zero;
    }

    // ------------------------------------------------------------------ vol

    void StepFlying(float dt)
    {
        // Une passe manquée ou interrompue ne devient jamais un tir adverse.
        // Après l'arrivée, laisser un pas à TickReceivePass pour la prise en main.
        if (BinomePass && (!guidedPass || Target is not { IsHuman:true } || LastThrower?.IsHuman != true ||
            !Target.CanReceiveWith((int)passHand)))
        {
            State = BallState.Loose;
            Target = null;
            guidedPass = IsPass = false;
            StepLoose(dt);
            return;
        }
        var T = Tuning.C.Throw;
        var start = GlobalPosition;
        ComputeVelocity(dt);
        var motion = Velocity * dt;
        var sweep = SweepWorld(start, motion);
        if (keepInCourt && Arena.Current is { } court)
            FenceMotion(start,motion,ShotRoute.Envelope(court,Radius),ref sweep);
        var end = start + motion * sweep.Fraction;
        if (!basketShot && ResolveContacts(start, end)) { if (State != BallState.Held) GlobalPosition = end; return; }
        if (MatchDirector.Current?.Hoops?.TryScore(this,start,end) == true) return;
        GlobalPosition = end;
        if (sweep.Hit && Kind == BallKind.Can && Shaken) { CanImpact(end); return; }
        if (sweep.Hit) EnvResponse(sweep.Normal, sweep.Floor);
        if (State == BallState.Flying)
        {
            if (Velocity.Length() < 2f && !guidedPass && Target == null) State = BallState.Loose;
            else if (Now - ThrownAt > 8.0) State = BallState.Loose;
        }
    }

    void ComputeVelocity(float dt)
    {
        var T = Tuning.C.Throw;
        if (guidedPass && Target != null)
        {
            passElapsed += dt;
            float s = passElapsed / passDur;
            var end = Target.Hands[(int)passHand].Origin;
            var line = passStart.Lerp(end, Mathf.Min(s, 1f));
            var np = line + Vector3.Up * (4f * T.PassApex * Mathf.Min(s, 1f) * (1f - Mathf.Min(s, 1f)));
            Velocity = (np - GlobalPosition) / dt;
            if (s >= 1f) { guidedPass = false; if (!BinomePass) Target = null; ballistic = false; }
            return;
        }
        guidedPass = false;
        if (Bend!=0 || IsLob)
        {
            // La cible peut esquiver. L'arc a un point d'arrivée fixe et ne
            // poursuit pas un joueur qui s'est déplacé ou baissé après le tir.
            arcDistance+=cmdSpeed*dt;
            float t=arcDistance/arc.Length;
            Velocity=(arc.Point(t)-GlobalPosition)/dt;
            if (t>=1) { Target=null; EndThreat(); }
            return;
        }
        if (Target != null) { LockedVelocity(dt); return; }
        FreeVelocity(dt, 1f);
    }

    void FreeVelocity(float dt, float gravityScale)
    {
        var T = Tuning.C.Throw;
        var v = Velocity;
        v += Vector3.Down * (T.Gravity * gravityScale) * dt;
        if (!ballistic)
        {
            float sp = v.Length();
            v -= v * Mathf.Min(0.5f, T.Drag * sp * dt);
            v += T.SpinCurve * Spin.Cross(v) * dt;
        }
        Velocity = v;
    }

    bool TargetStillValid(Player tgt)
    {
        if (tgt.IsGhost || tgt.Hearts <= 0) return false;
        if (tgt.Position is PositionState.OutOfZone or PositionState.OutOfPlay && !targetWasOutAtThrow) return false;
        return true;
    }
    bool targetWasOutAtThrow;

    void LockedVelocity(float dt)
    {
        var T = Tuning.C.Throw;
        var tgt = Target!;
        if (!TargetStillValid(tgt)) { Target = null; FreeVelocity(dt, 1f); return; }
        var pos = GlobalPosition;
        var aim = tgt.Torso + Vector3.Up * T.AimAboveTorso;

        // la ligne de vue coupée 0,2 s fait tomber le verrou
        bool clear = tgt.Position == PositionState.OutOfPlay || Sight.Clear(this, pos, aim);
        if (!clear) { losLost += dt; if (losLost >= T.LosLostDrop) { Target = null; FreeVelocity(dt, 1f); return; } }
        else losLost = 0f;

        var rawV = tgt.HeadVelocity; rawV.Y = 0;
        targetVelSmooth = targetVelSmooth.Lerp(rawV.LimitLength(3.2f), 1f - Mathf.Exp(-dt / Mathf.Max(T.TargetVelSmoothing, 1e-3f)));

        var toAim = aim - pos;
        float dRest = toAim.Length();
        var cur = Velocity.LengthSquared() > 1e-6f ? Velocity.Normalized() : toAim.Normalized();
        if (Velocity.Dot(toAim) < 0f) { Target = null; FreeVelocity(dt, 1f); return; }   // elle a dépassé la cible : plus de verrou

        // vitesse : F3 en vol, la cible qui fonce sur le lanceur ne raccourcit pas le vol sous t_min
        float speed = cmdSpeed;
        if (!IsCounter && !homeShot)
        {
            float tau = Mathf.Max(T.TMin - (float)(Now - ThrownAt), dt);
            var away = toAim.LengthSquared() > 1e-6f ? -toAim.Normalized() : Vector3.Zero;
            float vClose = targetVelSmooth.Dot(away);
            float cap = (dRest - vClose * tau) / tau;
            speed = Mathf.Clamp(Mathf.Min(cmdSpeed, cap), 1f, Mathf.Max(cmdSpeed, 1f));   // cmdSpeed peut être nul (balle lâchée sans élan)
        }
        float tRest = dRest / speed;
        if (tRest > T.FreeTime)
        {
            var anticipated = aim + targetVelSmooth * tRest;
            var want = (anticipated - pos).Normalized();
            Velocity = ThrowMath.RotateToward(cur, want, Mathf.DegToRad(T.HomingRate) * dt) * speed;   // pas de gravité
        }
        else
        {
            var v = cur * speed;
            v += Vector3.Down * (T.Gravity * T.LateGravity) * dt;
            v += T.SpinCurve * Spin.Cross(v) * dt;                 // l'effet ne joue que dans la phase libre
            Velocity = v;
        }
    }

    // ------------------------------------------------------------------ balayage contre le décor

    struct Sweep { public float Fraction; public bool Hit, Floor; public Vector3 Normal; }

    // Au-dessus des rambardes, retenir également la tangente d'un tir manqué.
    // Un choc plus proche fourni par CastMotion garde toujours la priorité.
    static void FenceMotion(Vector3 from,Vector3 motion,Aabb area,ref Sweep result)
    {
        for (int i=0;i<3;i++)
        {
            float v=motion[i];
            if (Mathf.Abs(v)<.000001f) continue;
            float t=((v>0 ? area.End[i] : area.Position[i])-from[i])/v;
            if (t>=result.Fraction) continue;
            var n=Vector3.Zero;
            n[i]=-Mathf.Sign(v);
            result=new Sweep { Fraction=Mathf.Max(0,t), Hit=true, Floor=n.Y>0, Normal=n };
        }
    }

    Sweep SweepWorld(Vector3 start, Vector3 motion)
    {
        var res = new Sweep { Fraction = 1f };
        if (motion.LengthSquared() < 1e-10f) return res;
        float R = Radius;
        uint mask = Layers.Decor | Layers.Floor;
        if (Arena.Current?.Station != true && Target != null && Target.Position == PositionState.OutOfPlay && Target.Torso.DistanceTo(start) < 1.5f) mask = Layers.Floor;
        if (IsInsideTree())
        {
            var space = GetWorld3D()?.DirectSpaceState;
            if (space != null)
            {
                sweepShape ??= new SphereShape3D { Radius = R };
                sweepShape.Radius = R;
                var q = new PhysicsShapeQueryParameters3D
                {
                    Shape = sweepShape, Transform = new Transform3D(Basis.Identity, start), Motion = motion,
                    CollisionMask = mask, CollideWithBodies = true, CollideWithAreas = false,
                };
                var r = space.CastMotion(q);
                if (r.Length >= 2 && r[0] < 1f)
                {
                    res.Fraction = r[0]; res.Hit = true;
                    var q2 = new PhysicsShapeQueryParameters3D
                    {
                        Shape = sweepShape, Transform = new Transform3D(Basis.Identity, start + motion * r[1]), CollisionMask = mask,
                        CollideWithBodies = true, CollideWithAreas = false, Margin = 0.02f,
                    };
                    var info = space.GetRestInfo(q2);
                    var n = info.Count > 0 ? (Vector3)info["normal"] : -motion.Normalized();
                    if (n.Dot(motion) > 0f) n = -n;
                    res.Normal = n.LengthSquared() > 1e-6f ? n.Normalized() : -motion.Normalized();
                    res.Floor = res.Normal.Y > 0.7f;
                }
            }
        }
        // sol plat de repli à y = 0
        if (motion.Y < 0f)
        {
            float tPlane = (start.Y - R) / -motion.Y;
            if (tPlane < 0f) tPlane = 0f;
            if (tPlane < res.Fraction) { res.Fraction = tPlane; res.Hit = true; res.Normal = Vector3.Up; res.Floor = true; }
        }
        return res;
    }

    void EnvResponse(Vector3 n, bool floorHit)
    {
        var T = Tuning.C.Throw;
        float speed = Velocity.Length();
        if (Mathf.Abs(Velocity.Dot(n)) > 1.5f) GameEvents.RaiseBallBounced(this, GlobalPosition - n * Radius, n, speed);
        if (Bend!=0 || IsLob) EndThreat();
        if (BinomePass) State = BallState.Loose;
        if (Target != null || guidedPass || IsPass)
        {
            Target = null; guidedPass = IsPass = IsCounter = false;
            EndThreat();
        }
        float e = floorHit ? .70f : .82f;
        var vn = n * Velocity.Dot(n); var tan = Velocity - vn;
        Velocity = tan * 0.92f - vn * e;
        ballistic = false;
        if (State == BallState.Flying)
        {
            if (floorHit) { State = BallState.Loose; EndThreat(); }
            else if (++decorBounces >= T.MaxDecorBounces) { State = BallState.Loose; EndThreat(); }
        }
    }

    void StepLoose(float dt)
    {
        var T = Tuning.C.Throw;
        if (resting && Velocity.LengthSquared() < 1e-4f && GlobalPosition.DistanceSquaredTo(restPos) < 1e-4f) return;
        resting = false;
        var start = GlobalPosition;
        FreeVelocity(dt, 1f);
        var motion = Velocity * dt;
        var sweep = SweepWorld(start, motion);
        GlobalPosition = start + motion * sweep.Fraction;
        if (sweep.Hit)
        {
            float speed = Velocity.Length();
            var n = sweep.Normal;
            if (Mathf.Abs(Velocity.Dot(n)) > 1.5f) GameEvents.RaiseBallBounced(this, GlobalPosition - n * Radius, n, speed);
            float e = sweep.Floor ? .70f : .82f;
            var vn = n * Velocity.Dot(n); var tan = Velocity - vn;
            Velocity = tan * 0.97f - vn * e;
            ballistic = false;
            if (sweep.Floor && Mathf.Abs(Velocity.Dot(n)) < 0.6f)
            {
                // posée : roule et s'arrête
                Velocity = new Vector3(Velocity.X, 0, Velocity.Z);
                float sp = Velocity.Length();
                Velocity = sp > 1e-3f ? Velocity * Mathf.Max(0f, sp - T.RollDecel * dt) / sp : Vector3.Zero;
                if (Velocity.LengthSquared() < 0.0025f) { Velocity = Vector3.Zero; resting = true; restPos = GlobalPosition; }
            }
        }
    }

    // ------------------------------------------------------------------ contacts : attrape, parade, bouclier, touche

    bool ResolveContacts(Vector3 a, Vector3 b)
    {
        // La réception entre les deux camps est jugée comme une passe par le
        // joueur, même s'il avait déjà ouvert une fenêtre d'attrape.
        if (BinomePass) return false;
        var T = Tuning.C.Throw; var D = Tuning.C.Defense;
        double now = Now;
        var thrower = LastThrower;

        // 1. défenses (meilleure : attrape parfaite > attrape > bouclier > parade > bombe)
        DefenseHit best = default;
        foreach (var p in Player.All)
        {
            if (p == thrower) continue;
            var r = p.EvaluateDefense(this, a, b, now);
            if (r.Kind == DefenseHit.None) continue;
            if (r.Rank > best.Rank || (r.Rank == best.Rank && r.S < best.S)) best = r;
        }
        switch (best.Kind)
        {
            case DefenseHit.Catch:
                best.Who!.ApplyCatch(this, best.Hand, best.Perfect);
                return true;
            case DefenseHit.Shield:
                ApplyShield(best.Who!);
                return true;
            case DefenseHit.Parry:
                best.Who!.ApplyParry(this, best.Hand);
                return true;
            case DefenseHit.BombBlow:
                Explode(GlobalPosition);
                return true;
            case DefenseHit.HandHit:
                HitPlayer(best.Who!, GlobalPosition);
                return true;
        }

        // 2. touches du corps : capsule tête → bassin (+ rayon de balle), passes inoffensives
        if (IsPass || thrower == null && Kind != BallKind.Bomb) return false;
        if (!IsCounter && ThrowOrigin.DistanceTo(b) < (homeShot ? .24f : T.IntangibleFirst)) return false;     // intangible sur le premier 1,2 m
        float reach = D.BodyRadius + Radius;
        Player? hit = null; float hitS = float.MaxValue;
        bool onlyTarget = Target != null && Target.Torso.DistanceTo(b) < D.TargetOnlyNear;
        foreach (var p in Player.All)
        {
            if (p == thrower || (thrower != null && p.Team == thrower.Team)) continue;
            if (onlyTarget && p != Target) continue;
            bool lostTracking = p == Target && p.Position == PositionState.TrackingLost && !p.IsGhost;
            // Une perte de suivi ne contourne pas le délai entre deux dégâts.
            // Les parades ont déjà été évaluées, y compris pendant ce délai.
            if (p.Invulnerable || (!p.Touchable && !lostTracking)) continue;
            // La capsule se rétracte avec la hauteur mesurée. Son sommet correspond
            // au casque au lieu de laisser un volume invisible au-dessus du crâne.
            var top = p.HeadPos - Vector3.Up*(Arena.Current?.Station == true ? .124f : 0f);
            var bottom = p.HeadPos - Vector3.Up*D.BodyDrop;
            bottom.Y = Mathf.Min(top.Y,Mathf.Max(bottom.Y,p.FloorY+D.BodyRadius));
            float d2 = ThrowMath.SegmentSegmentDistSq(a, b, top, bottom, out float s, out float body);
            if (d2 <= reach * reach && s < hitS &&
                (Arena.Current?.Station != true || Sight.Clear(this,a.Lerp(b,s),top.Lerp(bottom,body))))
            { hitS = s; hit = p; }
        }
        if (hit == null) return false;
        var at = a.Lerp(b, hitS);
        if (Kind == BallKind.Bomb) { Explode(at); return true; }
        HitPlayer(hit, at);
        return true;
    }

    void Explode(Vector3 at)
    {
        EndThreat();
        Target = null; guidedPass = false;
        Velocity = Vector3.Zero; State = BallState.Loose;
        BombDetonate?.Invoke(this, at);
    }

    void HitPlayer(Player victim, Vector3 at)
    {
        var by = LastThrower;
        EndThreat();
        if (Kind == BallKind.Can) { CanSplash(victim, at); return; }
        bool counter = IsCounter;
        var v = Velocity;
        Target = null; guidedPass = false; IsPass = false; IsCounter = false;
        State = BallState.Loose;
        Velocity = -v * 0.2f + Vector3.Up * 1.0f;                   // la balle qui a touché devient libre
        victim.TakeHit(this, by, at);
        if (counter && by != null) GameEvents.RaiseCounterHit(by, victim);
    }

    void ApplyShield(Player owner)
    {
        var T = Tuning.C.Throw;
        double now = Now;
        var thrower = LastThrower;
        float speed = Velocity.Length();
        var n = (GlobalPosition - owner.Hands[0].Origin).Normalized();
        EndThreat();
        ShieldHit?.Invoke(owner, this);
        if (Kind == BallKind.Bomb) { Target = null; guidedPass = false; Velocity = Vector3.Zero; State = BallState.Loose; return; }
        bool raised = owner.ShieldRaisedRecently(now);
        if (raised && thrower != null && !thrower.IsGhost)
        {
            // renvoi verrouillé sur le lanceur
            float sp = Mathf.Max(speed, T.VMinLocked);
            LastThrower = owner; ThrownAt = now; ThrowOrigin = GlobalPosition; IsPass = false;
            Target = thrower; Velocity = (Anticipate(GlobalPosition, thrower, sp) - GlobalPosition).Normalized() * sp;
            BeginFlight(sp, false, HandSide.Left);
            State = BallState.Flying;
            return;
        }
        Target = null; guidedPass = false; IsPass = false;
        var vn = n * Velocity.Dot(n);
        Velocity = (Velocity - vn) * 0.5f + n * Mathf.Max(2f, speed * 0.3f);
        State = BallState.Loose;
    }

    // ------------------------------------------------------------------ visuel minimal

    MeshInstance3D? ringMesh;
    StandardMaterial3D? ringMat;
    Team? shownTeam;
    Node3D? bodyNode;
    internal StudioBall? MatchShell { get; private set; }

    void BuildVisual()
    {
        float r = Radius;
        if (Kind==BallKind.Normal)
        {
            bodyNode = MatchShell = StudioBall.Mount(this,r,StudioIndex);
            return;
        }
        if (Kind==BallKind.Can) { BuildCanVisual(); return; }
        if (Arena.Current?.Station == true)
        {
            bodyNode = Halle.Model(this,"surcharge");
        }
        else
        {
            var mesh = new MeshInstance3D
            {
                Name = "Corps", Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 24, Rings = 12 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Kind == BallKind.Bomb ? new Color(0.12f, 0.12f, 0.14f) : new Color(0.92f, 0.92f, 0.88f), Roughness = 0.6f },
            };
            AddChild(mesh); bodyNode = mesh;
        }
        ringMat = new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = Colors.White, EmissionEnergyMultiplier = 2f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        ringMesh = new MeshInstance3D
        {
            Name = "Liseré", Mesh = new TorusMesh { InnerRadius = r * 0.97f, OuterRadius = r * 1.06f, Rings = 24, RingSegments = 6 },
            MaterialOverride = ringMat, Visible = false,
        };
        AddChild(ringMesh);
    }

    void UpdateVisual()
    {
        if (ringMesh == null || ringMat == null) return;
        var owner = State == BallState.Held ? Holder : State == BallState.Flying ? LastThrower : null;
        Team? t = owner?.Team;
        if (t == shownTeam) return;
        shownTeam = t;
        ringMesh.Visible = t != null && MatchShell == null;
        if (t != null) { var c = TeamColors.Of(t.Value); ringMat.AlbedoColor = c; ringMat.Emission = c; }
    }
}
