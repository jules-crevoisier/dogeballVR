using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Pilote du joueur humain au casque : écrit la pose (tête, points de prise) et les boutons (hystérésis du prototype) dans le
/// <see cref="Player"/>, et lui transmet le lâcher détecté par <see cref="VrHand"/>. Ne décide d'aucune règle.
/// </summary>
public sealed class VrDriver : IPlayerDriver
{
    /// <summary>Recalage (lot Sécurité) : joueur, les deux gâchettes enfoncées, tête locale, regard local (repère tracking).</summary>
    public static Action<Player, bool, Vector3, Vector3>? CalibrationHook;
    /// <summary>Visée de la main droite pour le pointeur (lot 5b).</summary>
    public static Node3D? RightAim;
    public static bool RightTrigger;

    public readonly VrRig Rig;
    readonly bool[] trig = new bool[2];
    readonly (bool pending, Vector3 v, Vector3 spin)[] release = new (bool, Vector3, Vector3)[2];
    bool wired, wasPass;
    // Un bouton maintenu dans le menu ne doit pas neutraliser l'autre main.
    readonly bool[] blockGrip = new bool[2], blockTrigger = new bool[2];
    readonly bool[] allowedRelease = new bool[2];
    readonly float[] previousGrip = new float[2];
    bool resumed;
    Ball? owned;
    int side = -1;
    double obtained;
    bool triggerReady, gripped, heldByIndex;
    // Un tir réseau peut arriver avant son écho. Ne jamais tirer deux fois la même possession.
    Ball? sent;
    double sentAt;
    internal bool TriggerReady => triggerReady;

    void Shoot(Player p, Ball ball, Vector3 velocity, Vector3 spin, string cause)
    {
        if (RoomClient.Current != null && sent == ball && GameClock.Now - sentAt < .32) return;
        sent = ball;
        sentAt = GameClock.Now;
        graceBall = null;
        p.Release(p.HeldHand, velocity, spin);
        if (ball.State == BallState.Flying) ball.Curve(Rig.Controllers[1].GetVector2("primary").X);
        PlayTrace.Intent(p,cause);
    }
    Ball? graceBall;
    int graceHand;
    double graceEnd;
    Vector3 openedAt;
    internal bool PassPressed { get; private set; }

    internal static Vector3 FollowThrough(Vector3 initial, Vector3 movement, Vector3 measured, Vector3 gaze)
    {
        if (initial.LengthSquared() > .001f || movement.Dot(gaze) < .02f ||
            movement.LengthSquared() > .12f || measured.Length() > 9f || measured.Dot(gaze) < .78f) return initial;
        return measured * 1.7f;
    }
    readonly bool[] grips = new bool[2];
    readonly ArcadeTrigger arcade = new();

    public VrDriver(VrRig rig) { Rig = rig; }

    internal void Resume()
    {
        resumed = true;
        triggerReady = false;
        owned = sent = null;
        graceBall = null;
        foreach (var hand in Rig.Hands) hand.ResetMotion();
    }

    public void Drive(Player p, double delta)
    {
        if (!wired)
        {
            wired = true;
            for (int i = 0; i < 2; i++)
            {
                int h = i;
                Rig.Hands[i].Released += (side, v, spin) => release[h] = (true, v, spin);
                Rig.Hands[i].SetTeamColor(TeamColors.Of(p.Team));
            }
            RightAim = Rig.Controllers[1];
            GameEvents.DecorHandNear += OnDecorNear;
            localPlayer = p;
        }
        Rig.PlaceOrigin(p.FloorY);
        var t = Rig.Origin.Transform;
        var head = t * Rig.Camera.Transform;
        var hands = new Transform3D[2];
        double now = GameClock.Now;
        float dt = (float)delta;
        bool active = p.HandsActive;
        bool received = owned != p.HeldBall || side != (int)p.HeldHand;
        if (received)
        {
            owned = p.HeldBall;
            side = (int)p.HeldHand;
            obtained = now;
            triggerReady = gripped = heldByIndex = false;
            graceBall = sent = null;
        }
        for (int i = 0; i < 2; i++)
        {
            var hand = Rig.Hands[i];
            hand.Gaze = p.Gaze;
            bool holding = p.HeldBall != null && (int)p.HeldHand == i;
            if (holding && (received || !hand.Holding)) hand.ResetMotion();
            hand.Holding = holding;
            hand.SetGreyed(!active);
            hand.Tick(now, dt);
            var gt = hand.GlobalTransform;
            hands[i] = new Transform3D(gt.Basis, hand.HoldPoint);
            float tv = hand.TriggerValue;
            trig[i] = trig[i] ? tv > Tuning.C.Vr.GrabOff : tv >= Tuning.C.Vr.GrabOn;
            p.HandTracked[i] = hand.Tracked;
        }
        p.SetPose(head, hands[0], hands[1], delta);
        p.Compact = ShowcaseSettings.Compact && p.IsHuman;
        p.Arcade = Main.Salon && !p.Compact && p.IsHuman;
        var show = ShowcaseDirector.Instance;
        bool playing = active && (show == null || show.Menu == null &&
            (show.Tuto != null || show.Game.Match?.Phase is MatchPhase.Playing or MatchPhase.Overtime));
        for (int i = 0; i < 2; i++)
        {
            var hand = Rig.Hands[i];
            float value = hand.GripValue;
            if (!playing || resumed)
            {
                blockGrip[i] = hand.Closed;
                blockTrigger[i] = trig[i];
                allowedRelease[i] = false;
            }
            if (!trig[i]) blockTrigger[i] = false;
            bool newGrip = value >= Tuning.C.Vr.GrabOn && previousGrip[i] < Tuning.C.Vr.GrabOn;
            if (playing && !resumed && hand.Holding && release[i].pending && previousGrip[i] >= Tuning.C.Vr.GrabOn && hand.Tracked)
                allowedRelease[i] = true;
            previousGrip[i] = value;
            // Une poignée serrée à la mise en jeu peut être lancée dès le GO.
            if (playing && (newGrip || (hand.Holding && value >= Tuning.C.Vr.GrabOn)))
                blockGrip[i] = false;
            if (!hand.Closed) blockGrip[i] = false;
            if (playing && hand.Closed && !blockGrip[i] && hand.Tracked)
                allowedRelease[i] = true;
            grips[i] = p.Arcade ? hand.Tracked && (grips[i] ? value > Tuning.C.Vr.GrabOff : value >= Tuning.C.Vr.GrabOn)
                                : hand.Closed;
        }
        resumed = false;
        p.SetButtons(playing && !blockGrip[0] && grips[0], playing && !blockGrip[1] && grips[1],
            playing && !blockTrigger[0] && trig[0], playing && !blockTrigger[1] && trig[1]);
        bool a = Rig.Controllers[1].IsButtonPressed("ax_button");
        if (!a) PassPressed = false;
        bool aPass = a && (show?.Tuto == null || show.Tuto.Step == 6) && !MatchOverlay.BlockShortcuts;
        bool pass = Rig.Controllers[1].IsButtonPressed("primary_click") || aPass;
        bool passing = playing && pass && !wasPass && p.HeldBall != null;
        if (passing)
        {
            PassPressed = aPass;
            graceBall = null;
            if (RoomClient.Current != null) RoomClient.Current.Pass();
            else MatchOverlay.Message(p.PassToMate() ? "PASSE  ››" : "PARTENAIRE INDISPONIBLE", new Color("5effdf"));
        }
        wasPass = pass;
        arcade.Update(p, playing, p.Trigger[0], p.Trigger[1]);
        RightTrigger = trig[1];
        // En 2 m la balle peut être attribuée directement, sans front de prise (service, passe).
        // Une nouvelle pression d'index de la main porteuse offre alors un tir explicite.
        // On ignore le doigt déjà serré pendant le catch et les deux doigts fermés ensemble.
        if (p.HeldBall != null && Rig.Hands[side].GripValue >= Tuning.C.Vr.GrabOn) gripped = true;
        bool canClick = playing && p.Compact && p.HeldBall is { Kind: BallKind.Normal } &&
            p.HandTracked[side] && (show?.Tuto == null || show.Tuto.Step is 1 or 3);
        if (!canClick || passing) triggerReady = false;
        else if (Rig.Hands[side].TriggerValue <= Tuning.C.Vr.GrabOff && (!gripped || now-obtained >= .11))
            triggerReady = true;
        // Une réception peut être faite uniquement à l'index. Dans ce cas il n'y
        // aura pas de nouveau front de pression avant l'ouverture de la main.
        if (canClick && trig[side] && Rig.Hands[side].Closed && !blockTrigger[side])
            heldByIndex = true;
        bool click = triggerReady && p.Trigger[side];
        if (click)
        {
            triggerReady = false;
            Shoot(p, p.HeldBall!, p.Gaze * 10f, Vector3.Zero, "index");
        }
        // Un début d'ouverture peut précéder l'accélération. Seuls les rejets sans élan
        // disposent de quatre images de rattrapage, jamais les tirs déjà valides.
        if (graceBall != null)
        {
            int h = graceHand;
            var hand = Rig.Hands[h];
            if (!playing || !hand.Tracked || hand.Closed || p.HeldBall != graceBall || (int)p.HeldHand != h)
                graceBall = null;
            else
            {
                var v = FollowThrough(Vector3.Zero, hand.HoldPoint - openedAt, hand.HandVelocity, p.Gaze);
                if (v != Vector3.Zero || now >= graceEnd)
                {
                    Shoot(p, graceBall, v, Vector3.Zero, "fin-geste");
                    graceBall = null;
                }
            }
        }
        for (int i = 0; i < 2; i++)
        {
            if (!release[i].pending) continue;
            var r = release[i];
            release[i].pending = false;
            bool armedHand = allowedRelease[i];
            allowedRelease[i] = false;
            if (p.HeldBall != null && (int)p.HeldHand == i && (!playing || !armedHand))
                PlayTrace.Intent(p, !playing ? "inactif" : "reprise");
            if (!click && !passing && playing && armedHand && !p.Arcade && p.HeldBall is Ball ball)
            {
                if ((int)p.HeldHand != i) continue;
                if (RoomClient.Current == null && p.TryHandOff((HandSide)(1-i)))
                {
                    PlayTrace.Intent(p,"transfert");
                    continue;
                }
                // Une ouverture volontaire face à une cible en 2 m reste un tir même si le
                // pic de vitesse a été manqué. Sortir du verrou permet de poser la balle.
                bool weak = r.v == Vector3.Zero || (r.v.Length() < 1.8f && r.v.Dot(p.Gaze) < .45f);
                if (canClick && weak && (gripped || heldByIndex) && now-obtained >= .11 &&
                    (p.CounterTarget != null || p.LockTarget != null && !p.LockBlocked))
                {
                    Shoot(p, ball, p.Gaze * 9.5f, Vector3.Zero, "ouverture");
                    continue;
                }
                if (p.Compact && r.v == Vector3.Zero && Rig.Hands[i].Tracked && !p.Grip[1-i])
                {
                    openedAt = Rig.Hands[i].HoldPoint;
                    graceHand = i;
                    graceBall = ball;
                    graceEnd = now + .055;
                    continue;
                }
                Shoot(p, ball, r.v, r.spin, "geste");
            }
        }
        var hl = Rig.Camera.Transform;
        CalibrationHook?.Invoke(p, trig[0] && trig[1], hl.Origin, -hl.Basis.Z);
    }

    Player? localPlayer;

    void OnDecorNear(Player p, int hand)
    {
        if (p == localPlayer && hand >= 0 && hand < 2) Rig.Hands[hand].GlowNear(0.3f);
    }

    /// <summary>Débranche les événements (fin de partie).</summary>
    public void Dispose() => GameEvents.DecorHandNear -= OnDecorNear;
}


/// <summary>Une nouvelle pression est requise après le menu, une attrape ou une perte du suivi.</summary>
public sealed class ArcadeTrigger
{
    Ball? charging;
    int side;
    bool ready;

    public void Update(Player p, bool playing, bool left, bool right)
    {
        p.ArcadeCharging = false;
        if (!p.Arcade || !playing || !p.HandsActive || p.HeldBall == null ||
            !p.HandTracked[(int)p.HeldHand] || (left && right && p.HeldBall.Kind == BallKind.Bomb))
        {
            charging = null;
            ready = playing && !left && !right;
            return;
        }
        if (charging != null)
        {
            if (charging != p.HeldBall || !p.HandTracked[side])
            {
                charging = null;
                ready = false;
                return;
            }
            if (side == 0 ? left : right) { p.ArcadeCharging = true; return; }
            p.ArcadeRelease();
            charging = null;
        }
        if (ready && (left || right))
        {
            side = left ? 0 : 1;
            if (p.HandTracked[side])
            {
                charging = p.HeldBall;
                p.ArcadeCharging = true;
            }
        }
        ready = !left && !right;
    }
}
