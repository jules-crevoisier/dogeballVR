using Godot;

using DogeballVR.Net;

namespace DogeballVR.Gameplay;

/// <summary>
/// Mesures d'un lancer VR (bac à sable des contrôles) : geste brut de la main (vitesse sur les 4 dernières images, rotation du poignet)
/// et décision du jeu (vitesse retenue, mode, effet). Mêmes valeurs que celles que reçoit la balle.
/// </summary>
public readonly record struct ThrowReading(int Hand, Vector3 HandVelocity, float HandSpin, Vector3 Velocity, float Spin, int Mode, bool Curve, int Charge);

/// <summary>Mesures d'une prise VR : avance du grip sur le contact, fenêtre accordée, attrape parfaite, balle adverse ou non, palier obtenu.</summary>
public readonly record struct CatchReading(int Hand, double GripLead, float Window, bool Perfect, bool Hostile, float BallSpeed, int Charge);

/// <summary>
/// Une main : attrape (grip) et lance. La vitesse du lancer vient du déplacement réel de la main
/// (moyenne sur les dernières frames), l'effet de la rotation du poignet.
/// À régler sur casque : c'est ici que se joue le plaisir du jeu.
/// </summary>
public partial class HandThrower : XRController3D
{
    const int HistorySize = 4;   // fenêtre courte : une moyenne trop longue mélange armé du bras et lâcher (lancers mous)

    /// <summary>Hurtbox du joueur (identité et état KO), fournie par la scène principale.</summary>
    public Hurtbox Hurtbox { get; set; } = null!;
    /// <summary>Ancre de paume (GripGlove sur la pose « grip ») : centre la balle tenue et l'attrape dans la paume plutôt qu'à la pointe de la manette.</summary>
    public Node3D? PalmNode { get; set; }
    Node3D HoldAnchor => PalmNode != null && IsInstanceValid(PalmNode) ? PalmNode : this;

    /// <summary>
    /// Vibration de la manette (OpenXR : action « haptic » de l'action map), à la force choisie par l'opérateur EVA et par le joueur (GameSettings.Haptics, 0 coupe tout).
    /// Alerte de sécurité (bord de zone) : jamais sous <see cref="UI.EvaSettings.SafetyFloor"/>, même vibrations coupées.
    /// </summary>
    public void Pulse(float amplitude, float seconds, bool safety = false)
    {
        float scale = UI.EvaSettings.Haptics * UI.GameSettings.Haptics;
        if (safety) scale = Mathf.Max(scale, UI.EvaSettings.SafetyFloor);
        float a = Mathf.Clamp(amplitude, 0f, 1f) * scale;
        if (a > 0f) TriggerHapticPulse("haptic", 0f, a, seconds, 0f);
    }

    public Ball? HeldBall => held != null && IsInstanceValid(held) ? held : null;
    int HandIndex => Tracker == "left_hand" ? 0 : 1;
    double ignoreHeldUntil;
    double catchRequestedAt = -10;
    Ball? held;
    double lastGripPressTime = -10, lastGripAttemptTime = -10;
    double seenLockUntil = double.NegativeInfinity;
    bool gripDown;

    readonly Vector3[] posHistory = new Vector3[HistorySize];
    readonly double[] timeHistory = new double[HistorySize];
    readonly float[] yawHistory = new float[HistorySize];
    int historyCount;

    /// <summary>Lancer parti de cette main (bac à sable des contrôles : affichage des mesures).</summary>
    public event System.Action<ThrowReading>? Thrown;
    /// <summary>Prise faite par cette main.</summary>
    public event System.Action<CatchReading>? Caught;
    /// <summary>Parade de la paume réussie par cette main.</summary>
    public event System.Action? Parried;
    /// <summary>Appui du grip refusé : blocage après une attrape ratée en cours.</summary>
    public event System.Action? GripRefused;
    /// <summary>Attrape ratée : le blocage commence (signalé par chaque main).</summary>
    public event System.Action? MissLocked;

    /// <summary>Grip tenu (main fermée).</summary>
    public bool GripDown => gripDown;
    /// <summary>Instant (s, horloge Time.GetTicksMsec) du dernier appui du grip accepté.</summary>
    public double LastGripPressTime => lastGripPressTime;
    /// <summary>Instant (s, même horloge) du dernier appui, accepté ou refusé par le blocage après une attrape ratée.</summary>
    public double LastGripAttemptTime => lastGripAttemptTime;

    /// <summary>
    /// Essai maison (pièce de quelques mètres, terrain de 15 m) : la gâchette prend aussi la balle comme le grip, une balle lente
    /// se ramasse main fermée sans viser le bon instant, et une balle lente hors de portée se tire jusqu'à la main en la visant
    /// (rayon visible) puis en appuyant. Les tirs adverses gardent la fenêtre d'attrape normale.
    /// </summary>
    public static bool HomeAssist { get; set; }
    /// <summary>Distance minimale (m) d'une balle tirée au rayon : juste au-delà de la prise au contact (Assist.CatchRadius, 0,3 m), pas de zone morte entre les deux.</summary>
    const float PullMinDistance = 0.35f;
    const float PullRange = 15f, PullConeDegrees = 14f, PullSeconds = 0.3f, SlowBall = 3.5f;

    readonly System.Collections.Generic.HashSet<string> grabButtons = new();
    Ball? pulling, aimed;
    Vector3 pullFrom;
    double pullTime;
    MeshInstance3D? beam;

    /// <summary>Balle lente visée pour être tirée jusqu'à la main (essai maison, bac à sable), ou null.</summary>
    public Ball? Aimed => aimed != null && IsInstanceValid(aimed) ? aimed : null;
    /// <summary>Balle en train de venir à la main.</summary>
    public bool Pulling => pulling != null;

    /// <summary>Gâchette qui ne prend pas (prise facile) tant que ce test est vrai : par exemple quand la main vise un menu (bac à sable).</summary>
    public System.Func<bool>? TriggerGrabBlocked { get; set; }

    bool IsGrabButton(string name) => name == "grip_click" || (HomeAssist && name == "trigger_click" && TriggerGrabBlocked?.Invoke() != true);

    public override void _Ready()
    {
        ButtonPressed += OnButtonPressed;
        ButtonReleased += OnButtonReleased;
    }

    /// <summary>Essai sans casque (bac à sable, <c>--bac-a-sable-test</c>) : même chemin qu'un bouton de la manette.</summary>
    public void SimButton(string name, bool pressed) { if (pressed) OnButtonPressed(name); else OnButtonReleased(name); }

    void OnButtonPressed(string name)
    {
        if (!IsGrabButton(name) || Hurtbox.Eliminated) return;
        bool first = grabButtons.Count == 0;
        grabButtons.Add(name);
        if (!first) return;   // grip et gâchette ensemble : un seul appui
        gripDown = true;
        double now = Time.GetTicksMsec() / 1000.0;
        lastGripAttemptTime = now;
        // Blocage après une attrape ratée (tenu par le joueur, pour les deux mains) : l'appui ne compte pas, la main reste fermée sans prendre.
        // Essai maison : la fenêtre d'attrape est doublée, le blocage « attrape ratée » attend donc d'autant.
        if (!KcRules.PressGrip(Hurtbox, HoldAnchor.GlobalPosition, now, HomeAssist ? Assist.CatchWindow(0, true) : 0)) { Pulse(0.15f, 0.05f); GripRefused?.Invoke(); return; }
        lastGripPressTime = now;
        if (BallActions.IsClient) BallActions.Net!.RequestGrip(HandIndex);   // l'hôte tient le même blocage en miroir
        // La balle sous la main passe avant la balle visée au loin : on ne tire pas si une balle prenable est déjà à portée de prise.
        else if (HomeAssist && aimed != null && CanCatch && IsInstanceValid(aimed) && !aimed.IsHeld && !BallWithinReach()) StartPull(aimed);
    }

    void OnButtonReleased(string name)
    {
        if (!grabButtons.Remove(name) || grabButtons.Count > 0) return;
        gripDown = false;
        if (pulling != null) return;   // un simple clic suffit : la balle tirée finit sa course et reste en main
        if (held == null && !(BallActions.IsClient && Hurtbox.HeldHand == HandIndex)) return;
        // Essai maison : relâcher sans bouger la main garde la balle (prise « collante ») ; seul un vrai geste la lance.
        if (HomeAssist && held != null && EstimateHandMotion().velocity.Length() < StickySpeed)
        {
            GD.Print("[VR] Balle gardée en main (relâché sans geste de lancer)");
            return;
        }
        ThrowHeld();
    }

    /// <summary>Vitesse de main (m/s) sous laquelle relâcher ne lance pas, en essai maison.</summary>
    const float StickySpeed = 1.2f;

    /// <summary>Balle lente visée par la manette (cône de PullConeDegrees), la plus proche de l'axe ; null si aucune.</summary>
    Ball? FindAimed()
    {
        if (!HomeAssist || BallActions.IsClient || !CanCatch || pulling != null) return null;
        var from = GlobalPosition;
        var dir = -GlobalBasis.Z.Normalized();
        Ball? best = null;
        float bestAngle = Mathf.DegToRad(PullConeDegrees);
        foreach (var n in GetTree().GetNodesInGroup("balls"))
        {
            if (n is not Ball ball || !Catchable(ball) || ball.LinearVelocity.Length() > SlowBall) continue;
            var to = ball.GlobalPosition - from;
            float dist = to.Length();
            if (dist < PullMinDistance || dist > PullRange) continue;
            float angle = dir.AngleTo(to);
            if (angle < bestAngle) { bestAngle = angle; best = ball; }
        }
        return best;
    }

    /// <summary>Une balle prenable est déjà à portée de prise de la paume : le contact passe avant le tirage à distance.</summary>
    bool BallWithinReach()
    {
        var hand = HoldAnchor.GlobalPosition;
        foreach (var n in GetTree().GetNodesInGroup("balls"))
            if (n is Ball ball && Catchable(ball) && ball.GlobalPosition.DistanceTo(hand) <= Assist.CatchRadius) return true;
        return false;
    }

    void StartPull(Ball ball)
    {
        pulling = ball;
        pullFrom = ball.GlobalPosition;
        pullTime = 0;
        ball.LinearVelocity = Vector3.Zero;
        ball.Freeze = true;
        ball.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
        Pulse(0.3f, 0.08f);
        GD.Print($"[VR] Balle tirée vers la main ({pullFrom.DistanceTo(GlobalPosition):0.0} m)");
    }

    void CancelPull()
    {
        if (pulling != null && IsInstanceValid(pulling) && !pulling.IsHeld) { pulling.Freeze = false; pulling.LinearVelocity = Vector3.Zero; }
        pulling = null;
    }

    /// <summary>La balle tirée vole jusqu'à la paume en PullSeconds, puis elle est prise.</summary>
    void UpdatePull(double delta)
    {
        if (pulling == null) return;
        if (!IsInstanceValid(pulling) || pulling.IsHeld || Hurtbox.Eliminated || !CanCatch) { CancelPull(); return; }
        pullTime += delta;
        float t = Mathf.Clamp((float)(pullTime / PullSeconds), 0f, 1f);
        pulling.GlobalPosition = pullFrom.Lerp(HoldAnchor.GlobalPosition, 1f - (1f - t) * (1f - t));
        if (t < 1f) return;
        var ball = pulling;
        pulling = null;
        ball.Freeze = false;
        Catch(ball);
        Pulse(0.5f, 0.06f);
    }

    /// <summary>Rayon de la manette vers la balle visée : montre qu'un appui la fera venir.</summary>
    void UpdateBeam()
    {
        if (!HomeAssist)
        {
            // Prise facile coupée en cours de route (bac à sable) : plus de balle visée ni de rayon figé.
            aimed = null;
            if (beam != null) beam.Visible = false;
            return;
        }
        aimed = FindAimed();
        if (beam == null)
        {
            beam = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.006f, Height = 1f, RadialSegments = 6, Rings = 1 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 1f, 0.6f, 0.6f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                TopLevel = true,
                Visible = false,
            };
            AddChild(beam);
        }
        if (aimed == null) { beam.Visible = false; return; }
        var a = GlobalPosition;
        var b = aimed.GlobalPosition;
        var len = a.DistanceTo(b);
        var up = (b - a) / Mathf.Max(len, 0.001f);
        var side = Mathf.Abs(up.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        var x = up.Cross(side).Normalized();
        var z = x.Cross(up);
        beam.GlobalTransform = new Transform3D(new Basis(x, up * len, z), (a + b) / 2f);
        beam.Visible = true;
    }

    /// <summary>Une seule balle par joueur, et pas de prise tant que l'hôte n'a pas confirmé la précédente.</summary>
    bool CanCatch => held == null && Hurtbox.HeldHand < 0 && !Hurtbox.Eliminated && !Hurtbox.CatchLock.Locked(Time.GetTicksMsec() / 1000.0);

    /// <summary>Une passe adverse s'intercepte par n'importe quelle attrape (décision n° 3, réglable : interceptPasses).</summary>
    bool Catchable(Ball ball) => !ball.IsHeld && !ball.HasExploded && KcRules.CanTake(ball.IsPass, ball.OwnerTeam, Hurtbox.Team);

    static bool Hostile(Ball ball, int team) => ball.OwnerTeam >= 0 && ball.OwnerTeam != team;

    /// <summary>
    /// Prise par balayage : la fenêtre de grip (pressé il y a moins de GripWindowSeconds, main encore fermée) ouvre la main ; une balle dont
    /// le trajet du tick passe dans le volume de prise (ou dans l'aimant si elle s'approche) est attrapée. Une main fermée en permanence n'attrape rien.
    /// Une balle adverse à palier demande un appui plus tardif : sa fenêtre se resserre (Assist.CatchWindow, 0,35 → 0,25 s au palier 3).
    /// </summary>
    void TryCatchSweep(double now, double delta)
    {
        TryParry(now, delta);
        if (!gripDown || !CanCatch || pulling != null) return;
        // Essai maison : une balle lente se ramasse main fermée, sans fenêtre d'appui (on la saisit au sol comme un vrai ballon).
        if (!HomeAssist && !Assist.GripValid(now, lastGripPressTime)) return;
        var hand = HoldAnchor.GlobalPosition;
        foreach (var n in GetTree().GetNodesInGroup("balls"))
        {
            if (n is not Ball ball || !Catchable(ball)) continue;
            bool easy = HomeAssist && ball.LinearVelocity.Length() <= SlowBall;
            // Essai maison : fenêtre d'attrape doublée pour les tirs adverses (on apprend le geste).
            float window = Assist.CatchWindow(ball.Charge, Hostile(ball, Hurtbox.Team)) * (HomeAssist ? 2f : 1f);
            if (!easy && !Assist.GripValid(now, lastGripPressTime, window)) continue;
            var now3 = ball.GlobalPosition;
            if (!Assist.Contact(now3 - ball.LinearVelocity * (float)delta, now3, hand)) continue;
            Catch(ball);
            return;
        }
    }

    double nextParry;

    /// <summary>Main en garde de parade : entre 0,55 m sous la tête et 0,1 m au-dessus, à 0,25..0,8 m de la tête.</summary>
    public static bool ParryStance(Vector3 head, Vector3 hand)
    {
        if (hand.Y < head.Y - ParryBelowHead || hand.Y > head.Y + ParryAboveHead) return false;
        float d = head.DistanceTo(hand);
        return d >= ParryMinReach && d <= ParryMaxReach;
    }
    public const float ParryBelowHead = 0.55f, ParryAboveHead = 0.1f, ParryMinReach = 0.25f, ParryMaxReach = 0.8f;
    /// <summary>Délai (s) entre deux parades d'une même main.</summary>
    public const double ParryCooldown = 1.5;

    /// <summary>La main peut parer maintenant : ouverte, vide, en garde et hors délai entre deux parades.</summary>
    public bool ParryReady => !gripDown && held == null && Hurtbox.HeldHand < 0 && !Hurtbox.Eliminated && Time.GetTicksMsec() / 1000.0 >= nextParry
        && Hurtbox.Head != null && ParryStance(Hurtbox.Head.GlobalPosition, HoldAnchor.GlobalPosition);

    /// <summary>
    /// Parade de la paume (palier 0 seulement) : main ouverte, vide, levée devant la poitrine, une balle chargée de rien qui arrive à moins de 0,3 m est déviée.
    /// Une seule parade par seconde et demie et par main : pas de bouclier permanent. La normale de déviation est l'axe main vers balle
    /// (l'axe de la paume dépend du modèle de manette, à confirmer au casque).
    /// </summary>
    void TryParry(double now, double delta)
    {
        if (gripDown || held != null || Hurtbox.HeldHand >= 0 || Hurtbox.Eliminated || now < nextParry) return;
        var head = Hurtbox.Head;
        var hand = HoldAnchor.GlobalPosition;
        if (head == null || !ParryStance(head.GlobalPosition, hand)) return;
        foreach (var n in GetTree().GetNodesInGroup("balls"))
        {
            if (n is not Ball ball || ball.IsHeld || ball.HasExploded || ball.Charge > 0 || ball.IsPass || ball.OwnerTeam < 0 || ball.OwnerTeam == Hurtbox.Team) continue;
            var pos = ball.GlobalPosition;
            if (ball.LinearVelocity.Length() < Ball.HitMinSpeed || !Assist.Contact(pos - ball.LinearVelocity * (float)delta, pos, hand)) continue;
            nextParry = now + ParryCooldown;
            BallActions.Parry(ball, HandIndex, (pos - hand).Normalized());
            Pulse(0.8f, 0.1f);
            Parried?.Invoke();
            Audio.Sfx.Play(this, Audio.SfxKind.Parry, pos);   // la parade était muette
            return;
        }
    }

    void Catch(Ball ball)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        bool perfect = now - lastGripPressTime <= Assist.PerfectWindowSeconds && Hostile(ball, Hurtbox.Team)
            && (ball.ThrowMode == 0 || (ball.IsPass && KcRules.PerfectOnPass)) && Assist.PerfectAllowed(ball.LinearVelocity.Length(), ball.SpeedCap);
        bool hostile = Hostile(ball, Hurtbox.Team);
        float speed = ball.LinearVelocity.Length();
        float window = Assist.CatchWindow(ball.Charge, hostile) * (HomeAssist ? 2f : 1f);   // fenêtre réellement accordée (doublée en essai maison)
        if (!BallActions.IsClient) held = ball;
        Hurtbox.HeldHand = HandIndex;
        Hurtbox.CatchLock.Caught();
        catchRequestedAt = now;
        BallActions.Catch(ball, HoldAnchor, HandIndex, Hurtbox.PlayerId, Hurtbox.Team, perfect);
        if (perfect) GD.Print("[VR] Attrape parfaite demandée");
        Caught?.Invoke(new CatchReading(HandIndex, now - lastGripPressTime, window, perfect, hostile, speed, ball.Charge));
    }

    /// <summary>Cloche : vitesse retenue au-dessus de LobMinSpeed, montée au-dessus de LobMinRise et pente montée/horizontale au-dessus de LobSlope (≈ 32°).</summary>
    public const float LobMinSpeed = 2.5f, LobSlope = 0.62f, LobMinRise = 3.5f;
    /// <summary>Effet : vitesse retenue au-dessus de CurveMinSpeed et rotation du poignet au-dessus de CurveMinSpin (rad/s).</summary>
    public const float CurveMinSpeed = 3.0f, CurveMinSpin = 2.2f;

    /// <summary>
    /// Décision du jeu pour un geste de main (vitesse m/s, rotation du poignet rad/s) : vitesse retenue (×SpeedMultiplier, plancher et plafond
    /// de la map), cloche si le lancer monte nettement, effet si le poignet tourne franchement. Utilisée par le lancer et par le bac à sable.
    /// </summary>
    public static (Vector3 velocity, float spin, int mode, bool curve) Classify(Vector3 handVelocity, float handSpin)
    {
        var vel = (handVelocity * Assist.SpeedMultiplier).LimitLength(Assist.VrRules ? Assist.MaxLaunchSpeedVR : Assist.MaxLaunchSpeedOther);
        float spin = handSpin;
        // Vrai lancer (mouvement net) : vitesse minimale de la map, pour qu'un geste mou parte quand même tendu (l'hôte replanifie, voir Assist.Plan).
        if (vel.Length() > 1.5f && vel.Length() < Assist.MinLaunchSpeed) vel = vel.Normalized() * Assist.MinLaunchSpeed;
        int mode = 0;
        bool curve = false;
        float flatSpeed = new Vector2(vel.X, vel.Z).Length();
        // Geste naturel de Cloche (Lob Shot) en VR : lancer nettement vers le haut (> 32°) pour passer par-dessus un muret.
        if (vel.Length() > LobMinSpeed && vel.Y > flatSpeed * LobSlope && vel.Y > LobMinRise)
        {
            mode = Ball.ModeLob;
            spin = 0f;
            vel = new Vector3(vel.X, Mathf.Max(vel.Y, 9.5f), vel.Z).LimitLength(22f);
        }
        // Geste naturel de Courbe (Curve Shot) en VR : coup de poignet franc (|spin| > 2.2 rad/s) pour contourner un pilier.
        else if (vel.Length() > CurveMinSpeed && Mathf.Abs(spin) > CurveMinSpin)
        {
            float dir = Mathf.Sign(spin);
            vel = vel.Rotated(Vector3.Up, -dir * Mathf.DegToRad(18f));
            spin = -dir * Mathf.Clamp(Mathf.Abs(spin) * 1.4f, 7.5f, 10.5f);
            curve = true;
        }
        return (vel, spin, mode, curve);
    }

    void ThrowHeld()
    {
        var (handVel, handSpin) = EstimateHandMotion();
        var (vel, spin, mode, curve) = Classify(handVel, handSpin);
        int charge = held != null && IsInstanceValid(held) ? held.Charge : 0;
        if (held != null && IsInstanceValid(held)) held.LocalHoldOverride = null;
        Thrown?.Invoke(new ThrowReading(HandIndex, handVel, handSpin, vel, spin, mode, curve, charge));
        if (held != null) BallActions.Throw(held, HandIndex, vel, spin, mode);
        else BallActions.Net!.RequestThrow(HandIndex, vel, spin, mode); // relâché avant la confirmation de la prise : l'hôte les traite dans l'ordre
        ignoreHeldUntil = Time.GetTicksMsec() / 1000.0 + 0.4;
        held = null;
        Hurtbox.HeldHand = -1;
    }

    public override void _PhysicsProcess(double delta)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (held != null && !IsInstanceValid(held)) held = null; // balle supprimée au changement de manche
        if (BallActions.IsClient)
        {
            // Client VR : la balle tenue suit immédiatement la paume locale (zéro latence visuelle dans le casque).
            if (Hurtbox.HeldHand == HandIndex)
            {
                var before = held;
                var mine = BallActions.FindHeld(GetTree(), Hurtbox.PlayerId);
                if (now >= ignoreHeldUntil && mine != null) held = mine;
                else if (now > catchRequestedAt + 0.3) { held = null; Hurtbox.HeldHand = -1; } // refusée ou perdue (KO, manche)
                if (before != held && before != null && IsInstanceValid(before)) before.LocalHoldOverride = null;
                if (held != null && IsInstanceValid(held)) held.LocalHoldOverride = HoldAnchor;
            }
            else if (held != null)
            {
                if (IsInstanceValid(held)) held.LocalHoldOverride = null;
                held = null;
            }
        }
        else if (held != null && Hurtbox.Eliminated)
        {
            held.Release(Vector3.Zero, 0f);
            held = null;
        }
        if (held == null && !BallActions.IsClient && Hurtbox.HeldHand == HandIndex) Hurtbox.HeldHand = -1;

        // Fenêtre écoulée sans prise après une vraie tentative : 0,6 s de blocage, vibration « raté » sur chaque main.
        Hurtbox.CatchLock.Update(now);
        if (Hurtbox.CatchLock.LockedUntil != seenLockUntil && Hurtbox.CatchLock.Locked(now))
        {
            seenLockUntil = Hurtbox.CatchLock.LockedUntil;
            Pulse(0.45f, 0.12f);
            MissLocked?.Invoke();
            if (HandIndex == 1) GD.Print($"[VR] Attrape ratée : blocage {KcRules.Def.VrMissedCatchLockSeconds:0.##} s");
        }

        UpdatePull(delta);
        TryCatchSweep(now, delta);
        UpdateBeam();

        // Historique glissant de la position / rotation de la main.
        for (int i = HistorySize - 1; i > 0; i--)
        {
            posHistory[i] = posHistory[i - 1];
            timeHistory[i] = timeHistory[i - 1];
            yawHistory[i] = yawHistory[i - 1];
        }
        posHistory[0] = GlobalPosition;
        timeHistory[0] = Time.GetTicksMsec() / 1000.0;
        yawHistory[0] = GlobalRotation.Y;
        historyCount = Mathf.Min(historyCount + 1, HistorySize);
    }

    (Vector3 velocity, float spin) EstimateHandMotion()
    {
        if (historyCount < 2) return (Vector3.Zero, 0f);
        int last = historyCount - 1;
        double dt = timeHistory[0] - timeHistory[last];
        if (dt <= 0.0001) return (Vector3.Zero, 0f);
        var vel = (posHistory[0] - posHistory[last]) / (float)dt;
        float spin = Mathf.AngleDifference(yawHistory[last], yawHistory[0]) / (float)dt;
        return (vel, spin);
    }
}
