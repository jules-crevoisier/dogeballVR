using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Les mécaniques de verticalité de la carte (GDD § 6), nœud enfant d'<see cref="Arena"/> : monte-charges, dessus de tour et passerelle
/// (niveau 2), tuyaux à joueur et terrasses (niveau 1), bouches à balle. Écrit <see cref="Player.Level"/>, <see cref="Player.FloorY"/>,
/// <see cref="Player.Position"/> (Terrace / Perched) et <see cref="Player.ArrivedViaLift"/> ; déclenche LevelChanged, FadeRequested,
/// LiftMoved (GameEvents) et RailWarning, LiftLocked, BallMouth (ArenaEvents).
/// Le sol réel ne bouge jamais : seul le sol virtuel (FloorY) change ; le pilote VR/bot s'en sert pour placer la tête.
/// FadeRequested(p, d) : fondu à 50 % ALLER-RETOUR : descente à 50 % en d s, le changement de niveau a lieu au sommet, retour en d s.
/// </summary>
public partial class VerticalSystem : Node
{
    enum Phase { Idle, Rising, Descending }

    sealed class LiftState
    {
        public MapLayout.LiftT Def = null!;
        public MapLayout.TowerT? Tower;
        public Phase Phase;
        public float Progress;
        public Player? Rider;
        public Player? Occupant;          // seul joueur sur le dessus de la tour (quel que soit le chemin)
        public double CooldownUntil;
        public float PlatformY;
        public bool LockedShown;
    }

    sealed class PipeState
    {
        public string Id = ""; public MapLayout.TerraceT Terrace = null!; public MapLayout.PipeT Def = null!;
        public double CooldownUntil;
    }

    sealed class MouthState { public string Id = ""; public MapLayout.MouthT Def = null!; public Vector3 Pos; }

    sealed class PState
    {
        public double CrouchSince = -1; public string? CrouchKey; public bool NeedStand;
        public double PerchSince, TerraceSince, RailSince = -1;
        public double FadeAt = -1; public int FadeLevel; public float FadeFloor; public MapLayout.TerraceT? FadeTerrace; public PipeState? FadePipe;
        public MapLayout.TerraceT? Terrace;
        public bool Blocked;
    }

    sealed class InPipe { public Ball Ball = null!; public MouthState Exit = null!; public double ExitAt; public float Speed; }

    Arena arena = null!;
    readonly List<LiftState> lifts = new();
    readonly List<PipeState> pipes = new();
    readonly List<MouthState> mouths = new();
    readonly Dictionary<Player, PState> states = new();
    readonly List<InPipe> inPipes = new();
    readonly Dictionary<Ball, Vector3> lastBallPos = new();
    readonly Dictionary<Ball, double> mouthGrace = new();

    public override void _Ready()
    {
        arena = GetParent<Arena>();
        var layout = arena.Layout;
        foreach (var l in layout.Lifts)
        {
            var ls = new LiftState { Def = l };
            foreach (var t in layout.Towers) if (t.Id == l.Tower) ls.Tower = t;
            lifts.Add(ls);
        }
        foreach (var t in layout.Terraces)
        {
            if (t.Pipe.Max[0] > t.Pipe.Min[0]) pipes.Add(new PipeState { Id = t.Pipe.Id, Terrace = t, Def = t.Pipe });
            if (!string.IsNullOrEmpty(t.BallMouth.Id))
                mouths.Add(new MouthState { Id = t.BallMouth.Id, Def = t.BallMouth, Pos = new Vector3(t.BallMouth.Pos[0], Tuning.C.Map.MouthHeight, t.BallMouth.Pos[1]) });
        }
    }

    // ------------------------------------------------------------------ lecture (HUD, bots, sécurité)

    /// <summary>Les tuyaux et les bouches à balle ne marchent qu'à partir de la manche des objets (ou sans match, en test).</summary>
    public static bool PipesActive => MatchDirector.Current == null || MatchDirector.Current.ItemsUnlocked;

    /// <summary>Niveau de position que le joueur occupe d'après son niveau : sol = InPlay, terrasse, perché.</summary>
    public static PositionState BasePosition(Player p) => p.Level >= 2 ? PositionState.Perched : p.Level == 1 ? PositionState.Terrace : PositionState.InPlay;

    /// <summary>Le joueur est en train de monter ou descendre en monte-charge (le test de colonne est suspendu).</summary>
    public bool IsRiding(Player p) { foreach (var l in lifts) if (l.Phase != Phase.Idle && l.Rider == p) return true; return false; }

    /// <summary>Le joueur est sur le dessus d'une tour occupée par un autre : il est « dans un décor » (hors jeu).</summary>
    public bool IsBlocked(Player p) => states.TryGetValue(p, out var s) && s.Blocked;

    /// <summary>Joueur qui occupe le dessus de la tour (null = libre).</summary>
    public Player? TowerOccupant(string towerId) { foreach (var l in lifts) if (l.Tower != null && l.Tower.Id == towerId) return l.Occupant; return null; }

    /// <summary>Vrai si le monte-charge est verrouillé (tour occupée, hors montée/descente en cours : cadenas gris hachuré).</summary>
    public bool IsLiftLocked(string liftId) { foreach (var l in lifts) if (l.Def.Id == liftId) return l.Occupant != null && l.Phase == Phase.Idle; return false; }

    /// <summary>Hauteur courante de la plateforme du monte-charge (m).</summary>
    public float PlatformHeight(string liftId) { foreach (var l in lifts) if (l.Def.Id == liftId) return l.PlatformY; return 0f; }

    // ------------------------------------------------------------------ boucle

    public override void _PhysicsProcess(double delta)
    {
        if (arena == null) return;
        if (arena.Gallery) { TickGates((float)delta);return; }
        float dt = (float)delta;
        double now = GameClock.Now;
        var players = new List<Player>(Player.All);
        players.Sort((a, b) => a.Id.CompareTo(b.Id));

        // Joueurs disparus (libérés) : on libère leurs verrous.
        foreach (var l in lifts)
        {
            if (l.Rider != null && !players.Contains(l.Rider)) { l.Rider = null; l.Phase = Phase.Idle; l.Progress = 0; }
            if (l.Occupant != null && !players.Contains(l.Occupant)) l.Occupant = null;
        }
        var gone = new List<Player>();
        foreach (var k in states.Keys) if (!players.Contains(k)) gone.Add(k);
        foreach (var k in gone) states.Remove(k);

        foreach (var p in players)
        {
            var st = S(p);
            if (p.Position is PositionState.Ghost or PositionState.TrackingLost) { if (p.Level != 0 || st.FadeAt >= 0 || IsRiding(p)) ResetToGround(p, st); continue; }
        }

        UpdateTowers(players);
        foreach (var l in lifts) MoveLift(l, dt, now);

        foreach (var p in players)
        {
            if (p.Position is PositionState.Ghost or PositionState.TrackingLost) continue;
            var st = S(p);
            if (st.FadeAt >= 0) { if (now + 1e-6 >= st.FadeAt) CompleteFade(p, st, now); continue; }
            if (IsRiding(p) || (p.IsHuman && Main.Salon && Main.VrActive)) continue;
            switch (p.Level)
            {
                case 0: TickGround(p, st, now); break;
                case 1: TickTerrace(p, st, now); break;
                default: TickPerched(p, st, now); break;
            }
        }

        AnimateLifts(dt);
        TickMouths(now);
    }

    PState S(Player p) { if (!states.TryGetValue(p, out var s)) states[p] = s = new PState(); return s; }

    int LevelOf(float y)
    {
        var lv = arena.Layout.Levels; int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < lv.Length; i++) { float d = Mathf.Abs(lv[i] - y); if (d < bd) { bd = d; best = i; } }
        return best;
    }

    static Vector3 HeadXZ(Player p) => new(p.Head.Origin.X, 0, p.Head.Origin.Z);

    // ------------------------------------------------------------------ changement de niveau

    void SetLevel(Player p, PState st, int level, float floorY, double now)
    {
        int old = p.Level;
        p.Level = level; p.FloorY = floorY;
        if (level != 2) p.ArrivedViaLift = null;
        if (level == 2 && old != 2) st.PerchSince = now;
        if (level == 1 && old != 1) st.TerraceSince = now;
        if (level != 1) st.Terrace = null;
        if (p.Position is PositionState.InPlay or PositionState.Terrace or PositionState.Perched) p.Position = BasePosition(p);
        st.CrouchSince = -1; st.CrouchKey = null;
        GameEvents.RaiseLevelChanged(p, level);
    }

    void BeginFade(Player p, PState st, int level, float floorY, MapLayout.TerraceT? terrace = null, PipeState? pipe = null)
    {
        if (st.FadeAt >= 0) return;
        float ft = Tuning.C.Vertical.FadeTime;
        st.FadeAt = GameClock.Now + ft; st.FadeLevel = level; st.FadeFloor = floorY; st.FadeTerrace = terrace; st.FadePipe = pipe;
        if (st.RailSince >= 0) { st.RailSince = -1; ArenaEvents.RaiseRailWarning(p, false); }
        GameEvents.RaiseFadeRequested(p, ft);
    }

    void CompleteFade(Player p, PState st, double now)
    {
        st.FadeAt = -1;
        var pipe = st.FadePipe; var terrace = st.FadeTerrace;
        st.FadePipe = null; st.FadeTerrace = null;
        SetLevel(p, st, st.FadeLevel, st.FadeFloor, now);
        if (st.FadeLevel == 1) st.Terrace = terrace;
        if (pipe != null) { pipe.CooldownUntil = now + Tuning.C.Vertical.PipeCooldown; st.NeedStand = true; }
    }

    void ResetToGround(Player p, PState st)
    {
        foreach (var l in lifts)
            if (l.Rider == p) { l.Rider = null; l.Phase = Phase.Idle; l.Progress = 0; }
        if (st.RailSince >= 0) { st.RailSince = -1; ArenaEvents.RaiseRailWarning(p, false); }
        st.FadeAt = -1; st.FadePipe = null; st.FadeTerrace = null;
        if (p.Level != 0 || p.FloorY != 0f)
        {
            p.Level = 0; p.FloorY = 0f; p.ArrivedViaLift = null; st.Terrace = null;
            GameEvents.RaiseLevelChanged(p, 0);
        }
    }

    // ------------------------------------------------------------------ crouch

    /// <summary>Compte le temps d'accroupi dans une zone d'action ; vrai quand il atteint <paramref name="need"/>. Il faut s'être relevé après une arrivée.</summary>
    bool CrouchHold(Player p, PState st, string? key, float need, double now)
    {
        if (key == null || !p.IsCrouched)
        {
            if (!p.IsCrouched) st.NeedStand = false;     // il faut s'être relevé après une arrivée (sinon le couvercle redéclencherait)
            st.CrouchSince = -1; st.CrouchKey = null;
            return false;
        }
        if (st.NeedStand) { st.CrouchSince = -1; return false; }
        if (st.CrouchKey != key || st.CrouchSince < 0) { st.CrouchKey = key; st.CrouchSince = now; }
        return now - st.CrouchSince + 1e-6 >= need;
    }

    // ------------------------------------------------------------------ niveau 0 : sol

    void TickGround(Player p, PState st, double now)
    {
        if (p.Position == PositionState.OutOfZone) { st.CrouchSince = -1; return; }
        var head = HeadXZ(p);
        string? key = null; LiftState? lift = null; PipeState? pipe = null;
        foreach (var l in lifts) if (l.Def.ContainsXZ(head)) { key = "lift:" + l.Def.Id; lift = l; break; }
        if (key == null && PipesActive)
            foreach (var pp in pipes) if (pp.Def.ContainsXZ(head)) { key = "pipe:" + pp.Id; pipe = pp; break; }

        float need = lift != null ? Tuning.C.Vertical.LiftCrouchTime : Tuning.C.Vertical.PipeCrouchTime;
        // Verrous : la montée est impossible si la tour est occupée, le monte-charge en recharge ou déjà pris ; le tuyau si la sortie est occupée.
        if (lift != null && (lift.Occupant != null || lift.Phase != Phase.Idle || now < lift.CooldownUntil)) key = null;
        if (pipe != null && (now < pipe.CooldownUntil || SomeoneAbove(p, pipe))) key = null;

        if (!CrouchHold(p, st, key, need, now)) return;
        if (lift != null)
        {
            lift.Phase = Phase.Rising; lift.Progress = 0f; lift.Rider = p;
            if (lift.Tower != null) lift.Occupant = p;
            st.CrouchSince = -1; st.CrouchKey = null;
            GameEvents.RaiseLiftMoved(lift.Def.Id, true);
        }
        else if (pipe != null)
        {
            BeginFade(p, st, LevelOf(pipe.Terrace.Height), pipe.Terrace.Height, pipe.Terrace, pipe);
        }
    }

    bool SomeoneAbove(Player me, PipeState pipe)
    {
        foreach (var o in Player.All)
            if (o != me && o.Level == 1 && o.Position is not (PositionState.Ghost or PositionState.TrackingLost) && pipe.Def.ContainsXZ(HeadXZ(o), 0.3f)) return true;
        return false;
    }

    bool SomeoneBelow(Player me, PipeState pipe)
    {
        foreach (var o in Player.All)
            if (o != me && o.Level == 0 && o.Position is not (PositionState.Ghost or PositionState.TrackingLost) && pipe.Def.ContainsXZ(HeadXZ(o), 0.3f)) return true;
        return false;
    }

    // ------------------------------------------------------------------ niveau 1 : terrasse

    void TickTerrace(Player p, PState st, double now)
    {
        var head = HeadXZ(p);
        var t = st.Terrace;
        if (t == null) { foreach (var tt in arena.Layout.Terraces) if (tt.ContainsXZ(head)) { t = tt; break; } st.Terrace = t; }
        if (t == null) { BeginFade(p, st, 0, 0f); return; }

        // Bord franchi : 1 s d'avertissement, puis fondu et sol.
        RailCheck(p, st, t.ContainsXZ(head), now);
        if (st.FadeAt >= 0) return;
        if (now - st.TerraceSince >= Tuning.C.Vertical.TerraceMax) { BeginFade(p, st, 0, 0f); return; }

        // Tuyau par la bouche du haut (le couvercle fait partie de la terrasse).
        PipeState? pipe = null;
        foreach (var pp in pipes) if (pp.Terrace == t && pp.Def.ContainsXZ(head)) pipe = pp;
        string? key = pipe != null && PipesActive ? "pipe:" + pipe.Id : null;
        if (pipe != null && (now < pipe.CooldownUntil || SomeoneBelow(p, pipe))) key = null;
        if (CrouchHold(p, st, key, Tuning.C.Vertical.PipeCrouchTime, now))
            BeginFade(p, st, 0, 0f, null, pipe);
    }

    void RailCheck(Player p, PState st, bool inside, double now)
    {
        if (inside)
        {
            if (st.RailSince >= 0) { st.RailSince = -1; ArenaEvents.RaiseRailWarning(p, false); }
            return;
        }
        if (st.RailSince < 0) { st.RailSince = now; ArenaEvents.RaiseRailWarning(p, true); return; }
        if (now - st.RailSince + 1e-6 >= Tuning.C.Vertical.RailWarn) BeginFade(p, st, 0, 0f);
    }

    // ------------------------------------------------------------------ niveau 2 : tour et passerelle

    bool InTower(LiftState l, Vector3 head) => l.Tower != null && l.Tower.ContainsXZ(head);

    void UpdateTowers(List<Player> players)
    {
        foreach (var l in lifts)
        {
            if (l.Phase != Phase.Idle) continue;
            if (l.Occupant != null)
            {
                var o = l.Occupant; var h = HeadXZ(o);
                // Il garde la tour tant qu'il n'est pas passé sur la passerelle seule : dans le vide (garde-corps franchi, avertissement
                // d'1 s) il peut encore rentrer avant le fondu.
                bool onCatwalkOnly = !InTower(l, h) && !l.Def.ContainsXZ(h) && arena.Catwalk.Contains(h, arena.Catwalk.Width * 0.5f);
                bool still = o.Level == 2 && o.Position is not (PositionState.Ghost or PositionState.TrackingLost) && !onCatwalkOnly;
                if (!still) l.Occupant = null;
            }
            if (l.Occupant == null)
                foreach (var p in players)
                    if (p.Level == 2 && p.Position is not (PositionState.Ghost or PositionState.TrackingLost) && InTower(l, HeadXZ(p))) { l.Occupant = p; break; }
        }
        foreach (var p in players)
        {
            var st = S(p);
            st.Blocked = false;
            if (p.Level != 2 || p.Position is PositionState.Ghost or PositionState.TrackingLost) continue;
            var h = HeadXZ(p);
            foreach (var l in lifts) if (InTower(l, h) && l.Occupant != p) st.Blocked = true;
        }
    }

    /// <summary>Le dessus de tour, la plateforme du monte-charge (si c'est « ma » tour) ou la passerelle (prolongée sous les tours).</summary>
    bool Walkable2(Player p)
    {
        var h = HeadXZ(p);
        foreach (var l in lifts)
        {
            if (InTower(l, h)) return l.Occupant == p;           // sinon : bloqué (tour prise), ce n'est pas un garde-corps
            if (l.Occupant == p && l.Def.ContainsXZ(h)) return true;
        }
        return arena.Catwalk.Contains(h, arena.Catwalk.Width * 0.5f);
    }

    void TickPerched(Player p, PState st, double now)
    {
        var head = HeadXZ(p);
        if (!st.Blocked) RailCheck(p, st, Walkable2(p), now);
        if (st.FadeAt >= 0) return;
        if (now - st.PerchSince >= Tuning.C.Vertical.PerchMax) { BeginFade(p, st, 0, 0f); return; }

        // Redescente par le monte-charge : revenir dessus et s'accroupir.
        LiftState? lift = null;
        foreach (var l in lifts) if (l.Occupant == p && l.Def.ContainsXZ(head)) lift = l;
        string? key = lift != null ? "down:" + lift.Def.Id : null;
        if (CrouchHold(p, st, key, Tuning.C.Vertical.LiftCrouchTime, now) && lift != null)
        {
            lift.Phase = Phase.Descending; lift.Progress = 0f; lift.Rider = p;
            st.CrouchSince = -1; st.CrouchKey = null;
            GameEvents.RaiseLiftMoved(lift.Def.Id, false);
        }
    }

    void MoveLift(LiftState l, float dt, double now)
    {
        if (l.Phase == Phase.Idle || l.Rider == null) return;
        float travel = Mathf.Max(Tuning.C.Vertical.LiftTravel, 0.01f);
        l.Progress = Mathf.Min(1f, l.Progress + dt / travel);   // vitesse constante
        var p = l.Rider; var st = S(p);
        float top = l.Def.Top;
        if (l.Phase == Phase.Rising)
        {
            p.FloorY = top * l.Progress;
            if (l.Progress >= 1f)
            {
                SetLevel(p, st, LevelOf(top), top, now);
                p.ArrivedViaLift = l.Tower?.Id;
                st.NeedStand = true;
                l.Phase = Phase.Idle; l.Rider = null;
            }
        }
        else
        {
            p.FloorY = top * (1f - l.Progress);
            if (l.Progress >= 1f)
            {
                SetLevel(p, st, 0, 0f, now);
                l.Phase = Phase.Idle; l.Rider = null; l.Occupant = null;
                l.CooldownUntil = now + Tuning.C.Vertical.LiftCooldown;   // le monte-charge ne reprend personne avant 5 s
                st.NeedStand = true;
            }
        }
    }

    void AnimateLifts(float dt)
    {
        foreach (var l in lifts)
        {
            float top = l.Def.Top;
            if (l.Phase == Phase.Rising) l.PlatformY = top * l.Progress;
            else if (l.Phase == Phase.Descending) l.PlatformY = top * (1f - l.Progress);
            else
            {
                float target = l.Occupant != null ? top : 0f;
                float step = top / Mathf.Max(Tuning.C.Vertical.LiftTravel, 0.01f) * dt;
                l.PlatformY = Mathf.MoveToward(l.PlatformY, target, step);
            }
            var node = arena.LiftPlatform(l.Def.Id);
            if (node != null) node.Position = new Vector3(node.Position.X, l.PlatformY, node.Position.Z);
            bool locked = l.Occupant != null && l.Phase == Phase.Idle;
            if (locked != l.LockedShown)
            {
                l.LockedShown = locked;
                ArenaEvents.RaiseLiftLocked(l.Def.Id, locked);
                var lk = arena.LiftLock(l.Def.Id); if (lk != null) lk.Visible = locked;
            }
        }
    }

    // ------------------------------------------------------------------ bouches à balle

    void TickMouths(double now)
    {
        bool active = PipesActive && mouths.Count >= 2;
        float r = Tuning.C.Map.MouthRadius;
        // Nettoie les balles disparues
        for (int i = inPipes.Count - 1; i >= 0; i--)
            if (!IsInstanceValid(inPipes[i].Ball) || inPipes[i].Ball.State != BallState.InPipe) inPipes.RemoveAt(i);

        var balls = new List<Ball>(Ball.All);
        foreach (var b in balls)
        {
            if (b.State != BallState.Flying || b.Kind != BallKind.Normal) { lastBallPos.Remove(b); continue; }
            var pos = b.GlobalPosition;
            lastBallPos.TryGetValue(b, out var prev);
            if (!lastBallPos.ContainsKey(b)) prev = pos;
            lastBallPos[b] = pos;
            if (!active) continue;
            if (mouthGrace.TryGetValue(b, out var g) && now < g) continue;
            foreach (var m in mouths)
            {
                if (SegmentDistance(prev, pos, m.Pos) > r) continue;
                MouthState? exit = null;
                foreach (var o in mouths) if (o.Id == m.Def.LinkedTo) exit = o;
                if (exit == null) continue;
                b.State = BallState.InPipe;
                float speed = Mathf.Max(b.Velocity.Length(), Tuning.C.Throw.VMinLocked);
                b.Velocity = Vector3.Zero; b.Visible = false;
                inPipes.Add(new InPipe { Ball = b, Exit = exit, ExitAt = now + Tuning.C.Vertical.BallPipeDelay, Speed = speed });
                lastBallPos.Remove(b);
                ArenaEvents.RaiseBallMouth(m.Id, b, true);
                break;
            }
        }
        for (int i = inPipes.Count - 1; i >= 0; i--)
        {
            var e = inPipes[i];
            if (now + 1e-6 < e.ExitAt) continue;
            inPipes.RemoveAt(i);
            ExitBall(e, now);
        }
    }

    static float SegmentDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a; float l2 = ab.LengthSquared();
        float t = l2 < 1e-9f ? 0f : Mathf.Clamp((p - a).Dot(ab) / l2, 0f, 1f);
        return (a + ab * t - p).Length();
    }

    void ExitBall(InPipe e, double now)
    {
        var b = e.Ball;
        var fwd = new Vector3(-e.Exit.Pos.X, 0, -e.Exit.Pos.Z);          // « avant » de la sortie : vers le centre de la place
        fwd = fwd.LengthSquared() < 1e-6f ? Vector3.Right : fwd.Normalized();
        var spawn = e.Exit.Pos + fwd * Tuning.C.Map.MouthExitDistance;
        var dir = fwd;
        var target = b.Target;
        if (target != null && IsInstanceValid(target) && target.Touchable)
        {
            var aim = target.Torso + new Vector3(0, Tuning.C.Throw.AimAboveTorso, 0);
            if (arena.LineOfSight(spawn, target.Torso)) dir = (aim - spawn).Normalized();   // garde son verrou
            else b.Target = null;
        }
        else b.Target = null;
        b.GlobalPosition = spawn;
        b.Velocity = dir * e.Speed;
        b.State = BallState.Flying;
        b.IgnoreClashesUntil = now + .06; // laisser sortir les balles superposées à la bouche
        b.Visible = true;
        mouthGrace[b] = now + 0.5;
        ArenaEvents.RaiseBallMouth(e.Exit.Id, b, false);
    }
}
