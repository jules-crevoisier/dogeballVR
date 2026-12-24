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
    static float GroundRadius => Arena.Current?.Gallery==true ?
        Mathf.Max(Tuning.C.Safety.BodyColumnRadius+.025f,Tuning.C.Bots.AgentRadius) : Tuning.C.Bots.AgentRadius;
    public static NavGrid Nav => sharedNav ??= new NavGrid(Map,Tuning.C.Bots.NavCell,GroundRadius);
    /// <summary>Oublie la carte et la grille (tests, changement de carte).</summary>
    public static void ResetNav() { sharedMap = null; sharedNav = null; }

    // ------------------------------------------------------------------ état public (lecture : tests, caméra TV, HUD de debug)
    public readonly Player P;
    /// <summary>Compétence (0..1) imposée par la vitrine / le spectacle ; null = <c>Tuning.C.Bots.Skill</c>.</summary>
    public float? SkillOverride;
    static MatchDirector? PracticeMatch => MatchDirector.Current is { Practice: true, Phase: MatchPhase.Playing } m ? m : null;
    public float Skill
    {
        get
        {
            float normal = Mathf.Clamp(SkillOverride ?? Tuning.C.Bots.Skill, 0f, 1f);
            return PracticeMatch != null ? Mathf.Min(normal, Tuning.C.Practice.BotSkill) : normal;
        }
    }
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
    double nextThink, nextReplan, counterAt, nextPass;
    double coverUntil, nextCover;
    bool lowCover;
    Vector3 lastPathGoal = new(1e6f, 0, 1e6f);
    double actT0, holdFireUntil, cooldownUntil;
    float chargeWanted;
    bool feinting; int feintsDone;
    bool releasedThisSwing;
    MatchPhase lastPhase = MatchPhase.Boot;
    int lastRound = -1;
    MapLayout.BalconyT? route;
    double deckUntil, nextDeck;
    bool wentUp;
    bool liftPlan; double perchUntil, liftCrouchUntil;
    bool crouchWanted;
    Ball? fetchBall;
    /// <summary>Balle que le bot va chercher (les coéquipiers évitent de viser la même).</summary>
    public Ball? FetchTarget => fetchBall;
    double fetchSince;
    float crouchAmt;                 // 0 debout .. 1 accroupi
    HandSide prefHand;
    int shotsThisRound;
    bool passPlan;
    double possession = -1;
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
        // Le ballon part de la pose de contact de cette image. Une décision
        // tactique ultérieure ne réécrit ni la main ni la cible de la passe.
        if (Act == ThrowAct.Swing && !feinting && !releasedThisSwing &&
            now-actT0 >= Tuning.C.Bots.SwingTime*ThrowMotion.ReleasePart)
        {
            if (P.HeldBall == null || ShotTarget == null || ShotTarget.IsGhost || P.HeldHand != ThrowHand ||
                (ShotIsPass ? !CanFeed(ShotTarget, now) : !CanFire(ShotTarget, now))) Act = ThrowAct.None;
            else
            {
                DoRelease();
                Act = ThrowAct.Follow;
                actT0 = now;
            }
        }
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

    // Marge calculée depuis la victime, partagée par les deux attaquants.
    // On anticipe le vol le plus rapide (main déjà tendue, rayon de contact).
    // Aucun changement de la durée du stun ni de la parade des joueurs.
    internal double EarliestShot(Player e)
    {
        if (e.StunEndsAt <= 0 || GameClock.Now < e.SplashedUntil) return 0;   // aspergé par une canette : on en profite
        var flight = Mathf.Max(0, EyePos.DistanceTo(e.Torso) - 1.2f) /
            Mathf.Max(Tuning.C.Throw.CounterSpeed, Tuning.C.Throw.VMax);
        return e.StunEndsAt + Mathf.Max(.12f, Tuning.C.Bots.PostStunRead - flight);
    }

    bool CanFire(Player e, double now)
    {
        if (now < EarliestShot(e)) return false;
        // Une autre cible légitime n'autorise pas un tir à travers le joueur au réveil.
        foreach (var other in Player.All)
        {
            if (other == e || other.Team == P.Team || other.IsGhost || other.GetParent() != P.GetParent() ||
                now >= EarliestShot(other)) continue;
            var start = P.HandPos(P.HeldHand);
            var near = Geometry3D.GetClosestPointToSegment(other.Torso, start, e.Torso);
            if (near.DistanceSquaredTo(other.Torso) < .75f * .75f) return false;
        }
        // Le verrou réel peut être resté sur un autre adversaire après un croisement.
        // Le contre prioritaire, lui, ignore le verrou.
        return P.CounterTarget == e && now <= P.CounterUntil ||
            P.LockTarget == null || P.LockTarget == e && !P.LockBlocked;
    }

    bool CanFeed(Player mate, double now)
    {
        if (now < nextPass || P.RelayReady || P.HeldBall?.Kind != BallKind.Normal ||
            mate.IsGhost || !mate.HandsActive || mate.GateBusy || P.GateBusy ||
            mate.Driver is BotDriver ally && now < ally.nextPass ||
            EyePos.DistanceTo(mate.HeadPos) is <= 1.5f or >= 8f) return false;
        return P.PassPossible(mate) && CanSee(mate);
    }

    // Laisser le contre au joueur qui vient d'attraper. Son partenaire doit
    // viser ailleurs dès l'armement, puis jusqu'à la fin du vol et de la protection.
    bool AvailableTarget(Player e)
    {
        if (e == ForcedTarget) return !e.IsGhost;
        if (PracticeMatch is { } practice && !practice.PracticeShotReady(e)) return false;
        if (!e.Touchable || P.CounterTarget != e && (e.HandsState == HandsState.Stunned && GameClock.Now >= e.SplashedUntil ||
            GameClock.Now < EarliestShot(e) - .35)) return false;
        if (Mate() is { IsGhost:false } mate)
        {
            if (mate.HeldBall != null && mate.CounterTarget == e && GameClock.Now <= mate.CounterUntil) return false;
            if (mate.Driver is BotDriver bot && bot.Act is ThrowAct.Aim or ThrowAct.Swing &&
                !bot.ShotIsPass && bot.ShotTarget == e) return false;
            if (mate.IsHuman && mate.Armed && mate.LockTarget == e && !mate.LockBlocked) return false;
        }
        foreach (var b in Ball.All)
            if (b.State == BallState.Flying && !b.IsPass && b.Target == e && b.LastThrower?.Team == P.Team)
                return false;
        return true;
    }

    /// <summary>À portée comparable, alterner les adversaires entre deux possessions.</summary>
    internal Player? PickTarget()
    {
        if (ForcedTarget != null && GodotObject.IsInstanceValid(ForcedTarget) && !ForcedTarget.IsGhost) return ForcedTarget;
        Player? best = null; float bestScore = float.MaxValue;
        foreach (var e in Enemies())
        {
            if (!AvailableTarget(e)) continue;
            float d = (e.Head.Origin - EyePos).Length();
            float s = Mathf.Abs(d - 6f) * 0.5f;
            if (!CanSee(e)) s += 3f;
            // Une main occupée ne peut pas attraper. Favoriser le duel contre le porteur.
            if (e.HeldBall != null) s -= .8f;
            if (e == lastOpponent) s += 1.8f;
            if (e == ShotTarget && Mode == BotMode.Position) s -= 0.7f;
            // aspergé par une canette : la cible du moment (c'est la récompense du lanceur)
            if (GameClock.Now < e.SplashedUntil) s -= Tuning.C.Can.BotFocus;
            if (s < bestScore) { bestScore = s; best = e; }
        }
        return best;
    }

    void Think(double now)
    {
        if (Arena.Current is { Gallery:true } court && ThinkGallery(court,now)) return;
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
        if (Act != ThrowAct.None) return;
        if (P.Level > 0) { ThinkPerched(now); return; }
        if (def.Kind is DefKind.Catch or DefKind.Dodge && def.Active(now)) return;   // la défense prime

        bool holding = P.HeldBall != null;
        crouchWanted = false;
        if (holding && possession != P.HeldBall!.HeldSince)
        {
            possession = P.HeldBall.HeldSince;
            coverUntil = 0;
            fetchBall = null;
            float bias = Mate()?.IsHuman == true && PassBias > 0 ? Mathf.Max(PassBias, 1.5f) : PassBias;
            passPlan = !P.RelayReady && rng.NextDouble() < Tuning.C.Bots.PassChance * bias;
            counterAt = PracticeMatch == null && P.CounterTarget != null && rng.NextDouble() < Tuning.C.Bots.CounterChance
                ? now + Tuning.C.Bots.CounterDelay * (.7 + .6 * rng.NextDouble()) : double.PositiveInfinity;
        }
        if (holding)
        {
            if (P.CounterTarget is { } counter)
            {
                // Ne pas attendre un contre impossible : chercher une autre ouverture.
                double ready = EarliestShot(counter);
                if (Math.Max(ready, counterAt) <= P.CounterUntil && now <= P.CounterUntil &&
                    AvailableTarget(counter) && CanSee(counter))
                {
                    // Préparer le geste pendant la fin du stun. Le lâcher est
                    // revalidé au contact, même si la cible se rapproche.
                    if (now >= counterAt && now >= ready - .35 - Tuning.C.Bots.ThinkInterval)
                        BeginShot(counter, false, now);
                    return;
                }
                P.CounterTarget = null;
            }
            var mate = Mate();
            var target = PickTarget();
            ShotIsPass = false;
            // Si la ligne est fermée, privilégier la passe au partenaire démarqué.
            if (mate != null && CanFeed(mate, now) && (passPlan ||
                PassBias > 0 && target != null && !CanSee(target) && !Map.SegmentBlocked(mate.HeadPos, target.Torso)))
            { BeginShot(mate, true, now); return; }
            if (target == null) { Mode = BotMode.Wander; Wander(); return; }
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
        if (recvBall != null) { fetchBall = null; hasGoal = false; return; }
        if (!Filmed && now >= nextCover && FindThreat() is { } threat &&
            rng.NextDouble() < Tuning.C.Bots.CoverChance)
        {
            Mode = BotMode.Cover;
            var (cell, crouch) = FindCover(threat);
            SetGoal(cell);
            lowCover = crouch;
            fetchBall = null;
            coverUntil = now + Tuning.C.Bots.CoverCommit;
            nextCover = coverUntil + .35;
        }
        if (Mode == BotMode.Cover && now < coverUntil)
        {
            crouchWanted = lowCover && new Vector2(goal.X - EyePos.X, goal.Z - EyePos.Z).Length() < .5f;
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
            // canettes comprises : le joueur doit aussi s'en méfier ; la bombe reste aux humains
            if (b.Kind == BallKind.Bomb || !b.IsFree || b.IsReservedAgainst(P) || !b.IsInsideTree()) continue;
            if (b.GetParent() != P.GetParent() && b.GetParent()?.GetParent() != P.GetParent()) { /* balles sous un autre nœud : accepté */ }
            var bp = b.GlobalPosition;
            if (Arena.Current is { Gallery:true } terrain && terrain.BalconyAt(bp) is { } floor && bp.Y>=floor.Height) continue;
            float d = new Vector2(bp.X - P.Head.Origin.X, bp.Z - P.Head.Origin.Z).Length();
            // Un adversaire bien plus proche la prendra : on laisse (sauf si c'est la seule).
            foreach (var e in Enemies()) if (new Vector2(bp.X - e.Head.Origin.X, bp.Z - e.Head.Origin.Z).Length() + Tuning.C.Bots.EnemyCloserMargin < d) { d += Tuning.C.Bots.EnemyCloserPenalty; break; }
            // Ne pas voler une balle à portée des mains de l'humain, ni accourir à deux sur la dernière.
            if (Mate() is { HeldBall:null, IsGhost:false, HandsActive:true } mate && mate.Level == P.Level)
            {
                float dist = new Vector2(bp.X - mate.HeadPos.X, bp.Z - mate.HeadPos.Z).Length();
                if (mate.IsHuman && dist < 1.05f && !b.IsReservedAgainst(mate) && !Map.SegmentBlocked(mate.HeadPos, bp)) continue;
                if (mate.Driver is BotDriver md && md.Mode == BotMode.Fetch && md.FetchTarget == b && dist <= d)
                {
                    if (dist < 2f) continue;
                    d += Tuning.C.Bots.MateBallPenalty;
                }
            }
            // une canette les attire plus qu'une balle (c'est l'objet qu'on se dispute)
            if (b.Kind == BallKind.Can) d -= Tuning.C.Can.BotLure;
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

    Player? lastOpponent;
    void BeginShot(Player target, bool pass, double now)
    {
        ShotTarget = target; ShotIsPass = pass;
        Mode = BotMode.Shoot;
        crouchWanted = false;
        if (Act != ThrowAct.None || now < cooldownUntil || now < holdFireUntil) return;
        // Release donne la priorité au contre. Ne pas rediriger sur un joueur
        // protégé une passe ou un tir délibérément préparé vers un autre.
        if (P.CounterTarget != target || PracticeMatch != null) P.CounterTarget = null;
        float charge;
        if (pass) charge = 0.15f;
        else if (P.CounterTarget == target) charge = 0f;
        else
        {
            float dist = (target.Head.Origin - EyePos).Length();
            // Plus loin et plus de temps : charge plus longue ; les débutants chargent peu.
            float k = Mathf.Clamp(dist / Tuning.C.Bots.ShootMax, 0.2f, 1f);
            charge = Mathf.Lerp(Tuning.C.Bots.ChargeMin, Tuning.C.Bots.ChargeMax, (float)rng.NextDouble() * k * (0.4f + 0.6f * Skill));
        }
        chargeWanted = !pass && PracticeMatch != null ? Mathf.Max(charge, Tuning.C.Practice.BotAim) : charge;
        ThrowHand = P.HeldBall != null ? P.HeldHand : prefHand;
        Act = ThrowAct.Aim; actT0 = now; feinting = false; feintsDone = 0; releasedThisSwing = false;
        hasGoal = false;
    }

    bool ThinkGallery(Arena court,double now)
    {
        bool play=Phase is MatchPhase.Playing or MatchPhase.Overtime && !P.IsGhost;
        bool activeShot=Act is ThrowAct.Aim or ThrowAct.Swing;
        if (P.Level==0)
        {
            if (wentUp)
            {
                wentUp=false; route=null; nextDeck=now+11;
                hasGoal=false; path.Clear();
            }
            if (!play || P.CounterTarget!=null || P.GateBusy)
            {
                route=null;
                if (P.GateBusy)
                {
                    nextDeck=now+3;
                    Mode=BotMode.Wander;
                    SetGoal(P.HeadPos+Vector3.Forward*Mathf.Sign(P.HeadPos.Z)*1.48f);
                    return true;
                }
                return false;
            }
            if (activeShot || P.GateLatched || now<nextDeck) return false;
            if (route==null)
            {
                var deck=court.NearestBalcony(P.HeadPos);
                if (deck==null || !VerticalSystem.FreeGate(P,deck) || deck.PadDistance(P.HeadPos)>5.32f) return false;
                bool own=(deck.Pad.X<0)==(P.Team==Team.Orange);
                if (!own || Mate() is { } friend && (friend.Level>0 ||
                    friend.Driver is BotDriver ally && ally.route==deck)) return false;
                // Un porteur profite d'une fenêtre de tir en hauteur pendant que
                // son équipier couvre le centre. Un ballon perdu là-haut reste récupérable.
                bool opportunity=P.HeldBall!=null && (P.Team==Team.Orange ? P.Slot==1 :
                    (P.Slot+Mathf.Max(1,lastRound))%2==1);
                bool upstairs=false;
                if (!opportunity && P.HeldBall==null)
                    foreach (var b in Ball.All)
                        if (b.IsFree && b.GlobalPosition.Y>=deck.Height && deck.ContainsXZ(b.GlobalPosition))
                        { upstairs=true;break; }
                if (!opportunity && !upstairs) return false;
                route=deck;
                deckUntil=now+4.7;
            }
            if (now>deckUntil || !VerticalSystem.FreeGate(P,route))
            {
                route=null; nextDeck=now+4.5;
                return false;
            }
            Mode=BotMode.Lift;
            crouchWanted=false;
            SetGoal(route.Pad);
            return true;
        }

        if (activeShot && play) return true;
        var balcony=court.NearestBalcony(P.HeadPos);
        if (balcony==null) return false;
        if (!wentUp)
        {
            wentUp=true; deckUntil=now+5.25;
            path.Clear();
        }
        route=balcony;
        crouchWanted=false;
        if (!play) Act=ThrowAct.None;
        if (!play || now>deckUntil || P.HeldBall==null && now>deckUntil-2.65)
        {
            Mode=BotMode.Lift;
            // Une sortie du cercle est nécessaire avant toute descente.
            bool occupied=!VerticalSystem.FreeGate(P,balcony);
            SetGoal(P.GateLatched || occupied ? balcony.Lookout : balcony.Pad);
            return true;
        }
        if (P.HeldBall==null)
        {
            foreach (var b in Ball.All)
            {
                if (!b.IsFree || b.IsReservedAgainst(P) || b.GlobalPosition.Y<balcony.Height || !balcony.ContainsXZ(b.GlobalPosition)) continue;
                Mode=BotMode.Fetch;
                fetchBall=b;
                SetGoal(b.GlobalPosition);
                crouchWanted=b.GlobalPosition.Y<P.FloorY+.89f && (b.GlobalPosition-P.HeadPos).Length()<1.74f;
                return true;
            }
        }
        var mark=balcony.Lookout;
        var dm=new Vector2(mark.X-P.HeadPos.X,mark.Z-P.HeadPos.Z);
        if (P.HeldBall!=null && dm.Length()<.56f && PickTarget() is { } target && CanSee(target))
        {
            hasGoal=false;
            BeginShot(target,false,now);
            return true;
        }
        Mode=BotMode.Perch;
        SetGoal(mark);
        return true;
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
        if (P.IsGhost || Act is ThrowAct.Aim or ThrowAct.Swing &&
            (!P.HandsActive || !ShotIsPass && ShotTarget != null && !AvailableTarget(ShotTarget)))
        { Act = ThrowAct.None; return; }
        double t = now - actT0;
        switch (Act)
        {
            case ThrowAct.Aim:
            {
                if (P.HeldBall == null || ShotTarget == null || ShotTarget.IsGhost || !CanSee(ShotTarget)) { Act = ThrowAct.None; return; }
                if (ShotIsPass && !CanFeed(ShotTarget, now)) { Act = ThrowAct.None; passPlan = false; return; }
                double contact = now + Tuning.C.Bots.SwingTime * ThrowMotion.ReleasePart;
                if (!ShotIsPass && !CanFire(ShotTarget, contact))
                {
                    if (t > .8) { Act = ThrowAct.None; cooldownUntil = now + .15; }
                    return;
                }
                bool locked = ShotIsPass || P.LockTarget == ShotTarget || P.CounterTarget == ShotTarget;
                // Armé et verrouillé : on garde la charge voulue ; sans verrou (pas de réponse du jeu), on tire après LockWait.
                bool ready = t >= 0.25 && (locked ? t >= chargeWanted : t >= chargeWanted + Tuning.C.Bots.LockWait);
                if (ready && Speed < 0.6f)
                {
                    feinting = !ShotIsPass && PracticeMatch == null && P.CounterTarget == null && feintsDone == 0 &&
                        rng.NextDouble() < Tuning.C.Bots.FeintChance;
                    Act = ThrowAct.Swing; actT0 = now; releasedThisSwing = false;
                }
                break;
            }
            case ThrowAct.Swing:
            {
                float u = (float)(t / Tuning.C.Bots.SwingTime);
                if (feinting && u >= 1f)
                {
                    feintsDone++; Act = ThrowAct.Aim;
                    actT0 = now - ThrowMotion.DrawTime;
                    chargeWanted = .25f; feinting = false;
                }
                break;
            }
            case ThrowAct.Follow:
                if (t >= ThrowMotion.FollowTime) { Act = ThrowAct.None; cooldownUntil = now + Tuning.C.Bots.RecoverTime; shotsThisRound++; }
                break;
        }
    }

    void DoRelease()
    {
        releasedThisSwing = true;
        var target = ShotTarget!;
        var from = P.HandPos(ThrowHand);
        if (ShotIsPass)
        {
            passPlan = false;
            Released?.Invoke(ThrowHand, (target.Torso - from).Normalized() * Tuning.C.Throw.PassVMax, Vector3.Zero);
            if (P.PassToMate()) nextPass = GameClock.Now + Tuning.C.Bots.TeamPassCooldown;
            return;
        }
        float speed = Mathf.Lerp(Tuning.C.Bots.ThrowSpeedMin, Tuning.C.Bots.ThrowSpeedMax, Mathf.Clamp(0.25f + 0.55f * Skill + 0.2f * (float)rng.NextDouble(), 0f, 1f));
        if (PracticeMatch != null) speed = Mathf.Min(speed, Tuning.C.Practice.BotThrowSpeed);
        // Point visé : le torse, anticipé du déplacement de la cible (les débutants n'anticipent qu'à moitié).
        var aim = target.Torso;
        float flight = Mathf.Max(0.1f, (aim - from).Length() / speed);
        aim += target.HeadVelocity * flight * Mathf.Lerp(0.3f, 0.9f, Skill) * 0.5f;
        var dir = (aim - from).Normalized();
        // Erreur d'angle : large pour un débutant, faible pour un fort.
        float err = Mathf.DegToRad(Mathf.Lerp(5.5f, 0.6f, Skill)) * Gauss();
        dir = dir.Rotated(Vector3.Up, err);
        var v = dir * speed;
        var spin = Vector3.Zero;
        Released?.Invoke(ThrowHand, v, spin);
        P.Release(ThrowHand, v, spin);
        if (P.HeldBall == null)
        {
            lastOpponent = target;
            PracticeMatch?.RememberPracticeShot(target);
        }
    }

    // ------------------------------------------------------------------ marche
    // La zone de sécurité est plus large que le disque d'activation. Un bot
    // en attente sur le bord ne reçoit donc pas nécessairement GateBusy.
    // Seul le bot marche vers la sortie, le poste du joueur reste inchangé.
    void YieldGate(Vector3 pos, ref Vector3 desired, float speed)
    {
        if (Arena.Current is not { Gallery:true } court) return;
        var deck=court.NearestBalcony(pos);
        if (deck==null || deck.PadDistance(pos)>1.16f) return;
        foreach (var other in Player.All)
        {
            if (other==P || !GodotObject.IsInstanceValid(other) || !other.IsHuman ||
                other.GetParent()!=P.GetParent() || deck.PadDistance(other.HeadPos)>.98f) continue;
            // Au sol, traverser l'ouverture vers la piste. En haut, rejoindre
            // le centre du balcon. Le trajet reste soumis aux collisions.
            var exit=P.Level==0 ? deck.Pad+Vector3.Forward*Mathf.Sign(deck.Pad.Z)*1.62f : deck.Lookout;
            exit.Y=0;
            var away=exit-pos;
            if (away.LengthSquared()>.01f)
                desired=away.Normalized()*Mathf.Min(speed,2.4f);
            return;
        }
    }

    void Walk(float dt, double now)
    {
        var pos = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
        bool still = Act is ThrowAct.Aim or ThrowAct.Swing || P.IsCrouched && crouchAmt > 0.9f && Mode == BotMode.Cover
                     || P.Level > 0 && Mode != BotMode.Lift && Arena.Current?.Gallery!=true;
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

        YieldGate(pos,ref desired,maxSpeed);
        vel = vel.MoveToward(desired, Tuning.C.Bots.WalkAccel * (def.Kind == DefKind.Dodge ? 3f : 1f) * dt);
        if (vel.Length() > maxSpeed) vel = vel.Normalized() * maxSpeed;
        var np = pos + vel * dt;
        // Les avatars se traversent ; seuls les décors arrêtent le bot (glissement par axe).
        float r = Arena.Current?.Gallery==true ? GroundRadius : Tuning.C.Bots.AgentRadius*.8f;
        bool lvl0 = P.Level == 0;
        // La grille borne le but, pas l'élan après une esquive ou un K.O.
        // Annuler seulement la composante qui franchit la limite de jeu.
        if (lvl0 && Arena.Current is { Station:true } court)
        {
            var edge=court.PlayHalfExtents;
            if (Mathf.Abs(np.X)>edge.X) { np.X=Mathf.Clamp(np.X,-edge.X,edge.X); vel.X=0; }
            if (Mathf.Abs(np.Z)>edge.Y) { np.Z=Mathf.Clamp(np.Z,-edge.Y,edge.Y); vel.Z=0; }
        }
        if (lvl0 && Map.Blocked(np.X, np.Z, r))
        {
            if (!Map.Blocked(np.X, pos.Z, r)) { np.Z = pos.Z; vel.Z = 0; }
            else if (!Map.Blocked(pos.X, np.Z, r)) { np.X = pos.X; vel.X = 0; }
            else { np = pos; vel = Vector3.Zero; }
        }
        if (!lvl0 && Arena.Current is { Gallery:true } deck && !deck.WalkableOnDeck(np,.322f))
        {
            var a=new Vector3(np.X,0,pos.Z);
            var b=new Vector3(pos.X,0,np.Z);
            if (deck.WalkableOnDeck(a,.322f)) { np=a; vel.Z=0; }
            else if (deck.WalkableOnDeck(b,.322f)) { np=b; vel.X=0; }
            else { np=pos; vel=Vector3.Zero; }
        }
        newPos = np;
    }
    Vector3 newPos;
}
