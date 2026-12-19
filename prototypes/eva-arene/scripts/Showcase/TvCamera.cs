using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Plans de la réalisation automatique.</summary>
public enum TvShot { Wide, FollowBall, Thrower, Receiver, Catwalk }

/// <summary>
/// Caméra TV : réalisation automatique avec coupes franches (aucun travelling entre deux plans) : plan large en hauteur,
/// plan qui suit la balle chargée, gros plan sur le lanceur qui arme, coupe sur le receveur au « CONTRE ! », plongée depuis la passerelle.
/// Jamais à travers un décor : chaque position candidate est testée contre les volumes de la carte (MapQuery), sinon on passe au plan suivant.
/// Elle est la caméra active sans casque en mode Spectacle ; sinon elle reste disponible (<see cref="Camera"/>) pour le miroir PC.
/// Déterministe (graine Main.Seed), s'abonne à GameEvents.
/// </summary>
public partial class TvCamera : Node3D
{
    public Camera3D Camera { get; private set; } = null!;
    public TvShot Shot { get; private set; } = TvShot.Wide;
    public int Cuts { get; private set; }
    /// <summary>Joueur ou balle cadré (lecture : tests, HUD).</summary>
    public Player? Subject { get; private set; }

    readonly System.Random rng = new(Main.Seed * 31 + 7);
    double shotUntil, lockUntil;
    Ball? followBall;
    Player? subject2;
    Vector3 camPos, lookAt;
    int wideIdx;
    MapQuery? map;

    // Positions de plan large : au-dessus de la carte, à l'intérieur du décor de fond.
    static readonly Vector3[] WideSpots = { new(-3.2f, 5.4f, 5.0f), new(3.2f, 5.4f, -5.0f), new(0f, 6.2f, 5.2f), new(-0.5f, 5.6f, -5.2f) };

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "CameraTV", Fov = Tuning.C.Tv.Fov, Near = 0.1f, Far = 60f };
        AddChild(Camera);
        bool tvIsMain = Main.Mode == GameMode.Spectacle && !Main.VrActive || Main.Flags.Contains("tv");
        if (tvIsMain) Camera.Current = true;
        GameEvents.Caught += OnCaught;
        GameEvents.CounterReady += OnCounterReady;
        GameEvents.CounterHit += OnCounterHit;
        GameEvents.ChargeTier += OnChargeTier;
        GameEvents.BallThrown += OnThrown;
        GameEvents.Announce += OnAnnounce;
        GameEvents.Hit += OnHit;
        Cut(TvShot.Wide, null, GameClock.Now);
    }

    public override void _ExitTree()
    {
        GameEvents.Caught -= OnCaught; GameEvents.CounterReady -= OnCounterReady; GameEvents.CounterHit -= OnCounterHit;
        GameEvents.ChargeTier -= OnChargeTier; GameEvents.BallThrown -= OnThrown; GameEvents.Announce -= OnAnnounce; GameEvents.Hit -= OnHit;
    }

    MapQuery Map => map ??= BotDriver.Map;

    // ------------------------------------------------------------------ événements -> coupes
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { if (!pass) CutTo(TvShot.Receiver, p, Tuning.C.Tv.ReceiverHold, 2, from); }
    void OnCounterReady(Player p, Player thrower) => CutTo(TvShot.Receiver, p, Tuning.C.Tv.ReceiverHold, 3, thrower);
    void OnCounterHit(Player by, Player victim) => CutTo(TvShot.Receiver, victim, 1.5f, 3, by);
    void OnAnnounce(string key) { if (key == "contre" && Subject != null) lockUntil = 0; }
    void OnChargeTier(Player p, int tier) { if (tier >= 1 && GameClock.Now >= lockUntil) CutTo(TvShot.Thrower, p, 1.8f, 1, null); }
    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (tier >= 1 && !pass && GameClock.Now >= lockUntil) { followBall = b; CutTo(TvShot.FollowBall, by, 2.2f, 1, target); }
    }
    void OnHit(Player v, Player? by, Ball b, Vector3 at) { if (Shot == TvShot.FollowBall) shotUntil = GameClock.Now; }

    /// <summary>Coupe vers un plan ; priority : un plan de priorité plus basse ne coupe pas un plan verrouillé.</summary>
    void CutTo(TvShot s, Player? subject, float hold, int priority, Player? other)
    {
        double now = GameClock.Now;
        if (now < lockUntil && priority < curPriority) return;
        curPriority = priority;
        subject2 = other;
        Cut(s, subject, now);
        lockUntil = now + hold * 0.8;
        shotUntil = now + hold;
    }
    int curPriority;

    void Cut(TvShot s, Player? subject, double now)
    {
        Shot = s; Subject = subject; Cuts++;
        if (!PlaceShot(s, subject))
        {
            // Plan impossible (décor devant) : repli sur un plan large dégagé.
            Shot = TvShot.Wide; PlaceShot(TvShot.Wide, null);
        }
        shotUntil = now + Mathf.Lerp(Tuning.C.Tv.CutMin, Tuning.C.Tv.CutMax, (float)rng.NextDouble());
    }

    // ------------------------------------------------------------------ cadrage
    bool Clear(Vector3 pos, Vector3 target)
    {
        if (!Map.InBounds(pos.X, pos.Z, -1.5f)) return false;                          // reste dans le décor de fond
        foreach (var s in Map.Solids)
            if (pos.Y < s.Height + 0.15f && s.Contains(pos.X, pos.Z, Tuning.C.Tv.ClearRadius)) return false;   // jamais dans un volume
        return !Map.SegmentBlocked(pos, target);                                       // et rien entre l'objectif et le sujet
    }

    bool PlaceShot(TvShot s, Player? subject)
    {
        var focus = ActionCenter();
        switch (s)
        {
            case TvShot.Wide:
                for (int i = 0; i < WideSpots.Length; i++)
                {
                    var spot = WideSpots[(wideIdx + i) % WideSpots.Length];
                    if (Clear(spot, focus)) { wideIdx = (wideIdx + i + 1) % WideSpots.Length; Apply(spot, focus); return true; }
                }
                Apply(new Vector3(0, 7.0f, 0.2f), focus); return true;
            case TvShot.Catwalk:
            {
                var c = Map.Layout.Catwalk;
                var mid = new Vector3((c.From[0] + c.To[0]) * 0.5f, Tuning.C.Tv.CatwalkHeight, (c.From[1] + c.To[1]) * 0.5f);
                Apply(mid + new Vector3(0, 0, 0.6f), focus); return true;       // plongée depuis la passerelle
            }
            case TvShot.Thrower:
                if (subject == null) return false;
                foreach (float side in new[] { 1f, -1f })
                {
                    var right = new Basis(Vector3.Up, Mathf.Atan2(-subject.Gaze.X, -subject.Gaze.Z)).X;
                    var pos = subject.Head.Origin + right * (side * 0.9f) + subject.Gaze * 1.5f;
                    pos.Y = subject.Head.Origin.Y + 0.1f;
                    var look = subject.Head.Origin + new Vector3(0, -0.25f, 0) - subject.Gaze * 0.15f;
                    if (Clear(pos, look)) { Apply(pos, look); return true; }
                }
                return false;
            case TvShot.Receiver:
                if (subject == null) return false;
                {
                    var from = subject2 != null ? subject2.Head.Origin : focus;
                    var dir = (subject.Head.Origin - from); dir.Y = 0;
                    dir = dir.LengthSquared() < 0.01f ? Vector3.Right : dir.Normalized();
                    var side = new Vector3(-dir.Z, 0, dir.X);
                    foreach (float sg in new[] { 1f, -1f })
                    {
                        var pos = subject.Head.Origin + side * (sg * Tuning.C.Tv.CloseDistance) - dir * 0.6f + new Vector3(0, 0.3f, 0);
                        var look = subject.Head.Origin + new Vector3(0, -0.2f, 0) + dir * 0.4f;
                        if (Clear(pos, look)) { Apply(pos, look); return true; }
                    }
                }
                return false;
            case TvShot.FollowBall:
                if (followBall == null || !IsInstanceValid(followBall)) return false;
                {
                    var v = followBall.Velocity; v.Y = 0;
                    var dir = v.LengthSquared() < 0.1f ? Vector3.Right : v.Normalized();
                    var bp = followBall.GlobalPosition;
                    var pos = bp - dir * 2.4f + new Vector3(0, 0.9f, 0) + new Vector3(-dir.Z, 0, dir.X) * 0.7f;
                    var look = bp + dir * 3f;
                    if (Clear(pos, bp)) { Apply(pos, look); return true; }
                }
                return false;
        }
        return false;
    }

    void Apply(Vector3 pos, Vector3 look)
    {
        camPos = pos; lookAt = look;
        GlobalPosition = pos;
        Camera.LookAt(look, Vector3.Up);
    }

    /// <summary>Milieu de l'action : le barycentre des joueurs encore en jeu.</summary>
    Vector3 ActionCenter()
    {
        var sum = Vector3.Zero; int n = 0;
        foreach (var p in Player.All) if (p.GetParent() != null && IsAncestorOf(p) == false && !p.IsGhost && p.GetParent() == GetParent()) { sum += p.Torso; n++; }
        return n == 0 ? new Vector3(0, 1.0f, 0) : sum / n;
    }

    public override void _PhysicsProcess(double delta)
    {
        double now = GameClock.Now;
        // Suivi interne au plan (pas de travelling : la caméra reste, elle pivote seulement vers son sujet).
        if (Shot == TvShot.FollowBall && followBall != null && IsInstanceValid(followBall)) PlaceShot(TvShot.FollowBall, null);
        else if (Shot is TvShot.Wide or TvShot.Catwalk) lookAt = lookAt.Lerp(ActionCenter(), 1f - Mathf.Exp(-(float)delta * 3f));
        if (Shot is TvShot.Wide or TvShot.Catwalk) Camera.LookAt(lookAt, Vector3.Up);
        else if (Shot is TvShot.Thrower or TvShot.Receiver && Subject != null) Camera.LookAt(Subject.Head.Origin + new Vector3(0, -0.2f, 0), Vector3.Up);
        if (now < shotUntil) return;
        // Plan terminé : le suivant (alternance large / plongée, jamais deux fois le même).
        curPriority = 0;
        var next = Shot == TvShot.Wide ? TvShot.Catwalk : TvShot.Wide;
        if (Shot is TvShot.Thrower or TvShot.Receiver or TvShot.FollowBall) next = rng.NextDouble() < 0.5 ? TvShot.Wide : TvShot.Catwalk;
        Cut(next, null, now);
    }
}
