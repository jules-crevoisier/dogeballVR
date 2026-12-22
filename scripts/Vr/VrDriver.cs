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
    readonly EyeHeight stature = new();
    readonly Transform3D[] hands = new Transform3D[2];
    // Une validation de menu et un tir partagent la gâchette. Sa première
    // ouverture après la fermeture d'une interface ne doit pas tirer.
    readonly bool[] blockGrab = new bool[2], blockEffect = new bool[2];
    readonly bool[] allowedRelease = new bool[2], effect = new bool[2];
    bool resumed;
    Ball? owned;
    int side = -1;
    double obtained;
    bool gripped;
    // Un tir réseau peut arriver avant son écho. Ne jamais tirer deux fois la même possession.
    Ball? sent;
    double sentAt;
    void Shoot(Player p, Ball ball, Vector3 velocity, Vector3 spin, string cause)
    {
        if (RoomClient.Current != null && sent == ball && GameClock.Now - sentAt < .32) return;
        sent = ball;
        sentAt = GameClock.Now;
        graceBall = null;
        p.Release(p.HeldHand, velocity, spin);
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
    readonly bool[] grabs = new bool[2];
    readonly ArcadeTrigger arcade = new();

    public VrDriver(VrRig rig) { Rig = rig; }

    internal void ResetAfterGate()
    {
        graceBall=null;
        release[0]=release[1]=default;
        foreach (var hand in Rig.Hands) hand.ResetMotion();
        Haptics.Sink?.Invoke(0,.27f,.071f);
    }

    internal void Resume()
    {
        resumed = true;
        localPlayer?.Turn.Cancel();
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
        if (p.IsHuman && ShowcaseDirector.Instance?.Menu==null) Rig.EnsurePlayHeight(p,(float)delta);
        Rig.PlaceOrigin(p.FloorY);
        var t = Rig.Origin.Transform;
        var head = t * Rig.Camera.Transform;
        // Mesurer au sol réel. Un décalage d'assise ne doit pas s'ajouter à
        // la stature envoyée lorsque le joueur se redresse.
        stature.Update(Rig.HeadLocal.Origin.Y,(float)delta);
        if (Rig.ReferenceHeight>0) p.StandingHeight=Rig.ReferenceHeight;
        if (Rig.TestHeightOffset==0 && stature.Calibrated &&
            (Rig.ReferenceHeight==0 || stature.Value>Rig.ReferenceHeight+.057f))
            p.StandingHeight=stature.Value;
        double now = GameClock.Now;
        float dt = (float)delta;
        bool active = p.HandsActive;
        bool received = owned != p.HeldBall || side != (int)p.HeldHand;
        if (received)
        {
            owned = p.HeldBall;
            side = (int)p.HeldHand;
            obtained = now;
            gripped = false;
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
            p.GripPressure[i] = hand.Tracked ? hand.GripValue : 0;
            p.IndexPressure[i] = hand.Tracked ? hand.TriggerValue : 0;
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
            bool held = hand.Closed;
            float pressure = hand.GripValue;
            effect[i] = effect[i] ? pressure > Tuning.C.Vr.GrabOff : pressure >= Tuning.C.Vr.GrabOn;
            if (!playing || resumed || !hand.Tracked)
            {
                blockGrab[i] = held;
                blockEffect[i] = effect[i];
                allowedRelease[i] = false;
            }
            if (!held) blockGrab[i] = false;
            if (!effect[i]) blockEffect[i] = false;
            // Une balle de service peut être prise pendant le décompte. Hors
            // service, attendre une pression distincte du clic dans le menu.
            if (playing && hand.Holding && held && !resumed && hand.Tracked)
            {
                blockGrab[i] = false;
                // L'index et le majeur ont pu rester serrés pendant un service,
                // un étourdissement ou une brève perte de suivi.
                blockEffect[0] = blockEffect[1] = false;
            }
            grabs[i] = playing && !blockGrab[i] && hand.Tracked && (p.Arcade ? trig[i] : held);
            if (grabs[i]) allowedRelease[i] = true;
        }
        resumed = false;
        p.SetButtons(grabs[0], grabs[1],
            playing && p.HandTracked[0] && !blockEffect[0] && effect[0],
            playing && p.HandTracked[1] && !blockEffect[1] && effect[1]);
        if (!playing || show?.Tuto != null && show.Tuto.Step!=7 || MatchOverlay.BlockShortcuts) p.Turn.Cancel();
        else if (p.Turn.UpdateGrip(p,now))
        {
            if (p.Turn.IsLob || p.Turn.Amount<0) Haptics.Sink?.Invoke(0,.27f,.055f);
            if (p.Turn.IsLob || p.Turn.Amount>0) Haptics.Sink?.Invoke(1,.27f,.055f);
            PlayTrace.Intent(p,p.Turn.IsLob ? "lob" : p.Turn.Amount>0?"arc-droit":"arc-gauche");
        }
        PlayTrace.AfterPose(p);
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
        arcade.Update(p, playing, p.Grab[0], p.Grab[1]);
        RightTrigger = trig[1];
        // Seule l'ouverture de l'index déclenche VrHand.Released.
        if (p.HeldBall!=null && p.Grab[side]) gripped=true;
        bool canAssist=playing && p.Compact && p.HeldBall is { Kind: BallKind.Normal } &&
            p.HandTracked[side] && (show?.Tuto==null || show.Tuto.Step is 1 or 3 or 7);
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
            if (!passing && playing && armedHand && !p.Arcade && p.HeldBall is Ball ball)
            {
                if ((int)p.HeldHand != i) continue;
                var receiving = (HandSide)(1-i);
                // Tester le transfert avant l'aide 2 m. Transformer une ouverture
                // immobile en tir à 9,5 m/s empêcherait le PC de la reconnaître.
                if (p.CanHandOff(receiving, r.v))
                {
                    if (RoomClient.Current != null)
                        Shoot(p, ball, r.v, r.spin, "transfert");
                    else if (p.TryHandOff(receiving, r.v))
                        PlayTrace.Intent(p, "transfert");
                    continue;
                }
                // Une ouverture volontaire face à une cible en 2 m reste un tir même si le
                // pic de vitesse a été manqué. Sortir du verrou permet de poser la balle.
                bool weak = r.v == Vector3.Zero || (r.v.Length() < 1.8f && r.v.Dot(p.Gaze) < .45f);
                if (canAssist && weak && gripped && now-obtained >= .11 &&
                    (p.Turn.Amount!=0 || p.CounterTarget != null || p.LockTarget != null && !p.LockBlocked))
                {
                    var aim = p.Turn.Amount!=0 ? p.Turn.Forward : p.Gaze;
                    Shoot(p, ball, aim * 9.5f, Vector3.Zero, "ouverture");
                    continue;
                }
                if (p.Compact && r.v == Vector3.Zero && Rig.Hands[i].Tracked && !p.Grab[1-i])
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
            if (charging != p.HeldBall || side!=(int)p.HeldHand || !p.HandTracked[side])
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
            side = (int)p.HeldHand;
            if (p.HandTracked[side] && (side==0 ? left : right))
            {
                charging = p.HeldBall;
                p.ArcadeCharging = true;
            }
        }
        ready = !left && !right;
    }
}
