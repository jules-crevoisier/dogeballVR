using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Gags du match (lot Fx) : purement visuels et sonores, n'écrivent jamais d'état de règle.
/// <list type="bullet">
/// <item>Canards-trophées : chaque K.O. pose un canard en caoutchouc sur la tête de l'auteur ; la pile se balance quand il
/// bouge. Quand un porteur est mis K.O., ses canards s'envolent (« boing », trombone triste à partir de 3).</item>
/// <item>Tête-baudruche : au K.O., la tête de la victime gonfle en couinant puis se dégonfle en pétaradant (vu par les autres et la TV).</item>
/// <item>Onomatopées : un mot de bande dessinée (« PAF ! », « BONK ! »…) jaillit au point d'une touche qui ne met pas K.O.</item>
/// <item>Taches sur les murs : une balle rapide qui frappe un décor y laisse la peinture de l'équipe du lanceur.</item>
/// </list>
/// Réglages : <see cref="Tuning.GagsT"/> (config/arene.json, section « Gags »). Jamais rien sur la tête du joueur qui regarde.
/// </summary>
public partial class Gags : Node3D
{
    public static Gags? Current { get; private set; }

    sealed class Stack
    {
        public Player P = null!;
        public Node3D Root = null!;
        /// <summary>Tous les canards de la pile en un seul appel de dessin.</summary>
        public MultiMeshInstance3D Mm = null!;
        /// <summary>Échelle d'apparition de chaque canard visible (0 → 1,35 → 1).</summary>
        public readonly List<float> Pop = new();
        public int Count;
        public Vector2 Tilt, TiltVel;
    }

    readonly Dictionary<Player, Stack> stacks = new();
    readonly List<Node3D> wallPaints = new();
    readonly HashSet<AvatarBody> inflating = new();
    readonly RandomNumberGenerator rng = new() { Seed = 777 };
    Node3D paintRoot = null!;
    static ArrayMesh? duckMesh;
    static StandardMaterial3D? duckMat;

    /// <summary>Nombre de canards (K.O. d'affilée sans être mis K.O.) d'un joueur.</summary>
    public int TrophiesOf(Player p) => stacks.TryGetValue(p, out var s) ? s.Count : 0;
    public int WallPaintCount => wallPaints.Count;
    public int HitWordCount { get; private set; }
    public int FlyAwayCount { get; private set; }
    public int BalloonCount { get; private set; }
    /// <summary>Canards affichés sur la tête d'un joueur (bornés par TrophyMax).</summary>
    public int DucksShownOf(Player p) => stacks.TryGetValue(p, out var s) ? s.Pop.Count : 0;

    public override void _EnterTree()
    {
        Current = this;
        GameEvents.KnockedOut += OnKnockedOut;
        GameEvents.Hit += OnHit;
        GameEvents.BallBounced += OnBounced;
        GameEvents.RoundStarted += OnRoundStarted;
    }

    public override void _ExitTree()
    {
        GameEvents.KnockedOut -= OnKnockedOut;
        GameEvents.Hit -= OnHit;
        GameEvents.BallBounced -= OnBounced;
        GameEvents.RoundStarted -= OnRoundStarted;
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        paintRoot = new Node3D { Name = "TachesMurs" };
        AddChild(paintRoot);
    }

    static Tuning.GagsT G => Tuning.C.Gags;

    /// <summary>Taille des canards : plus gros en vue TV/PC, où on les regarde de loin.</summary>
    static float DuckScale => Main.VrActive ? G.TrophyScale : G.TrophyScaleTv;

    /// <summary>Hauteur (m, au-dessus des yeux) du sommet de la pile de canards visible d'un joueur, 0 s'il n'en a pas :
    /// les étiquettes de nom se posent au-dessus pour ne pas les cacher.</summary>
    public static float StackTop(Player p)
    {
        var g = Current;
        if (g == null || !g.stacks.TryGetValue(p, out var s) || !s.Root.Visible || s.Pop.Count == 0) return 0f;
        return G.TrophyHeadOffset + ((s.Pop.Count - 1) * G.TrophySpacing + 0.14f) * DuckScale;
    }

    /// <summary>Lance une action après un délai (horloge du jeu).</summary>
    void Later(float seconds, System.Action action)
    {
        if (seconds <= 0f) { action(); return; }
        var n = new FxNode { Duration = seconds };
        n.Finished += _ => action();
        AddChild(n);
    }

    /// <summary>Joueur supplémentaire traité comme « porteur du casque » (tests).</summary>
    public static Player? ExtraViewer;

    /// <summary>Le joueur voit le monde par ses propres yeux sur cette machine (casque local ou vue casque simulée) :
    /// rien ne s'affiche sur sa propre tête. Les casques distants (IsHuman sur le PC arbitre) gardent leurs gags pour la TV.</summary>
    public static bool IsViewer(Player p) => p == HeadsetCam.Viewer || p.Driver is VrDriver || p.Driver is PcDriver || p == ExtraViewer;

    // ---------- Canards-trophées ----------

    void OnKnockedOut(Player victim, Player? by)
    {
        if (stacks.TryGetValue(victim, out var vs) && vs.Count > 0) FlyAway(vs);
        if (G.HeadBalloon && IsInstanceValid(victim))
        {
            if (!IsViewer(victim)) HeadBalloon(victim);
            else BalloonSoundsOnly(victim);   // la victime en casque entend sa tête gonfler, sans rien devant les yeux
        }
        if (by == null || by == victim || !IsInstanceValid(by)) return;
        var s = StackOf(by);
        s.Count++;
        if (s.Pop.Count < G.TrophyMax)
        {
            int idx = s.Pop.Count;
            s.Pop.Add(0.01f);
            // apparition élastique : 0 → 1,35 → 1
            var pop = new FxNode { Duration = 0.35f };
            AddChild(pop);
            pop.Tick = (_, k) =>
            {
                if (idx >= s.Pop.Count) return;   // pile envolée entre-temps
                s.Pop[idx] = k < 0.55f ? Mathf.Lerp(0.01f, 1.35f, k / 0.55f) : Mathf.Lerp(1.35f, 1f, (k - 0.55f) / 0.45f);
            };
        }
        s.TiltVel += new Vector2(rng.RandfRange(-1f, 1f), rng.RandfRange(-1f, 1f)) * 3f;
        AudioDirector.Current?.Play3D(Variant("gag_pouet"), by.HeadPos + Vector3.Up * 0.2f, -2f, rng.RandfRange(0.95f, 1.08f));
        if (IsViewer(by)) HandReward(by);
    }

    Stack StackOf(Player p)
    {
        if (stacks.TryGetValue(p, out var s)) return s;
        s = new Stack { P = p, Root = new Node3D { Name = "Canards_" + p.Name } };
        AddChild(s.Root);
        duckMesh ??= BuildDuck();
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = duckMesh, InstanceCount = Mathf.Max(G.TrophyMax, 1), VisibleInstanceCount = 0 };
        s.Mm = new MultiMeshInstance3D { Name = "Pile", Multimesh = mm, MaterialOverride = DuckMat(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        s.Root.AddChild(s.Mm);
        stacks[p] = s;
        return s;
    }

    /// <summary>Les canards de la pile s'envolent en tournant, puis disparaissent ; la pile repart de zéro.
    /// Pour le joueur qui regarde par ses propres yeux : le son seul (rien ne lui tombe devant le visage).</summary>
    void FlyAway(Stack s)
    {
        FlyAwayCount++;
        var head = s.P.HeadPos;
        bool show = !IsViewer(s.P);
        var mm = s.Mm.Multimesh;
        for (int i = 0; show && i < s.Pop.Count; i++)
        {
            var from = s.Root.GlobalTransform * mm.GetInstanceTransform(i);
            var d = NewDuck();
            var n = new FxNode { Duration = 1.9f };
            AddChild(n);
            n.GlobalTransform = from;
            n.AddChild(d);
            var v = new Vector3(rng.RandfRange(-1.6f, 1.6f), rng.RandfRange(2.2f, 3.6f), rng.RandfRange(-1.6f, 1.6f));
            var spin = new Vector3(rng.RandfRange(-9f, 9f), rng.RandfRange(-6f, 6f), rng.RandfRange(-9f, 9f));
            var pos = from.Origin;
            float floor = s.P.FloorY + 0.03f;
            bool landed = false;
            double last = GameClock.Now;
            n.Tick = (nd, k) =>
            {
                // chute libre, rebonds amortis sur le sol, petit couinement au premier contact
                float dt = Mathf.Clamp((float)(GameClock.Now - last), 0f, 0.05f);
                last = GameClock.Now;
                v.Y -= 9.8f * dt;
                pos += v * dt;
                if (pos.Y < floor && v.Y < 0f)
                {
                    pos.Y = floor;
                    v = new Vector3(v.X * 0.6f, -v.Y * 0.45f, v.Z * 0.6f);
                    spin *= 0.5f;
                    if (!landed) { landed = true; AudioDirector.Current?.Play3D(Variant("gag_pouet"), pos, -9f, rng.RandfRange(1.15f, 1.4f), 0.05f); }
                }
                nd.GlobalPosition = pos;
                nd.Rotation += spin * dt;
                nd.Scale = Vector3.One * DuckScale * (k < 0.82f ? 1f : Mathf.Lerp(1f, 0.01f, (k - 0.82f) / 0.18f));
            };
        }
        s.Pop.Clear();
        mm.VisibleInstanceCount = 0;
        AudioDirector.Current?.Play3D("gag_boing", head + Vector3.Up * 0.2f, 0f, rng.RandfRange(0.95f, 1.08f));
        // trombone après le gonflement et le dégonflement de la tête : les sons du K.O. se suivent au lieu de s'empiler
        if (s.Count >= 3) Later(G.TromboneDelay, () => AudioDirector.Current?.Play3D("gag_trombone", head, 1f, 1f, 0.5f));
        s.Count = 0;
    }

    void OnRoundStarted(int n)
    {
        ClearWallPaint();
        // Les piles durent tout le match (on voit de loin qui « est en feu ») ; un nouveau match repart de zéro.
        if (n > 1) return;
        foreach (var s in stacks.Values)
        {
            s.Pop.Clear();
            s.Mm.Multimesh.VisibleInstanceCount = 0;
            s.Count = 0;
        }
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        foreach (var s in stacks.Values)
        {
            if (!IsInstanceValid(s.P)) { s.Root.Visible = false; continue; }
            // Positionnée même masquée : à l'envol, les canards partent bien de la tête.
            s.Root.Visible = s.Pop.Count > 0 && !IsViewer(s.P) && !s.P.IsGhost;
            // Ressort amorti : la pile penche à l'opposé du mouvement de la tête, puis revient en oscillant.
            var hv = s.P.HeadVelocity;
            var push = new Vector2(-hv.X, -hv.Z) * G.SwayPush;
            var acc = push * G.SwayStiffness * 0.1f - s.Tilt * G.SwayStiffness - s.TiltVel * G.SwayDamping;
            s.TiltVel += acc * dt;
            s.Tilt += s.TiltVel * dt;
            if (s.Tilt.Length() > G.SwayMax) s.Tilt = s.Tilt.Normalized() * G.SwayMax;
            var gaze = s.P.Gaze;
            float yaw = Mathf.Atan2(-gaze.X, -gaze.Z);
            s.Root.GlobalPosition = s.P.HeadPos + Vector3.Up * G.TrophyHeadOffset;
            s.Root.Rotation = Vector3.Zero;
            s.Root.Scale = Vector3.One * DuckScale;
            var mm = s.Mm.Multimesh;
            mm.VisibleInstanceCount = s.Pop.Count;
            for (int i = 0; i < s.Pop.Count; i++)
            {
                // écart proportionnel à la taille (repère local mis à l'échelle) : les canards s'empilent sans s'interpénétrer
                float h = i * G.TrophySpacing;
                // inclinaison qui croît avec la hauteur : la pile se courbe comme une tour molle
                var off = new Vector3(s.Tilt.X, 0f, s.Tilt.Y) * (h + 0.02f * i * i);
                if (off.Length() > 0.12f * (i + 1)) off = off.Normalized() * 0.12f * (i + 1);   // déport borné
                var basis = Basis.FromEuler(new Vector3(s.Tilt.Y * 0.6f, yaw + (i % 2 == 0 ? 0.12f : -0.12f), -s.Tilt.X * 0.6f)).Scaled(Vector3.One * s.Pop[i]);
                mm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(off.X, h, off.Z)));
            }
        }
    }

    static StandardMaterial3D DuckMat()
    {
        if (duckMat == null) { duckMat = FxKit.Flat(Colors.White); duckMat.VertexColorIsSrgb = true; }
        return duckMat;
    }

    static MeshInstance3D NewDuck()
    {
        duckMesh ??= BuildDuck();
        return new MeshInstance3D { Name = "Canard", Mesh = duckMesh, MaterialOverride = DuckMat(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>Un des trois enregistrements d'un son de gag (« gag_x », « gag_x_2 », « gag_x_3 »), pour ne pas lasser.</summary>
    string Variant(string name)
    {
        int v = rng.RandiRange(1, 3);
        return v == 1 ? name : name + "_" + v;
    }

    /// <summary>Canard en caoutchouc d'environ 15 cm (bec vers -Z), éclairage simulé dans les couleurs de sommet (un seul appel de dessin).</summary>
    public static ArrayMesh BuildDuck()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var jaune = new Color("ffd23a");
        var bec = new Color("ff7a1a");
        var noir = new Color("15151a");
        Ellipsoid(st, new Vector3(0, 0.045f, 0.005f), new Vector3(0.07f, 0.048f, 0.085f), jaune, 12, 7);
        Ellipsoid(st, new Vector3(0, 0.068f, 0.07f), new Vector3(0.03f, 0.03f, 0.03f), jaune, 8, 5);      // queue relevée
        Ellipsoid(st, new Vector3(0, 0.112f, -0.042f), new Vector3(0.043f, 0.043f, 0.043f), jaune, 10, 6); // tête
        Ellipsoid(st, new Vector3(0, 0.104f, -0.088f), new Vector3(0.027f, 0.011f, 0.028f), bec, 8, 4);    // bec
        Ellipsoid(st, new Vector3(0.026f, 0.124f, -0.072f), new Vector3(0.008f, 0.009f, 0.006f), noir, 6, 4);
        Ellipsoid(st, new Vector3(-0.026f, 0.124f, -0.072f), new Vector3(0.008f, 0.009f, 0.006f), noir, 6, 4);
        Ellipsoid(st, new Vector3(0.06f, 0.055f, 0.01f), new Vector3(0.014f, 0.03f, 0.05f), jaune.Darkened(0.06f), 8, 4); // ailes
        Ellipsoid(st, new Vector3(-0.06f, 0.055f, 0.01f), new Vector3(0.014f, 0.03f, 0.05f), jaune.Darkened(0.06f), 8, 4);
        return st.Commit();
    }

    static void Ellipsoid(SurfaceTool st, Vector3 c, Vector3 r, Color col, int seg, int rings)
    {
        var light = new Vector3(0.35f, 0.85f, -0.4f).Normalized();
        Vector3 P(int i, int j, out Vector3 n)
        {
            float th = Mathf.Pi * j / rings, ph = Mathf.Tau * i / seg;
            n = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
            return c + new Vector3(n.X * r.X, n.Y * r.Y, n.Z * r.Z);
        }
        void V(int i, int j)
        {
            var p = P(i, j, out var n);
            float k = 0.62f + 0.38f * Mathf.Max(n.Dot(light), 0f) + 0.08f * n.Y;
            st.SetColor(new Color(col.R * k, col.G * k, col.B * k));
            st.SetNormal(n);
            st.AddVertex(p);
        }
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < seg; i++)
            {
                V(i, j); V(i + 1, j); V(i + 1, j + 1);
                V(i, j); V(i + 1, j + 1); V(i, j + 1);
            }
    }

    // ---------- Onomatopées ----------

    void OnHit(Player victim, Player? by, Ball ball, Vector3 at)
    {
        // La touche qui met K.O. n'a ni « bonk » ni mot : le K.O. a déjà ses sons et sa tête-baudruche.
        if (!G.HitWordsOnKo && IsInstanceValid(victim) && victim.Hearts <= 0) return;
        AudioDirector.Current?.Play3D(Variant("gag_bonk"), at, -9f, rng.RandfRange(0.95f, 1.08f), 0.08f);
        if (IsViewer(victim) || G.HitWords.Length == 0) return;  // pas de texte collé au casque de la victime
        // distance mesurée au milieu de la montée du mot, pas au point d'impact
        var mid = at + Vector3.Up * 0.5f;
        foreach (var p in Player.All) if (IsViewer(p) && p.HeadPos.DistanceTo(mid) < G.HitWordMinDistance) return;
        HitWordCount++;
        var word = G.HitWords[rng.RandiRange(0, G.HitWords.Length - 1)];
        var col = FxKit.TeamColor(by?.Team).Lightened(0.25f);
        // En vue TV/PC, le mot grandit avec la distance à la caméra pour rester lisible ; en casque, taille fixe.
        float far = 1f;
        var cam = Main.VrActive || !IsInsideTree() ? null : GetViewport()?.GetCamera3D();
        if (cam != null) far = Mathf.Clamp(cam.GlobalPosition.DistanceTo(at) / G.HitWordTvRefDistance, 1f, G.HitWordTvMaxScale);
        var l = FxKit.MakeLabel(word, col, 128, G.HitWordPixel * far, 32);
        l.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        l.NoDepthTest = !Main.VrActive;   // en casque, le mot reste derrière les murs (pas de position trahie, stéréo juste)
        l.RenderPriority = 10;
        var n = new FxNode { Duration = G.HitWordSeconds };
        AddChild(n);
        var start = at + Vector3.Up * 0.3f;
        n.GlobalPosition = start;
        n.AddChild(l);
        float tilt = rng.RandfRange(-0.25f, 0.25f);
        n.Tick = (nd, k) =>
        {
            // jaillit (0 → 1,3 en 0,12 s), se pose, monte et s'efface
            float s = k < 0.15f ? Mathf.Lerp(0.2f, 1.3f, k / 0.15f) : k < 0.3f ? Mathf.Lerp(1.3f, 1f, (k - 0.15f) / 0.15f) : 1f;
            nd.GlobalPosition = start + Vector3.Up * (0.35f * k);
            l.Scale = Vector3.One * s;
            l.RotationDegrees = new Vector3(0, 0, Mathf.RadToDeg(tilt));
            float a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
            l.Modulate = new Color(col.R, col.G, col.B, a);
            l.OutlineModulate = new Color(0.03f, 0.03f, 0.05f, a);
        };
    }

    // ---------- Taches sur les murs ----------

    void OnBounced(Ball ball, Vector3 at, Vector3 normal, float speed)
    {
        if (speed < G.WallPaintMinSpeed || Mathf.Abs(normal.Y) > 0.6f) return;   // sols et dessus de blocs : pas de tache
        if (!IsInstanceValid(ball) || ball.LastThrower == null || !OnFixedDecor(at)) return;
        var mat = PaintMat(ball.LastThrower.Team, rng.RandiRange(0, 3));
        float k = Mathf.Clamp((speed - 6f) / 12f, 0f, 1f);
        float size = Mathf.Lerp(G.WallPaintSizeMin, G.WallPaintSizeMax, k);
        var mi = new MeshInstance3D { Name = "TacheMur", Mesh = new QuadMesh { Size = new Vector2(size, size) }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        paintRoot.AddChild(mi);
        var n = normal.Normalized();
        var up = Mathf.Abs(n.Y) > 0.95f ? Vector3.Forward : Vector3.Up;
        var basis = Basis.LookingAt(-n, up) * new Basis(Vector3.Forward, rng.Randf() * Mathf.Tau);
        mi.GlobalTransform = new Transform3D(basis, at + n * 0.012f);
        wallPaints.Add(mi);
        while (wallPaints.Count > G.WallPaintMax) { if (IsInstanceValid(wallPaints[0])) wallPaints[0].QueueFree(); wallPaints.RemoveAt(0); }
        // la tache « claque » : petite surépaisseur qui se résorbe
        var pop = new FxNode { Duration = 0.18f };
        AddChild(pop);
        pop.Tick = (_, t) => { if (IsInstanceValid(mi)) mi.Scale = Vector3.One * Mathf.Lerp(1.25f, 1f, t); };
        AudioDirector.Current?.Play3D(Variant("gag_ploc"), at, -4f, rng.RandfRange(0.9f, 1.2f), 0.06f);
    }

    readonly Dictionary<int, StandardMaterial3D> paintMats = new();

    /// <summary>Matériaux partagés (équipe × 4 formes) : 8 au plus, quel que soit le nombre de taches.</summary>
    StandardMaterial3D PaintMat(Team team, int variant)
    {
        int key = (int)team * 4 + variant;
        if (paintMats.TryGetValue(key, out var m)) return m;
        m = FxKit.Flat(TeamColors.Of(team), true);
        m.AlbedoTexture = FxKit.Splash(variant);
        m.RenderPriority = 1;
        return paintMats[key] = m;
    }

    /// <summary>Point de contact sur un couvert fixe de la carte (pas un choc entre balles ni un décor mobile). Sans arène (tests) : accepté.</summary>
    static bool OnFixedDecor(Vector3 at)
    {
        var a = Arena.Current;
        if (a == null) return true;
        const float m = 0.08f;
        foreach (var b in a.Solids)
            if (at.X >= b.Min.X - m && at.X <= b.Max.X + m && at.Z >= b.Min.Y - m && at.Z <= b.Max.Y + m
                && at.Y >= b.Bottom - m && at.Y <= b.Height + m)
                return true;
        return false;
    }

    /// <summary>Le porteur du casque voit sa récompense : un canard jaillit de sa main droite, couine et file vers le haut.</summary>
    void HandReward(Player p)
    {
        var d = NewDuck();
        var n = new FxNode { Duration = 0.9f };
        AddChild(n);
        var hand = p.Hands[1].Origin;
        var fwd = new Vector3(p.Gaze.X, 0f, p.Gaze.Z).Normalized();
        var start = hand + fwd * 0.12f + Vector3.Up * 0.05f;
        n.GlobalPosition = start;
        n.AddChild(d);
        float yaw = Mathf.Atan2(-fwd.X, -fwd.Z) + Mathf.Pi;   // bec tourné vers le joueur
        n.Tick = (nd, k) =>
        {
            // reste petit (≤ 1,1 × 15 cm) : la main peut être devant le visage
            float s = k < 0.25f ? Mathf.Lerp(0.2f, 1.1f, k / 0.25f) : k < 0.6f ? 1f : Mathf.Lerp(1f, 0.01f, (k - 0.6f) / 0.4f);
            nd.Scale = Vector3.One * s;
            nd.GlobalPosition = start + Vector3.Up * (k < 0.6f ? 0.08f * k : 0.05f + 1.2f * (k - 0.6f) * (k - 0.6f) * 6f);
            nd.Rotation = new Vector3(0, yaw + 0.4f * Mathf.Sin(k * 14f), 0);
        };
    }

    /// <summary>Sons de la tête-baudruche seuls, pour la victime qui regarde par ses propres yeux.</summary>
    void BalloonSoundsOnly(Player v)
    {
        BalloonCount++;
        var where = v.HeadPos;
        Later(G.BalloonSoundDelay, () => AudioDirector.Current?.Play3D("gag_gonfle", where, -6f, rng.RandfRange(0.95f, 1.08f), 0.1f));
        Later(G.BalloonSeconds * G.BalloonSolidPart + 0.15f, () => AudioDirector.Current?.Play3D("gag_pfff", where, -6f, rng.RandfRange(0.95f, 1.1f)));
    }

    /// <summary>Tête-baudruche : la tête de la victime gonfle en couinant (rebond élastique), tremble, puis se dégonfle
    /// en pétaradant. Os de la tête seulement (<see cref="AvatarBody.HeadInflate"/>) : jamais pour le joueur qui regarde.</summary>
    void HeadBalloon(Player v)
    {
        var body = v.GetNodeOrNull<AvatarBody>("Avatar");
        if (body != null && !inflating.Add(body)) return;   // déjà en train de gonfler
        BalloonCount++;
        var where = v.HeadPos;
        Later(G.BalloonSoundDelay, () => AudioDirector.Current?.Play3D("gag_gonfle", where, -3f, rng.RandfRange(0.95f, 1.08f), 0.1f));
        if (body == null) return;
        body.HoldSolid = true;   // opaque pendant le gonflement : la TV lit la tête, pas une bulle de verre
        var n = new FxNode { Duration = Mathf.Max(G.BalloonSeconds, 0.3f) };
        AddChild(n);
        bool pfff = false;
        float big = Mathf.Max(G.BalloonScale, 1f);
        n.Tick = (_, k) =>
        {
            if (!IsInstanceValid(body)) return;
            float e;
            if (k < 0.22f) { float u = k / 0.22f; e = Mathf.Lerp(1f, big, u * u * (3f - 2f * u)) + Mathf.Sin(u * 18f) * u * (1f - u); }   // rebond nul aux deux bouts : pas de saut de taille
            else if (k < 0.62f) e = big * (1f + 0.04f * Mathf.Sin(k * 70f));            // tient, tremble
            else
            {
                if (!pfff) { pfff = true; AudioDirector.Current?.Play3D("gag_pfff", v.HeadPos, -4f, rng.RandfRange(0.95f, 1.1f)); }
                float u = (k - 0.62f) / 0.38f;
                e = Mathf.Lerp(big, 1f, u) + 0.12f * Mathf.Sin(u * 40f) * (1f - u);   // se vide en frétillant
            }
            body.HeadInflate = k >= 0.999f ? 1f : Mathf.Max(e, 0.6f);
            body.HoldSolid = k < G.BalloonSolidPart;
        };
        n.TreeExiting += () =>
        {
            inflating.Remove(body);
            if (IsInstanceValid(body)) { body.HeadInflate = 1f; body.HoldSolid = false; }
        };
    }

    void ClearWallPaint()
    {
        foreach (var p in wallPaints) if (IsInstanceValid(p)) p.QueueFree();
        wallPaints.Clear();
    }
}
