using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Canette à lancer (BallKind.Can), crachée par un distributeur du Quartier. Elle se ramasse et se lance comme une
/// balle, mais ne retire jamais de cœur : la cible touchée est étourdie (« PSCHITT ! »). Secouée dans la main
/// (allers-retours rapides), elle vibre puis gicle à l'impact sur tous les adversaires proches ; gardée trop longtemps
/// secouée, elle explose dans la main de son porteur. Seule la simulation qui fait autorité (pas un casque client) la joue.
/// </summary>
public partial class Ball
{
    /// <summary>Une canette a giclé : canette, joueur visé (null pour un jet de zone ou une explosion en main),
    /// point d'impact, canette secouée, joueurs étourdis.</summary>
    internal static event Action<Ball, Player?, Vector3, bool, int>? CanBurst;
    /// <summary>Une secousse a compté (son et vibration) : canette, niveau 0..1.</summary>
    internal static event Action<Ball, float>? CanShaken;

    /// <summary>Secousse accumulée (0..1) ; à 1 la canette est secouée et le reste.</summary>
    public float Shake { get; private set; }
    public bool Shaken => Shake >= 1f;
    /// <summary>Instant d'apparition (durée de vie d'une canette libre).</summary>
    public double CanBorn;
    /// <summary>Joueur à qui la canette sera apportée (il ne marche pas : Test 2 m, salon), sinon null.</summary>
    public Player? CanFor;
    /// <summary>Couleur de la canette (tirée à l'apparition).</summary>
    public Color CanColor = new("e8412c");

    /// <summary>Couleurs des canettes (les mêmes que celles des distributeurs).</summary>
    internal static readonly Color[] CanPalette = { new("e8412c"), new("f4c430"), new("2e86de"), new("3fae5a"), new("f2612d") };
    static int canSerial;

    double shakenSince = -1, nextBuzz, nextHiss, spawnedAt = GameClock.Now;
    Vector3 lastHand, shakeDir;
    bool handKnown;

    /// <summary>Ajoute une secousse (une détection d'aller-retour, ou le test).</summary>
    internal void AddShake(float amount)
    {
        if (Kind != BallKind.Can || Shaken) return;
        Shake = Mathf.Min(1f, Shake + amount);
        pop = 1f;
        if (Shaken)
        {
            shakenSince = Now;
            nextBuzz = Now + 0.3;
            // prête : « clac » net et double vibration pleine, pour qu'on sache qu'il faut lancer
            AudioDirector.Current?.Play3D("bouclier_eclat", GlobalPosition, 0f, 1.6f, 0.03f);
            if (Holder is { IsHuman: true } h)
            {
                Haptics.Sink?.Invoke((int)HolderHand, 1f, 0.07f);
                GetTree()?.CreateTimer(0.12).Connect("timeout", Callable.From(() => Haptics.Sink?.Invoke((int)HolderHand, 1f, 0.07f)));
            }
        }
        CanShaken?.Invoke(this, Shake);
    }

    void TickCan(float dt)
    {
        var C = Tuning.C.Can;
        // La mèche ne court que dans une main : lâchée, elle se met en pause (pas de remise à zéro gratuite), mais la
        // reprise laisse toujours au moins Can.RegrabGrace s pour lancer.
        if (State != BallState.Held || Holder == null)
        {
            handKnown = false;
            if (Shaken) shakenSince = Math.Max(shakenSince + dt, Now - Math.Max(C.BurstAfter - C.RegrabGrace, 0f));
            UpdateCanHint();
            return;
        }
        if (!Holder.IsHuman) BotShake(C.ShakeGain);
        var hand = Holder.HandPos(HolderHand);
        if (handKnown && dt > 1e-4f)
        {
            var v = (hand - lastHand) / dt;
            if (v.Length() > C.ShakeSpeed)
            {
                var dir = v.Normalized();
                if (shakeDir != Vector3.Zero && dir.Dot(shakeDir) < -0.3f) AddShake(C.ShakeGain);
                shakeDir = dir;
            }
            else if (!Shaken) Shake = Mathf.Max(0f, Shake - C.ShakeDecay * dt);
        }
        lastHand = hand; handKnown = true;
        UpdateCanHint();
        if (!Shaken) return;
        // Secouée : la main vibre de plus en plus fort jusqu'à l'explosion.
        float k = Mathf.Clamp((float)(Now - shakenSince) / Mathf.Max(C.BurstAfter, 0.1f), 0f, 1f);
        if (Now >= nextBuzz)
        {
            nextBuzz = Now + Mathf.Lerp(0.25f, 0.08f, k);
            if (Holder.IsHuman) Haptics.Sink?.Invoke((int)HolderHand, C.HapticShake * (0.35f + 0.65f * k), C.HapticPulse);
        }
        if (Now >= nextHiss)
        {
            // sifflement continu qui accélère et monte : l'explosion approche
            nextHiss = Now + Mathf.Lerp(0.45f, 0.12f, k);
            AudioDirector.Current?.Play3D("gag_pschitt_2", GlobalPosition, Mathf.Lerp(-16f, -7f, k), Mathf.Lerp(1.5f, 2.1f, k), 0.05f);
        }
        if (k >= 1f) BurstInHand();
    }

    /// <summary>Touche d'une canette sur un joueur (corps ou main) : étourdissement, jamais de cœur perdu.</summary>
    void CanSplash(Player victim, Vector3 at)
    {
        if (Shaken) { BurstAt(at, LastThrower, victim); return; }
        if (!Splash(victim, Tuning.C.Can.Stun))
        {
            // encore immunisée : la canette rebondit sur elle au lieu de gicler pour rien
            State = BallState.Loose;
            Velocity = -Velocity * 0.25f + Vector3.Up * 1.2f;
            return;
        }
        CanBurst?.Invoke(this, victim, at, false, 1);
        Despawn();
    }

    /// <summary>
    /// Étourdit une victime de canette et la marque « aspergée » : contrairement à l'étourdissement d'une attrape, les
    /// bots du lanceur peuvent la viser tout de suite (c'est la récompense). Puis Can.Immunity s sans nouvelle canette.
    /// </summary>
    static bool Splash(Player p, float seconds)
    {
        double now = Now;
        if (now < p.CanImmuneUntil) return false;
        // aspergée, la cible lâche sa balle : l'échange bascule vraiment
        p.DropBall();
        p.ApplyStun(seconds);
        p.SplashedUntil = now + seconds;
        p.CanImmuneUntil = now + seconds + Tuning.C.Can.Immunity;
        return true;
    }

    /// <summary>Canette secouée qui touche quelque chose : jet de mousse sur tous les adversaires du lanceur dans le rayon.</summary>
    void BurstAt(Vector3 at, Player? by, Player? victim = null)
    {
        var C = Tuning.C.Can;
        int n = 0;
        foreach (var p in Player.All)
        {
            if (p.IsGhost || p.Invulnerable || p == by || (by != null && p.Team == by.Team)) continue;
            // le jet ne traverse ni les couverts ni les murs
            // distance au sol (XZ) : une canette qui éclate par terre gicle sur les jambes, pas seulement au torse
            var d = p.Torso - at;
            bool near = new Vector2(d.X, d.Z).Length() <= C.ShakenRadius && at.Y >= p.FloorY - 0.3f && at.Y <= p.HeadPos.Y + 0.5f;
            if (p != victim && (!near ||
                Arena.Current != null && !Arena.Current.LineOfSight(at + Vector3.Up * 0.1f, p.Torso))) continue;
            if (Splash(p, C.ShakenStun)) n++;
        }
        CanBurst?.Invoke(this, victim, at, true, n);
        Despawn();
    }

    // Un bot sur trois secoue sa canette avant de la lancer : on subit aussi la version qui gicle.
    bool botShakeDecided, botShakes;
    double botNextShake;

    void BotShake(float gain)
    {
        if (!botShakeDecided) { botShakeDecided = true; botShakes = (canSerialOf(this) % 3) == 0; botNextShake = Now + 0.3; }
        if (!botShakes || Shaken || Now < botNextShake) return;
        botNextShake = Now + 0.16;
        AddShake(gain);
    }

    static int canSerialOf(Ball b) => (int)(b.GetInstanceId() % 1000003);

    /// <summary>Gardée trop longtemps secouée : elle explose dans la main du porteur, qui est étourdi.</summary>
    void BurstInHand()
    {
        var who = Holder!;
        var at = GlobalPosition;
        who.ApplyStun(Tuning.C.Can.ShakenStun);
        // puni comme une victime : les bots adverses en profitent
        who.SplashedUntil = Now + Tuning.C.Can.ShakenStun;
        who.CanImmuneUntil = Now + Tuning.C.Can.ShakenStun + Tuning.C.Can.Immunity;
        CanBurst?.Invoke(this, who, at, true, 1);
        Despawn();
    }

    /// <summary>Canette secouée en vol qui frappe un mur ou le sol : elle gicle sur place.</summary>
    void CanImpact(Vector3 at)
    {
        if (Shaken && State == BallState.Flying) BurstAt(at, LastThrower);
    }

    static readonly System.Collections.Generic.Dictionary<Color, ArrayMesh> canMeshes = new();
    /// <summary>Canette de 33 cl (6,6 × 12 cm) : corps de couleur, bande blanche, couvercles alu (couleurs de sommet).</summary>
    internal static ArrayMesh CanMesh(Color body)
    {
        if (canMeshes.TryGetValue(body, out var cached)) return cached;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int seg = 16;
        const float r = 0.033f, h = 0.06f;
        var alu = new Color(0.62f, 0.63f, 0.66f);
        var band = new Color(0.96f, 0.95f, 0.9f);
        for (int i = 0; i < seg; i++)
        {
            float a0 = Mathf.Tau * i / seg, a1 = Mathf.Tau * (i + 1) / seg;
            var p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
            var p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
            var n0 = p0.Normalized(); var n1 = p1.Normalized();
            for (int b = 0; b < 3; b++)
            {
                float y0 = -h + b * 2 * h / 3, y1 = y0 + 2 * h / 3;
                var c = b == 1 ? band : body;
                void V(Vector3 p, Vector3 n) { st.SetColor(c); st.SetNormal(n); st.AddVertex(p); }
                V(p0 + Vector3.Up * y0, n0); V(p1 + Vector3.Up * y1, n1); V(p1 + Vector3.Up * y0, n1);
                V(p0 + Vector3.Up * y0, n0); V(p0 + Vector3.Up * y1, n0); V(p1 + Vector3.Up * y1, n1);
            }
            void L(Vector3 p, Vector3 n) { st.SetColor(alu); st.SetNormal(n); st.AddVertex(p); }
            L(Vector3.Up * h, Vector3.Up); L(p0 + Vector3.Up * h, Vector3.Up); L(p1 + Vector3.Up * h, Vector3.Up);
            L(Vector3.Down * h, Vector3.Down); L(p1 + Vector3.Down * h, Vector3.Down); L(p0 + Vector3.Down * h, Vector3.Down);
        }
        var mesh = st.Commit();
        canMeshes[body] = mesh;
        return mesh;
    }

    /// <summary>Visuel de la canette : maillage à l'échelle Can.Scale, qui tremble une fois secouée.</summary>
    void BuildCanVisual()
    {
        canMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Roughness = 0.3f, Metallic = 0.45f,
            EmissionEnabled = true, Emission = CanColor, EmissionEnergyMultiplier = 0f,
        };
        var mesh = new MeshInstance3D
        {
            Name = "Canette", Mesh = CanMesh(CanColor), Scale = Vector3.One * Tuning.C.Can.Scale,
            MaterialOverride = canMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mesh); bodyNode = mesh;
        // consigne au-dessus de la canette tenue : « SECOUE ! » puis « LANCE ! » (lisible au casque, près de la main)
        canHint = new Label3D
        {
            Name = "Consigne", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
            FontSize = 64, OutlineSize = 14, PixelSize = 0.0011f, Position = Vector3.Up * 0.16f, Visible = false,
            Modulate = Colors.White, OutlineModulate = new Color(0.08f, 0.06f, 0.1f),
        };
        AddChild(canHint);
    }

    Label3D? canHint;

    void UpdateCanHint()
    {
        if (canHint == null) return;
        bool held = State == BallState.Held && Holder is { IsHuman: true };
        canHint.Visible = held && Tuning.C.Can.HandHints;
        if (!canHint.Visible) return;
        // jauge : le pourcentage monte à chaque va-et-vient
        canHint.Text = Shaken ? "LANCE !" : Shake > 0.01f ? $"SECOUE !  {Mathf.RoundToInt(Shake * 100f)} %" : "SECOUE !";
        canHint.Modulate = Shaken ? new Color("ff5a3c") : new Color("ffd84a");
    }

    StandardMaterial3D? canMat;
    float pop;

    void UpdateCanVisual(float dt)
    {
        if (bodyNode == null) return;
        // lueur : pulse à la sortie (« ramasse-moi »), puis monte avec la secousse (jauge lisible dans la main)
        float age = (float)(Now - spawnedAt);
        float fresh = age < 2.5f ? 0.9f * (0.5f + 0.5f * Mathf.Sin(age * 9f)) * (1f - age / 2.5f) : 0f;
        // libre au sol : pulse doux tant que personne ne l'a prise (elle se repère de loin)
        if (State == BallState.Loose || State == BallState.Floating) fresh = Mathf.Max(fresh, 0.35f + 0.3f * Mathf.Sin(age * 5f));
        if (canMat != null) canMat.EmissionEnergyMultiplier = Mathf.Max(fresh, Shake * (Shaken ? 1.6f : 1.1f));
        pop = Mathf.MoveToward(pop, 0f, dt * 6f);
        bodyNode.Scale = Vector3.One * Tuning.C.Can.Scale * (1f + 0.25f * pop);
        if (State == BallState.Loose || State == BallState.Flying)
            bodyNode.Rotate(Vector3.Right.Rotated(Vector3.Up, 0.7f), dt * Mathf.Clamp(Velocity.Length() * 3f, 0f, 14f));
        if (Shaken)
        {
            float t = (float)Now * 47f;
            bodyNode.Position = new Vector3(Mathf.Sin(t) * 0.006f, Mathf.Sin(t * 1.3f) * 0.004f, Mathf.Cos(t * 0.9f) * 0.006f);
        }
    }
}

public partial class Player
{
    /// <summary>Aspergé par une canette jusqu'à cet instant : visable par les bots malgré l'étourdissement.</summary>
    public double SplashedUntil;
    /// <summary>Pas de nouvelle canette avant cet instant (évite d'enchaîner les étourdissements).</summary>
    public double CanImmuneUntil;
}
