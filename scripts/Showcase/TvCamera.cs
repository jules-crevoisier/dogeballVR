using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Plans de la réalisation automatique.</summary>
public enum TvShot { Wide, FollowBall, Thrower, Receiver, Catwalk, Overview }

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
    int wideIdx, shotCount;
    MapQuery? map;

    // Positions de plan large : au-dessus de la carte, à l'intérieur du décor de fond.
    // Réalisation (visuel, pas règle de jeu) : champ serré 25-40°, plans tenus 3-6 s, marge contre les modèles.
    const float HoldMin = 3f, HoldMax = 6f, Margin = 1.0f, ForegroundClear = 3.2f;
    /// <summary>Champ des plans d'action (Tv.ActionFovMin/Max) : serré, façon retransmission.</summary>
    static float FovMin => Tuning.C.Tv.ActionFovMin;
    static float FovMax => Tuning.C.Tv.ActionFovMax;
    float fovBase = 52f, hiddenFor;
    double impactStart = -100, shakeStart = -100;
    Player? impactVictim;
    void SetFov(float f) { fovWanted = f; fovBase = f; Camera.Fov = f; }
    Vector3 focusNow;
    float fovWanted = 60f, occludedFor;
    double lastReframe;
    Player? primary;

    static readonly Vector3[] WideSpots = { new(-3.2f, 5.4f, 5.0f), new(3.2f, 5.4f, -5.0f), new(0f, 6.2f, 5.2f), new(-0.5f, 5.6f, -5.2f) };

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "CameraTV", Fov = Tuning.C.Tv.Fov, Near = 0.1f, Far = 60f };
        AddChild(Camera);
        bool tvIsMain = Main.Mode == GameMode.Spectacle && !Main.VrActive || Main.Flags.Contains("tv");
        if (tvIsMain && !HeadsetCam.Wanted) { Camera.Current = true; if (!RoomHost.Wanted) AddChild(new TvScoreOverlay { Name = "BandeauScore" }); }
        GameEvents.Caught += OnCaught;
        GameEvents.CounterReady += OnCounterReady;
        GameEvents.CounterHit += OnCounterHit;
        GameEvents.ChargeTier += OnChargeTier;
        GameEvents.BallThrown += OnThrown;
        GameEvents.Announce += OnAnnounce;
        GameEvents.Hit += OnHit;
        GameEvents.KnockedOut += OnKnockedOut;
        Camera.Fov = fovWanted;
        fovBase = fovWanted;
        Cut(TvShot.Wide, null, GameClock.Now);
    }

    public override void _ExitTree()
    {
        GameEvents.Caught -= OnCaught; GameEvents.CounterReady -= OnCounterReady; GameEvents.CounterHit -= OnCounterHit;
        GameEvents.ChargeTier -= OnChargeTier; GameEvents.BallThrown -= OnThrown; GameEvents.Announce -= OnAnnounce; GameEvents.Hit -= OnHit; GameEvents.KnockedOut -= OnKnockedOut;
    }

    MapQuery Map => map ??= BotDriver.Map;

    // ------------------------------------------------------------------ événements -> coupes
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { if (!pass) CutTo(TvShot.Receiver, p, Tuning.C.Tv.ReceiverHold, 2, from); if (perfect) Impact(p, false); }
    void OnCounterReady(Player p, Player thrower) => CutTo(TvShot.Receiver, p, Tuning.C.Tv.ReceiverHold, 3, thrower);
    void OnCounterHit(Player by, Player victim) { CutTo(TvShot.Receiver, victim, 1.5f, 3, by); Impact(victim, false); }
    void OnAnnounce(string key) { if (key == "contre" && Subject != null) lockUntil = 0; }
    void OnChargeTier(Player p, int tier) { if (tier >= 1 && GameClock.Now >= lockUntil) CutTo(TvShot.Thrower, p, 1.8f, 1, null); }
    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (tier >= 1 && !pass && GameClock.Now >= lockUntil) { followBall = b; CutTo(TvShot.FollowBall, by, 2.2f, 1, target); }
    }
    void OnHit(Player v, Player? by, Ball b, Vector3 at) { if (Shot == TvShot.FollowBall) shotUntil = Math.Max(GameClock.Now, lastCutAt + Tuning.C.Tv.MinShot); Impact(v, false); }
    void OnKnockedOut(Player victim, Player? by) { CutTo(TvShot.Receiver, victim, 2.5f, 3, by); Impact(victim, true); }

    /// <summary>Zoom d'impact (caméra seule) sur la victime ; KO : secousse en plus.</summary>
    void Impact(Player victim, bool ko) { impactStart = GameClock.Now; impactVictim = victim; if (ko) shakeStart = impactStart; }

    /// <summary>Intensité du zoom d'impact à l'instant donné : 0 → 1 en Tv.ImpactIn, retour à 0 en Tv.ImpactOut.</summary>
    public float ImpactAmount(double now)
    {
        if (impactVictim == null) return 0f;
        var t = Tuning.C.Tv; float x = (float)(now - impactStart);
        if (x < 0f) return 0f;
        if (x < t.ImpactIn) return x / Mathf.Max(0.001f, t.ImpactIn);
        x -= t.ImpactIn;
        return x < t.ImpactOut ? 1f - x / Mathf.Max(0.001f, t.ImpactOut) : 0f;
    }

    /// <summary>Dernière coupe (temps de règle) : aucun plan ne dure moins de Tv.MinShot, sauf perte de vue du sujet.</summary>
    double lastCutAt = -100;
    /// <summary>Point principal cadré (lecture : tests).</summary>
    public Vector3? FocusPoint => keysBuf.Count > 0 ? keysBuf[0] : null;

    /// <summary>Coupe vers un plan ; priority : un plan de priorité plus basse ne coupe pas un plan verrouillé.</summary>
    void CutTo(TvShot s, Player? subject, float hold, int priority, Player? other)
    {
        double now = GameClock.Now;
        if (now - lastCutAt < Tuning.C.Tv.MinShot) return;
        if (now < lockUntil && priority < curPriority) return;
        curPriority = priority;
        subject2 = other;
        Cut(s, subject, now);
        hold = Mathf.Max(hold, HoldMin);
        lockUntil = now + hold * 0.8;
        shotUntil = now + hold;
    }
    int curPriority;

    void Cut(TvShot s, Player? subject, double now)
    {
        Shot = s; Subject = subject; Cuts++; lastCutAt = now;
        if (!PlaceShot(s, subject))
        {
            // Plan impossible (décor devant) : repli sur un plan large dégagé.
            Shot = TvShot.Wide; PlaceShot(TvShot.Wide, null);
            Subject = null;
        }
        shotUntil = now + (s == TvShot.Overview ? Tuning.C.Tv.WideMaxSeconds : Mathf.Max(Tuning.C.Tv.MinShot, Mathf.Lerp(HoldMin, HoldMax, (float)rng.NextDouble())));
    }

    // ------------------------------------------------------------------ cadrage
    PhysicsDirectSpaceState3D? Space => IsInsideTree() ? GetWorld3D()?.DirectSpaceState : null;

    /// <summary>Position utilisable : dans le décor de fond, hors des volumes de la carte, à plus de <see cref="Margin"/> de tout collider Decor et d'un joueur.</summary>
    bool Free(Vector3 pos)
    {
        if (Arena.Current?.Station == true && pos.Y>5.38f) return false;
        if (!Map.InBounds(pos.X, pos.Z, -1.5f)) return false;
        foreach (var s in Map.Solids)
            if (pos.Y < s.Height + 1.7f && s.Contains(pos.X, pos.Z, 0.9f)) return false;   // les garde-corps vitrés (visuels, sans collider) montent à ~1,2 m au-dessus des terrasses
        var cw = Map.Layout.Catwalk;
        if (Map.Layout.Towers.Count > 0 && pos.Y < Tuning.C.Tv.CatwalkHeight + 2.5f && DistToSegment2D(pos, cw.From, cw.To) < 1.8f) return false;
        foreach (var p in Player.All)
        {
            var d = pos - p.Head.Origin; d.Y = 0;
            if (d.Length() < 1.0f && pos.Y < p.Head.Origin.Y + 0.5f && pos.Y > p.FloorY - 0.2f) return false;   // dans un avatar
        }
        var sp = Space;
        if (sp == null) return true;
        var q = new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = Margin }, Transform = new Transform3D(Basis.Identity, pos), CollisionMask = Layers.Decor };
        return sp.IntersectShape(q, 1).Count == 0;
    }

    static float DistToSegment2D(Vector3 p, float[] a, float[] b)
    {
        var A = new Vector2(a[0], a[1]); var B = new Vector2(b[0], b[1]); var P = new Vector2(p.X, p.Z);
        var ab = B - A; float t = ab.LengthSquared() < 1e-6f ? 0f : Mathf.Clamp((P - A).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return (P - (A + ab * t)).Length();
    }

    /// <summary>Vrai si aucun collider Decor (mur, garde-corps vitré) entre l'objectif et la cible.</summary>
    bool Sees(Vector3 pos, Vector3 target)
    {
        var sp = Space;
        if (sp == null) return !Map.SegmentBlocked(pos, target);
        var q = PhysicsRayQueryParameters3D.Create(pos, target, Layers.Decor);
        return sp.IntersectRay(q).Count == 0 && !Map.SegmentBlocked(pos, target);
    }

    /// <summary>Faux si un collider Decor se trouve dans les premiers mètres du champ (trois rayons : axe, gauche, droite).</summary>
    bool ForegroundClear3(Vector3 pos, Vector3 axis)
    {
        var sp = Space;
        if (sp == null) return true;
        var side = axis.Cross(Vector3.Up);
        if (side.LengthSquared() < 1e-4f) return true;
        side = side.Normalized();
        foreach (float o in new[] { 0f, -0.45f, 0.45f })
        {
            var to = pos + (axis + side * o).Normalized() * ForegroundClear;
            if (sp.IntersectRay(PhysicsRayQueryParameters3D.Create(pos, to, Layers.Decor)).Count > 0) return false;
        }
        return true;
    }

    Ball? ActiveBall()
    {
        Ball? best = null;
        foreach (var b in Ball.All)
        {
            if (!IsInstanceValid(b)) continue;
            if (b.State == BallState.Flying) return b;
            if (best == null || b.State == BallState.Held) best = b;
        }
        return best;
    }

    /// <summary>Points à cadrer pour le plan en cours (le premier est le sujet principal, toujours visible).</summary>
    void KeyPoints(TvShot s, List<Vector3> keys)
    {
        keys.Clear();
        switch (s)
        {
            case TvShot.Thrower: case TvShot.Receiver:
                if (Subject != null) keys.Add(Subject.HeadPos);
                if (subject2 != null && !subject2.IsGhost) keys.Add(subject2.HeadPos);
                if (s == TvShot.Receiver) { var b = ActiveBall(); if (b != null && b.State == BallState.Flying) keys.Add(b.GlobalPosition); }
                return;
            case TvShot.FollowBall:
                if (followBall != null && IsInstanceValid(followBall)) keys.Add(followBall.GlobalPosition);
                if (subject2 != null && !subject2.IsGhost) keys.Add(subject2.HeadPos);
                return;
        }
        var ball = ActiveBall();
        if (s != TvShot.Overview)
        {
            // Plan d'action : la paire (porteur ou lanceur + cible), plus la balle quand elle vole. Têtes visées par les rayons anti-occlusion.
            Player? a = null, t = null;
            if (ball != null && ball.State == BallState.Flying) { a = ball.LastThrower; t = ball.Target; }
            else if (ball != null && ball.Holder != null) { a = ball.Holder; t = a.LockTarget; }
            if (a != null && !a.IsGhost && a.GetParent() != null)
            {
                if (t == null || t.IsGhost || t == a) t = NearestEnemy(a);
                keys.Add(a.HeadPos);
                if (t != null) keys.Add(t.HeadPos);
                if (ball != null && ball.State == BallState.Flying) keys.Add(ball.GlobalPosition);
                primary = a;
                return;
            }
        }
        // Plan d'ensemble (ou pas de paire) : la balle et les trois joueurs en jeu les plus proches d'elle.
        var c = ActionCenter();
        var anchor = ball != null ? ball.GlobalPosition : c;
        var near = new List<Player>();
        foreach (var p in Player.All) if (!p.IsGhost && p.GetParent() != null) near.Add(p);
        near.Sort((x, y) => (x.Torso - anchor).LengthSquared().CompareTo((y.Torso - anchor).LengthSquared()));
        for (int i = 0; i < near.Count && i < 3; i++) keys.Add(near[i].Torso);
        if (ball != null) keys.Add(anchor);
        if (keys.Count == 0) keys.Add(c);
        primary = near.Count > 0 ? near[0] : null;
    }

    Player? NearestEnemy(Player a)
    {
        Player? best = null; float bd = 1e9f;
        foreach (var p in Player.All)
        {
            if (p.Team == a.Team || p.IsGhost || p.GetParent() == null) continue;
            float d = (p.Torso - a.Torso).LengthSquared();
            if (d < bd) { bd = d; best = p; }
        }
        return best;
    }

    static Vector3 Centroid(List<Vector3> k)
    {
        var sum = Vector3.Zero; foreach (var v in k) sum += v; return k.Count == 0 ? Vector3.Zero : sum / k.Count;
    }

    /// <summary>Note une position d'objectif : -1 si inutilisable, sinon (sujets dans le cadre) avec le champ idéal en sortie.</summary>
    float Score(Vector3 pos, List<Vector3> keys, out float fov, int minShown)
    {
        fov = FovMax;
        if (!Free(pos) || (Centroid(keys) - pos).Length() < 3.0f) return -1f;
        var focus = Centroid(keys);
        if (!Sees(pos, keys[0])) return -1f;                       // sujet principal : jamais masqué
        var axis = (focus - pos).Normalized();
        if (!ForegroundClear3(pos, axis)) return -1f;               // pas de toit d'étal, de bâche ni de barreaux devant l'objectif
        float maxAng = 0.05f;
        foreach (var k in keys) maxAng = Mathf.Max(maxAng, axis.AngleTo((k - pos).Normalized()));
        fov = Mathf.Clamp(Mathf.RadToDeg(maxAng) * 2f * 1.7f, FovMin, FovMax);
        float score = 0f; int shown = 0;
        for (int i = 0; i < keys.Count; i++)
        {
            float ang = Mathf.RadToDeg(axis.AngleTo((keys[i] - pos).Normalized()));
            bool inFrame = ang < fov * 0.5f * 0.8f;
            if (inFrame && (i == 0 || Sees(pos, keys[i]))) { score += 10f; shown++; }
        }
        if (shown < Mathf.Min(minShown, keys.Count)) return -1f;
        // plongée : 30-45° idéal (on voit le sol et les deux joueurs), pas de plan à ras de terre
        float pitch = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp((pos.Y - focus.Y) / Mathf.Max(0.1f, (focus - pos).Length()), -1f, 1f)));
        score += pitch >= 30f && pitch <= 45f ? 8f : pitch >= 20f ? 4f : 0f;
        score += 4f * Mathf.Min(1f, 4f / Mathf.Max(0.5f, (focus - pos).Length()));
        score += 3f * Mathf.Max(0f, 1f - (pos - GlobalPosition).Length() / 12f);   // à visibilité égale, on garde l'angle actuel
        return score;
    }

    /// <summary>Choisit le meilleur objectif parmi des candidats ; faux si aucun ne convient.</summary>
    bool Compose(List<Vector3> cands, List<Vector3> keys, int minShown = 2)
    {
        if (keys.Count == 0) return false;
        float best = -1f, bestFov = 32f; Vector3 bestPos = Vector3.Zero;
        foreach (var c in cands)
        {
            float sc = Score(c, keys, out float f, minShown);
            if (sc > best) { best = sc; bestPos = c; bestFov = f; }
        }
        if (best < 0f) return false;
        SetFov(bestFov);
        Apply(bestPos, Centroid(keys));
        return true;
    }

    /// <summary>Candidats en anneau autour d'un point : distances et hauteurs relatives données, angles tirés dans [a0, a1] (rad) autour de la direction « dir ».</summary>
    List<Vector3> Ring(Vector3 center, Vector3 dir, float spread, float d0, float d1, float h0, float h1, int n, float floorY)
    {
        var l = new List<Vector3>();
        dir.Y = 0; dir = dir.LengthSquared() < 1e-4f ? Vector3.Right : dir.Normalized();
        float baseA = Mathf.Atan2(dir.Z, dir.X);
        for (int i = 0; i < n; i++)
        {
            float a = baseA + ((float)rng.NextDouble() * 2f - 1f) * spread;
            float d = Mathf.Lerp(d0, d1, (float)rng.NextDouble());
            float h = Mathf.Lerp(h0, h1, (float)rng.NextDouble());
            l.Add(new Vector3(center.X + Mathf.Cos(a) * d, floorY + h, center.Z + Mathf.Sin(a) * d));
        }
        return l;
    }

    /// <summary>Candidats du plan d'action autour de la paire : 5-7 m (plus si la paire est écartée), 3-4 m de haut, tous les angles.</summary>
    List<Vector3> ActionRing(Vector3 focus, float extraHeight, float floorY)
    {
        var t = Tuning.C.Tv;
        float sep = keysBuf.Count > 1 ? (keysBuf[0] - keysBuf[1]).Length() : 0f;
        float d0 = Mathf.Min(t.ActionDistMax + 2f, Mathf.Max(t.ActionDistMin, t.ActionDistMin + 0.5f * sep));
        return Ring(focus, Vector3.Right, Mathf.Pi, d0, d0 + (t.ActionDistMax - t.ActionDistMin), t.ActionHeightMin + extraHeight, t.ActionHeightMax + extraHeight, 36, floorY);
    }

    readonly List<Vector3> keysBuf = new();

    bool PlaceShot(TvShot s, Player? subject)
    {
        KeyPoints(s, keysBuf);
        if (keysBuf.Count == 0) return false;
        var focus = Centroid(keysBuf);
        float floorY = subject != null ? subject.FloorY : 0f;
        switch (s)
        {
            case TvShot.Wide:   // hauteur d'homme à légère plongée, 4-8 m de l'action
            {
                // Cap : autour de l'action, on évite le côté du décor de fond le plus proche (candidats sur tout le cercle).
                var cands = ActionRing(focus, 0f, primary?.FloorY ?? 0f);
                if (Compose(cands, keysBuf, keysBuf.Count) || Compose(cands, keysBuf)) return true;
                // Repli : couronne plus large (7-10 m, jusqu'à 5 m de haut) avant le plan d'ensemble fixe.
                var far = Ring(focus, Vector3.Right, Mathf.Pi, Tuning.C.Tv.ActionDistMax, Tuning.C.Tv.ActionDistMax + 3f, Tuning.C.Tv.ActionHeightMin, Tuning.C.Tv.ActionHeightMax + 1f, 48, primary?.FloorY ?? floorY);
                if (Compose(far, keysBuf, keysBuf.Count) || Compose(far, keysBuf) || Compose(far, keysBuf, 1)) return true;
                foreach (var spot in WideSpots) if (Free(spot) && Sees(spot, focus)) { SetFov(Tuning.C.Tv.Fov); Apply(spot, focus); return true; }
                return false;
            }
            case TvShot.Catwalk:   // plongée plus haute (≈ 45°)
            {
                var cands = ActionRing(focus, 0.5f, primary?.FloorY ?? 0f);
                return Compose(cands, keysBuf, keysBuf.Count) || Compose(cands, keysBuf);
            }
            case TvShot.Overview:   // plan d'ensemble en trois quarts, toute la carte au cadre
            {
                var cands = Ring(new Vector3(0, 0, 0), Vector3.Right, Mathf.Pi, 7f, 11f, Tuning.C.Tv.WideHeight - 0.8f, Tuning.C.Tv.WideHeight, 40, 0f);
                foreach (var sp0 in WideSpots) cands.Add(sp0);
                if (Compose(cands, keysBuf, 1)) { SetFov(Tuning.C.Tv.Fov); return true; }
                return false;
            }
            case TvShot.Thrower:   // par-dessus l'épaule du lanceur, vers sa cible
            {
                if (subject == null) return false;
                var toward = subject2 != null ? subject2.Torso - subject.Torso : subject.Gaze;
                var cands = Ring(subject.Torso, -toward, 1.2f, Tuning.C.Tv.ActionDistMin, Tuning.C.Tv.ActionDistMax, Tuning.C.Tv.ActionHeightMin, Tuning.C.Tv.ActionHeightMax, 32, subject.FloorY);
                return Compose(cands, keysBuf, keysBuf.Count) || Compose(cands, keysBuf);
            }
            case TvShot.Receiver:   // de trois quarts face au receveur, côté lanceur : on voit le visage et la balle arriver
            {
                if (subject == null) return false;
                var toward = subject2 != null ? subject2.Torso - subject.Torso : Vector3.Right;
                var cands = Ring(subject.Torso, toward, 1.0f, Tuning.C.Tv.ActionDistMin, Tuning.C.Tv.ActionDistMax, Tuning.C.Tv.ActionHeightMin, Tuning.C.Tv.ActionHeightMax, 32, subject.FloorY);
                return Compose(cands, keysBuf, keysBuf.Count) || Compose(cands, keysBuf);
            }
            case TvShot.FollowBall:   // derrière et au-dessus de la balle, balle et cible au cadre
            {
                if (followBall == null || !IsInstanceValid(followBall)) return false;
                var v = followBall.Velocity; v.Y = 0;
                var cands = Ring(followBall.GlobalPosition, -v, 0.8f, Tuning.C.Tv.ActionDistMin, Tuning.C.Tv.ActionDistMax, Tuning.C.Tv.ActionHeightMin, Tuning.C.Tv.ActionHeightMax, 32, 0f);
                for (int i = 0; i < cands.Count; i++) cands[i] = new Vector3(cands[i].X, Mathf.Max(cands[i].Y, Tuning.C.Tv.ActionHeightMin), cands[i].Z);
                return Compose(cands, keysBuf);
            }
        }
        return false;
    }

    void Apply(Vector3 pos, Vector3 look)
    {
        camPos = pos; lookAt = look; focusNow = look; occludedFor = 0f;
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

    TvShot NextShot(double now)
    {
        // Alternance : action au sol, lanceur armé, plongée ; jamais deux fois le même plan.
        Player? holder = null;
        foreach (var b in Ball.All) if (IsInstanceValid(b) && b.State == BallState.Held && b.Holder != null && !b.Holder.IsGhost) { holder = b.Holder; break; }
        double r = rng.NextDouble();
        if (++shotCount % Tuning.C.Tv.WideEvery == 0 && Shot != TvShot.Overview) return TvShot.Overview;   // plan d'ensemble rare (1 coupe sur Tv.WideEvery)
        TvShot next = r < 0.5 ? TvShot.Wide : r < 0.8 && holder != null ? TvShot.Thrower : TvShot.Catwalk;
        if (next == Shot) next = Shot == TvShot.Wide ? TvShot.Catwalk : TvShot.Wide;
        if (next == TvShot.Thrower && holder != null)
        {
            Player? target = null; float bd = 1e9f;
            foreach (var p in Player.All) if (p.Team != holder.Team && !p.IsGhost) { float d = (p.Torso - holder.Torso).LengthSquared(); if (d < bd) { bd = d; target = p; } }
            subject2 = target; Subject = holder;
        }
        return next;
    }

    /// <summary>Déplace l'objectif vers une position libre qui voit la cible (plus haut, puis plus près). Faux si rien ne convient.</summary>
    bool Unblock(Vector3 target)
    {
        var pos = GlobalPosition;
        float[] ups = { 0.8f, 1.6f, 2.6f };
        float[] ins = { 1f, 0.8f, 0.6f };
        foreach (var k in ins)
            foreach (var up in ups)
            {
                var c = target + (pos - target) * k; c.Y = Mathf.Max(pos.Y, target.Y + 0.5f) + up;
                if (Free(c) && Sees(c, target) && (c - target).Length() > 2.0f) { GlobalPosition = c; camPos = c; return true; }
            }
        return false;
    }

    public override void _PhysicsProcess(double delta)
    {
        double now = GameClock.Now;
        float dt = (float)delta;
        // Suivi interne au plan : la caméra reste, elle pivote vers son sujet et resserre le champ ; plan masqué > 0,6 s : on coupe.
        KeyPoints(Shot, keysBuf);
        if (keysBuf.Count > 0)
        {
            float imp = ImpactAmount(now);
            var look = Centroid(keysBuf);
            if (imp > 0f && impactVictim != null && IsInstanceValid(impactVictim)) look = look.Lerp(impactVictim.Torso, 0.6f * imp);   // le zoom se resserre sur la victime
            focusNow = focusNow.Lerp(look, 1f - Mathf.Exp(-dt * 6f));
            Camera.LookAt(focusNow, Vector3.Up);
            if (!Sees(GlobalPosition, keysBuf[0]))
            {
                // Sujet masqué : on tente d'abord de monter ou de se rapprocher (jamais à travers le décor) avant de couper.
                bool fixedUp = false;
                if (now - lastReframe > 0.25) { lastReframe = now; fixedUp = PlaceShot(Shot, Subject); }
                if (fixedUp) occludedFor = 0f;
                else if (!Unblock(keysBuf[0])) occludedFor += dt;
            }
            else occludedFor = 0f;
            // Anti-occlusion de la paire et de la balle : un décor coupe un rayon → on cherche un autre angle (6-8 candidats et plus), le plus proche de l'actuel.
            bool anyHidden = false;
            if (Shot != TvShot.Overview && Shot != TvShot.FollowBall)
                for (int i = 1; i < keysBuf.Count; i++) if (!Sees(GlobalPosition, keysBuf[i])) anyHidden = true;
            hiddenFor = anyHidden ? hiddenFor + dt : 0f;
            if (hiddenFor > 0.2f && now - lastReframe > 0.5) { lastReframe = now; hiddenFor = 0f; PlaceShot(Shot, Subject); }
            float ang = 0.05f; var axis = (focusNow - GlobalPosition).Normalized();
            foreach (var k in keysBuf) ang = Mathf.Max(ang, axis.AngleTo((k - GlobalPosition).Normalized()));
            fovWanted = Shot == TvShot.Overview ? Tuning.C.Tv.Fov : Mathf.Clamp(Mathf.RadToDeg(ang) * 2.4f, FovMin, FovMax);
            fovBase = Mathf.Lerp(fovBase, fovWanted, 1f - Mathf.Exp(-dt * 3f));
            Camera.Fov = fovBase * (1f - Tuning.C.Tv.ImpactZoom * imp);   // zoom d'impact : -25 % en 0,15 s, retour en 0,6 s
        }
        float sk = (float)(now - shakeStart);
        Camera.Position = sk >= 0f && sk < Tuning.C.Tv.KoShakeSeconds
            ? new Vector3(Mathf.Sin(sk * 97f), Mathf.Sin(sk * 73f + 1.3f), 0f) * (Tuning.C.Tv.KoShakeAmp * 0.7f * (1f - sk / Tuning.C.Tv.KoShakeSeconds))
            : Vector3.Zero;
        bool lost = occludedFor > 0.08f;
        if (Shot == TvShot.FollowBall && (followBall == null || !IsInstanceValid(followBall))) lost = true;
        if (Shot == TvShot.FollowBall && followBall != null && IsInstanceValid(followBall) && now - lastReframe > 1.0
            && ((followBall.GlobalPosition - GlobalPosition).Length() > 12f || occludedFor > 0.2f))
        { lastReframe = now; if (PlaceShot(TvShot.FollowBall, null)) { Cuts++; return; } }
        if (now < shotUntil && !lost) return;
        curPriority = 0;
        subject2 = null;
        var next = NextShot(now);
        Cut(next, next == TvShot.Thrower ? Subject : null, now);
    }
}
