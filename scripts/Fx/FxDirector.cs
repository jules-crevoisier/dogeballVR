using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Chef d'orchestre des effets visibles (lot Fx) : attache <see cref="BallFx"/> à chaque balle, cercle de verrou, alerte de menace,
/// arrêt sur image + éclat d'impact, peinture d'équipe, étoiles d'étourdi, explosion, bouclier, fondu 50 % et bandeaux.
/// N'écrit jamais d'état de règle : écoute <see cref="GameEvents"/> et lit l'état public. Tout est léger (CPUParticles, quads additifs).
/// </summary>
public partial class FxDirector : Node3D
{
    public static FxDirector? Current { get; private set; }

    /// <summary>Taches de peinture gardées en même temps (budget Quest) ; vidées au début de chaque manche.</summary>
    public const int MaxPaints = 32;

    /// <summary>Montre aussi les cercles de verrou et menaces des bots (captures, mode spectacle).</summary>
    public bool ShowAllLocks, ShowAllThreats;

    public readonly List<Node3D> Paints = new();
    public readonly List<string> BannerLog = new();
    public int ImpactCount, StarCount, ExplosionCount, ShieldCount;
    public bool FadeActive => fadePlayer != null && GameClock.Now < fadeStart + fadeDur;
    public int ThreatCount => threats.Count;

    sealed class LockVis { public MeshInstance3D Node = null!; public ShaderMaterial Ok = null!, Blocked = null!; public Team Team; }
    sealed class ThreatVis { public MeshInstance3D Node = null!; public Player By = null!; }

    readonly Dictionary<Player, LockVis> locks = new();
    readonly Dictionary<Player, ThreatVis> threats = new();
    readonly Dictionary<string, double> lastBanner = new();
    readonly RandomNumberGenerator rng = new() { Seed = 4242 };
    Node3D paintRoot = null!;
    MeshInstance3D? fadeQuad;
    StandardMaterial3D? fadeMat;
    Player? fadePlayer;
    double fadeStart;
    float fadeDur;

    public override void _EnterTree()
    {
        Current = this;
        PrimeCourt();
        GameEvents.BallSpawned += OnBallSpawned;
        GameEvents.ThreatStarted += OnThreatStarted;
        GameEvents.ThreatEnded += OnThreatEnded;
        GameEvents.Hit += OnHit;
        GameEvents.KnockedOut += OnKnockedOut;
        GameEvents.Stunned += OnStunned;
        GameEvents.CounterHit += OnCounterHit;
        GameEvents.BallBounced += Bounce;
        GameEvents.Caught += OnCaught;
        GameEvents.Announce += OnAnnounce;
        GameEvents.BombExploded += OnBomb;
        GameEvents.ShieldBlocked += OnShield;
        GameEvents.FadeRequested += OnFade;
        GameEvents.RoundStarted += OnRoundStarted;
        GameEvents.PhaseChanged += OnPhase;
    }

    public override void _ExitTree()
    {
        GameEvents.BallSpawned -= OnBallSpawned;
        GameEvents.ThreatStarted -= OnThreatStarted;
        GameEvents.ThreatEnded -= OnThreatEnded;
        GameEvents.Hit -= OnHit;
        GameEvents.KnockedOut -= OnKnockedOut;
        GameEvents.Stunned -= OnStunned;
        GameEvents.CounterHit -= OnCounterHit;
        GameEvents.BallBounced -= Bounce;
        GameEvents.Caught -= OnCaught;
        GameEvents.Announce -= OnAnnounce;
        GameEvents.BombExploded -= OnBomb;
        GameEvents.ShieldBlocked -= OnShield;
        GameEvents.FadeRequested -= OnFade;
        GameEvents.RoundStarted -= OnRoundStarted;
        GameEvents.PhaseChanged -= OnPhase;
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        paintRoot = new Node3D { Name = "Peinture" };
        AddChild(paintRoot);
        foreach (var b in Ball.All.ToArray()) BallFx.Attach(b);
    }

    // ---------- Balles ----------

    void OnBallSpawned(Ball b) { if (IsInstanceValid(b)) BallFx.Attach(b); }

    // ---------- Menace ----------

    void OnThreatStarted(Player victim, Player by)
    {
        if (!victim.IsHuman && !ShowAllThreats) return;
        if (threats.TryGetValue(victim, out var old)) old.Node.QueueFree();
        var mat = FxKit.Additive(FxKit.TeamColor(by.Team));
        var mi = new MeshInstance3D { Name = "Menace", Mesh = FxKit.Chevron(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(mi);
        mi.AddToGroup("BandeauxMatch");
        threats[victim] = new ThreatVis { Node = mi, By = by };
    }

    void OnThreatEnded(Player victim, Player by)
    {
        if (!threats.TryGetValue(victim, out var t) || t.By != by) return;
        t.Node.QueueFree();
        threats.Remove(victim);
    }

    // ---------- Impacts ----------

    FxNode Spawn(Vector3 at, float duration)
    {
        var n = new FxNode { Duration = duration };
        AddChild(n);
        n.GlobalPosition = at;
        return n;
    }

    /// <summary>Gerbe d'étincelles : jetable, libérée à la fin.</summary>
    public FxNode Burst(Vector3 at, Color color, int amount, float life, float size, float v0, float v1, float gravity = 5f)
    {
        var n = Spawn(at, life + 0.2f);
        int count = Mathf.Max(4, (int)(amount * FxKit.Flash));
        var p = FxKit.Particles(count, life, Colors.White.Lerp(color, 0.35f), color, size, true, v0, v1, 180f, new Vector3(0, -gravity, 0));
        n.AddChild(p);
        p.Emitting = true;
        return n;
    }

    /// <summary>Onde qui grandit : billboard (impact) ou à plat sur le sol (explosion).</summary>
    public FxNode Wave(Vector3 at, Color color, float from, float to, float seconds, bool flat = false)
    {
        var n = Spawn(at, seconds);
        var mat = FxKit.Ring(color, 1f, 0.72f, 0f, false, false, !flat);
        var mi = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        if (flat) mi.RotationDegrees = new Vector3(-90, 0, 0);
        n.AddChild(mi);
        float flash = FxKit.Flash;
        n.Tick = (nd, k) =>
        {
            nd.Scale = Vector3.One * Mathf.Lerp(from, to, 1f - (1f - k) * (1f - k));
            mat.SetShaderParameter("color", new Color(color.R, color.G, color.B, (1f - k) * flash));
        };
        return n;
    }

    void OnHit(Player victim, Player? by, Ball ball, Vector3 at)
    {
        ImpactCount++;
        if (IsInstanceValid(ball)) BallFx.Of(ball)?.Freeze(Tuning.C.Feel.HitstopMs / 1000f);
        var c = FxKit.TeamColor(by?.Team);
        if (Arena.Current?.Station==true)
        {
            SparksAt(at,c,.91f);
            if (!NearViewer(at)) Wave(at,c,.17f,.91f,.167f);
            return;
        }
        Burst(at, c, 24, 0.5f, 0.16f, 2f, 6.5f);
        Wave(at, Colors.White.Lerp(c, 0.4f), 0.25f, 1.8f, Tuning.C.Feel.ImpactRingSeconds);
        ImpactStar(at, c);
        HitFlash(victim, ball);
    }

    void OnKnockedOut(Player victim, Player? by)
    {
        var at = new Vector3(victim.HeadPos.X, victim.FloorY + 0.015f, victim.HeadPos.Z);
        var color = TeamColors.Of(TeamColors.Other(victim.Team));
        var mat = FxKit.Flat(color, true);
        bool court=Arena.Current?.Station==true;
        mat.AlbedoTexture = court ? seal : FxKit.Splash(rng.RandiRange(0, 3));
        if (court) mat.AlbedoColor=new Color(color,.65f);
        mat.RenderPriority = 1;
        float size = court ? 1.24f : rng.RandfRange(1.7f, 2.3f);
        var mi = new MeshInstance3D { Name = "Tache", Mesh = new QuadMesh { Size = new Vector2(size, size) }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        paintRoot.AddChild(mi);
        mi.GlobalPosition = at;
        mi.Basis = new Basis(Vector3.Up,court ? (victim.Team==Team.Orange ? -.5f : .5f)*Mathf.Pi : rng.Randf()*Mathf.Tau) * new Basis(Vector3.Right, -Mathf.Pi / 2f);
        Paints.Add(mi);
        while (Paints.Count > MaxPaints) { if (IsInstanceValid(Paints[0])) Paints[0].QueueFree(); Paints.RemoveAt(0); }
        if (!court) Burst(victim.Torso, color, 30, 0.7f, 0.18f, 2f, 5f);
        KoMoment(victim, color);
    }

    void ClearPaint()
    {
        foreach (var p in Paints) if (IsInstanceValid(p)) p.QueueFree();
        Paints.Clear();
    }

    void OnRoundStarted(int n) => ClearPaint();
    void OnPhase(MatchPhase ph) { if (ph == MatchPhase.Countdown) ClearPaint(); }

    void OnStunned(Player p, float seconds)
    {
        StarCount++;
        if (Arena.Current?.Station==true) { Fault(p,seconds);return; }
        var n = Spawn(p.HeadPos, Mathf.Max(0.3f, seconds));
        var mat = FxKit.Additive(new Color(1f, 0.85f, 0.25f));
        const int count = 6;
        var stars = new MeshInstance3D[count];
        for (int i = 0; i < count; i++)
        {
            stars[i] = new MeshInstance3D { Mesh = FxKit.Star(), MaterialOverride = mat, Scale = Vector3.One * Tuning.C.Feel.StunStarScale, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            n.AddChild(stars[i]);
        }
        double born = GameClock.Now;
        n.Tick = (nd, k) =>
        {
            if (!IsInstanceValid(p)) return;
            nd.GlobalPosition = p.HeadPos + Vector3.Up * 0.3f;
            float t = (float)(GameClock.Now - born);
            for (int i = 0; i < count; i++)
            {
                float a = t * 5f + i * Mathf.Tau / count;
                stars[i].Position = new Vector3(Mathf.Cos(a) * 0.3f, Mathf.Sin(a * 2f) * 0.05f, Mathf.Sin(a) * 0.3f);
                stars[i].RotateY(0.2f);
            }
        };
    }

    // ---------- Bandeaux ----------

    void OnCounterHit(Player by, Player victim) { Banner("CONTRE !", FxKit.TeamColor(by.Team), 1.4f, 1.2f); CounterMoment(by, victim); }

    void Bounce(Ball ball, Vector3 at, Vector3 normal, float speed)
    {
        if (speed < 3 || NearViewer(at)) return;
        if (Arena.Current?.Station==true && speed>6f)
            SparksAt(at+normal*.05f,new Color("fdb95d"),.37f);
        Wave(at + normal * .03f, new Color("ffcb44"), .07f, .52f, .24f, normal.Y > .9f);
    }

    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass)
    {
        if (p.IsHuman && (Main.VrActive || MatchOverlay.HasLocalView)) return; // retour local préalloué dans MatchOverlay
        if (perfect) { if (p.IsHuman || p == HeadsetCam.Viewer) Banner("PARFAIT !", FxKit.Lime, 1.2f, 1f); PerfectMoment(p, b); }   // un seul « PARFAIT ! » à l'image : bandeau pour soi, texte monde pour les autres
    }

    void OnAnnounce(string key)
    {
        switch (key)
        {
            case "contre": Banner("CONTRE !", FxKit.Lime, 1.4f, 1.2f); break;
            case "parfait" when !MatchOverlay.HasLocalView: Banner("PARFAIT !", FxKit.Lime, 1.2f, 1f); break;
            case "double": Banner("DOUBLÉ !", FxKit.Lime, 1.4f, 1.1f); break;
            case "bombe": Banner("BOMBE !", FxKit.Lime, 1.3f, 1.1f); break;
        }
    }

    /// <summary>Affiche un bandeau (texte épais, billboard) devant l'humain, ou au centre de l'arène sans humain. Un même texte n'est pas répété sous 0,6 s.</summary>
    /// <summary>Distance des bandeaux devant la tête du joueur (m).</summary>
    const float BannerDistance = 3.5f;

    public FxNode? Banner(string text, Color color, float seconds = 1.3f, float size = 1f, bool sound = true, float up = 0.5f)
    {
        double now = GameClock.Now;
        if (lastBanner.TryGetValue(text, out var t) && now - t < 0.6) return null;
        lastBanner[text] = now;
        BannerLog.Add(text);
        // Le marqueur commun porte déjà le décompte et les résultats.
        if (Arena.Current?.Station==true && MatchDirector.Current is { } round &&
            round.Phase!=MatchPhase.Tutorial &&
            (text=="GO !" || text=="PROLONGATION" || int.TryParse(text,out _) ||
             text.StartsWith("MANCHE ") || text.StartsWith("VICTOIRE ") || text.EndsWith("MARQUE !"))) return null;
        // Le moniteur de l'atelier a sa propre confirmation au même endroit.
        if (ShowcaseDirector.Instance?.Tuto != null) return null;
        if (RoomHost.Wanted || (ShowcaseDirector.Instance?.Running == GameMode.Spectacle && !Main.VrActive && !HeadsetCam.Wanted))
            return null;
        Player? h = HeadsetCam.Viewer ?? Main.Instance?.Human;
        if (h == null) foreach (var p in Player.All) if (p.IsHuman) { h = p; break; }
        // Ancre = caméra active (casque XR, vue casque simulée, caméra TV) : le bandeau reste au centre de ce qu'on voit,
        // à ~8° au-dessus de l'axe ; à défaut (tests sans rendu), le regard du joueur casque.
        Vector3? Anchor()
        {
            var cam = GetViewport()?.GetCamera3D();
            if (cam != null && IsInstanceValid(cam))
            {
                var f = -cam.GlobalTransform.Basis.Z; f.Y = 0;
                f = f.LengthSquared() < 0.01f ? Vector3.Forward : f.Normalized();
                return cam.GlobalPosition + f * BannerDistance + Vector3.Up * up;
            }
            if (h != null && IsInstanceValid(h))
            {
                var g = h.Gaze; g.Y = 0;
                g = g.LengthSquared() < 0.01f ? Vector3.Forward : g.Normalized();
                return h.HeadPos + g * BannerDistance + Vector3.Up * up;
            }
            return null;
        }
        Vector3 pos = Anchor() ?? new Vector3(0, 3.2f + up, 0);
        var n = Spawn(pos, seconds);
        n.AddToGroup("BandeauxMatch");
        var l = ArenaUi.Text(n, text, Vector3.Zero, .376f * size, color, true);
        l.OutlineSize = 17;   // ~30° de large à 3,5 m : lisible sans boucher un champ de 90°
        l.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        l.NoDepthTest = true;
        l.RenderPriority = 50;
        l.OutlineRenderPriority = 49;
        n.Tick = (nd, k) =>
        {
            float pop = k < 0.15f ? Mathf.Lerp(0.3f, 1.12f, k / 0.15f) : k < 0.25f ? Mathf.Lerp(1.12f, 1f, (k - 0.15f) / 0.1f) : 1f;
            nd.Scale = Vector3.One * pop;
            // Le bandeau suit la tête (avec retard) : posé dans le monde, le joueur qui avance après une attrape finissait le nez dedans.
            var want = Anchor();
            if (want.HasValue) nd.GlobalPosition = nd.GlobalPosition.Lerp(want.Value, Mathf.Min(1f, 6f * (float)GetProcessDeltaTime()));
            float a = k > 0.7f ? 1f - (k - 0.7f) / 0.3f : 1f;
            l.Modulate = new Color(color, a);
            l.OutlineModulate = new Color(0.03f, 0.03f, 0.05f, a);
        };
        if (sound) AudioDirector.Current?.Play2D("banniere", -6f, 1f, 0.3f);
        return n;
    }

    // ---------- Bombe, bouclier, fondu ----------

    void OnBomb(Vector3 at, Team team)
    {
        ExplosionCount++;
        var c = TeamColors.Of(team);
        float r = Tuning.C.Items.BombRadius;
        var n = Spawn(at, 0.5f);
        var mat = FxKit.Additive(Colors.White.Lerp(c, 0.5f));
        var mi = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        n.AddChild(mi);
        float flash = FxKit.Flash;
        n.Tick = (nd, k) =>
        {
            nd.Scale = Vector3.One * Mathf.Lerp(0.2f, r, 1f - (1f - k) * (1f - k));
            mat.AlbedoColor = new Color(c.R, c.G, c.B, (1f - k) * 0.7f * flash);
        };
        Burst(at, c, 48, 0.9f, 0.3f, 3f, 9f, 3f);
        Wave(new Vector3(at.X, at.Y + 0.03f, at.Z), c, 0.4f, r * 2f, 0.5f, true);
        Banner("BOMBE !", FxKit.Lime, 1.3f, 1.1f);
    }

    void OnShield(Player p, Ball ball)
    {
        ShieldCount++;
        var at = IsInstanceValid(ball) ? ball.GlobalPosition : p.Torso;
        var c = FxKit.TeamColor(p.Team);
        Burst(at, c, 20, 0.45f, 0.14f, 2f, 5f);
        Wave(at, Colors.White, 0.3f, 1.2f, 0.3f);
    }

    void OnFade(Player p, float seconds)
    {
        if (!p.IsHuman || RoomHost.Wanted) return;
        fadePlayer = p;
        fadeStart = GameClock.Now;
        fadeDur = Mathf.Max(0.1f, seconds);
        if (fadeQuad == null)
        {
            fadeMat = FxKit.Flat(new Color(0, 0, 0, 0), true, true);
            fadeMat.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            fadeMat.RenderPriority = 120;
            fadeQuad = new MeshInstance3D { Name = "Fondu", Mesh = new QuadMesh { Size = new Vector2(3f, 3f) }, MaterialOverride = fadeMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            AddChild(fadeQuad);
        }
        fadeQuad.Visible = true;
    }

    // ---------- Mise à jour ----------

    public override void _Process(double delta)
    {
        double now = GameClock.Now;
        float flashAmp = Tuning.C.Feel.ReduceFlashes ? 0f : 1f;

        // Cercles de verrou
        foreach (var p in Player.All)
        {
            bool want = (ShowAllLocks || (p.IsHuman && !RoomHost.Wanted && !MatchOverlay.HasLocalView)) && p.LockTarget != null && IsInstanceValid(p.LockTarget);
            locks.TryGetValue(p, out var lv);
            if (!want) { if (lv != null) lv.Node.Visible = false; continue; }
            if (lv == null)
            {
                lv = new LockVis
                {
                    Team = p.Team,
                    Ok = FxKit.Ring(FxKit.TeamColor(p.Team), 1f, 0.8f, 12f),
                    Blocked = FxKit.Ring(FxKit.ForbiddenGrey, 1f, 0.8f, 0f, true, true),
                };
                lv.Node = new MeshInstance3D { Name = "Verrou", Mesh = new QuadMesh { Size = new Vector2(0.9f, 0.9f) }, MaterialOverride = lv.Ok, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(lv.Node);
                locks[p] = lv;
            }
            lv.Node.Visible = true;
            lv.Node.MaterialOverride = p.LockBlocked ? lv.Blocked : lv.Ok;
            lv.Node.GlobalPosition = p.LockTarget!.Torso;
            lv.Node.Scale = Vector3.One * (1f + 0.06f * flashAmp * Mathf.Sin((float)now * 8f));
        }
        var deadLocks = new List<Player>();
        foreach (var kv in locks) if (!IsInstanceValid(kv.Key)) { kv.Value.Node.QueueFree(); deadLocks.Add(kv.Key); }
        foreach (var d in deadLocks) locks.Remove(d);

        // Alertes de menace : chevron à plat autour de la tête, pointé vers le lanceur
        var deadThreats = new List<Player>();
        foreach (var kv in threats)
        {
            var victim = kv.Key; var t = kv.Value;
            if (!IsInstanceValid(victim) || !IsInstanceValid(t.By)) { t.Node.QueueFree(); deadThreats.Add(victim); continue; }
            var dir = t.By.HeadPos - victim.HeadPos; dir.Y = 0;
            dir = dir.LengthSquared() < 0.0001f ? Vector3.Forward : dir.Normalized();
            t.Node.GlobalPosition = victim.HeadPos + dir * 0.9f + Vector3.Down * 0.5f;
            t.Node.Basis = new Basis(dir, Vector3.Up.Cross(dir), Vector3.Up) * Basis.FromScale(Vector3.One * (0.12f + 0.02f * flashAmp * Mathf.Sin((float)now * 14f)));
        }
        foreach (var d in deadThreats) threats.Remove(d);

        // Fondu à 50 %
        if (fadeQuad != null && fadeMat != null)
        {
            if (fadePlayer == null || !IsInstanceValid(fadePlayer) || now >= fadeStart + fadeDur) { fadeQuad.Visible = false; fadePlayer = null; }
            else
            {
                float k = (float)((now - fadeStart) / fadeDur);
                float a = (Arena.Current?.Gallery==true ? 1f:.5f) * Mathf.Clamp(Mathf.Min(k / 0.15f, (1f - k) / 0.15f), 0f, 1f);
                fadeMat.AlbedoColor = new Color(0, 0, 0, a);
                fadeQuad.GlobalPosition = fadePlayer.HeadPos + fadePlayer.Gaze * 0.3f;
            }
        }
    }

    // ---------- Aides de test ----------

    public bool LockCircleVisible(Player p) => locks.TryGetValue(p, out var l) && l.Node.Visible;
    public bool LockCircleBlocked(Player p) => locks.TryGetValue(p, out var l) && l.Node.Visible && l.Node.MaterialOverride == l.Blocked;
}
