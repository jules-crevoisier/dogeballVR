using System;
using Godot;
using DogeballVR.Gameplay;

namespace DogeballVR.Sandbox;

/// <summary>
/// Lanceur du bac à sable : une machine posée en face du joueur qui envoie une balle vers un point visé (poitrine, visage…).
/// Avant chaque tir, son anneau passe du gris au jaune puis au rouge en 1 s avec deux bips : le joueur sait quand fermer la main.
/// Tir adverse (équipe 1, peut toucher, peut être paré au palier 0) ou passe alliée (équipe 0, donne le palier 1 à la prise).
/// La trajectoire est calculée avec la même gravité et le même freinage que la vraie balle (<see cref="Solve"/>).
/// </summary>
public partial class SandboxPitcher : Node3D
{
    /// <summary>Joueur fictif qui « lance » : jamais l'identifiant du joueur du bac à sable (0).</summary>
    public const int ShooterId = 7;
    /// <summary>Durée de l'annonce avant le tir (s).</summary>
    public const double WarnSeconds = 1.0;

    /// <summary>Point visé (monde), lu au moment du tir.</summary>
    public Func<Vector3> AimPoint { get; set; } = () => Vector3.Zero;
    /// <summary>Balle créée et lancée (le bac à sable la suit, la compte et la retire quand elle s'arrête).</summary>
    public event Action<Ball>? Pitched;

    /// <summary>Vitesse au départ (m/s).</summary>
    public float Speed { get; set; } = 10f;
    /// <summary>Vrai : passe d'un allié ; faux : tir adverse.</summary>
    public bool Pass { get; set; }
    /// <summary>Palier de la balle adverse (0 à 3).</summary>
    public int Charge { get; set; }
    /// <summary>Tir automatique toutes les <see cref="Interval"/> s ; sinon seulement sur demande.</summary>
    public bool Auto { get; set; } = true;
    public double Interval { get; set; } = 3.5;

    MeshInstance3D ring = null!;
    StandardMaterial3D ringMaterial = null!;
    double clock = 1.5, warnAt = -1;
    bool beepHalf;

    public override void _Ready()
    {
        var body = new MeshInstance3D
        {
            Name = "Socle", Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.3f, Height = 1.0f },
            MaterialOverride = Visual.Materials.Flat(new Color("2b3658")), Position = new Vector3(0, -0.75f, 0),
        };
        AddChild(body);
        var barrel = new MeshInstance3D
        {
            Name = "Canon", Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.2f, Height = 0.5f },
            MaterialOverride = Visual.Materials.Flat(new Color("1b2540")), RotationDegrees = new Vector3(90, 0, 0),
        };
        AddChild(barrel);
        ringMaterial = new StandardMaterial3D { AlbedoColor = new Color("647087"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        ring = new MeshInstance3D
        {
            Name = "Anneau", Mesh = new TorusMesh { InnerRadius = 0.2f, OuterRadius = 0.26f, Rings = 24, RingSegments = 8 },
            MaterialOverride = ringMaterial, RotationDegrees = new Vector3(90, 0, 0), Position = new Vector3(0, 0, 0.26f),
        };
        AddChild(ring);
    }

    /// <summary>Annonce puis tire dans 1 s (bouton « Lancer maintenant »).</summary>
    public void FireSoon()
    {
        if (warnAt < 0) { warnAt = 0; beepHalf = false; }
    }

    /// <summary>Annule l'annonce en cours et repart pour un intervalle complet (changement d'exercice).</summary>
    public void Cancel()
    {
        warnAt = -1;
        clock = 0;
        if (ringMaterial != null) ringMaterial.AlbedoColor = new Color("647087");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Visible) { warnAt = -1; ringMaterial.AlbedoColor = new Color("647087"); return; }
        clock += delta;
        if (Auto && warnAt < 0 && clock >= Interval - WarnSeconds) { warnAt = 0; beepHalf = false; }
        if (warnAt < 0) return;
        if (warnAt == 0) Audio.Sfx.Play(this, Audio.SfxKind.Countdown, GlobalPosition);
        warnAt += delta;
        if (!beepHalf && warnAt >= WarnSeconds / 2) { beepHalf = true; Audio.Sfx.Play(this, Audio.SfxKind.Countdown, GlobalPosition, 1.3f); }
        ringMaterial.AlbedoColor = warnAt < WarnSeconds / 2 ? new Color("ff9f1c") : new Color("ff2e63");
        if (warnAt < WarnSeconds) return;
        warnAt = -1;
        clock = 0;
        ringMaterial.AlbedoColor = new Color("647087");
        Fire();
    }

    /// <summary>Tire tout de suite vers <see cref="AimPoint"/>.</summary>
    public Ball Fire()
    {
        var from = GlobalPosition + GlobalBasis.Z * 0.4f;   // bouche du canon, côté joueur (+Z)
        int mode = Pass ? Ball.ModePass : 0;
        var ball = Ball.Create();
        GetTree().CurrentScene.AddChild(ball);
        ball.GlobalPosition = from;
        ball.MarkThrown(Pass ? 0 : 1, ShooterId);
        if (!Pass) for (int i = 0; i < Charge; i++) ball.AddCharge();
        var velocity = Solve(from, AimPoint(), Speed, mode);
        ball.Release(velocity, 0f, mode);
        Audio.Sfx.Play(this, Audio.SfxKind.Throw, from, Pass ? 1.35f : 1f);
        Pitched?.Invoke(ball);
        return ball;
    }

    /// <summary>
    /// Vitesse de départ pour passer par <paramref name="to"/> en partant de <paramref name="from"/> à <paramref name="speed"/> m/s, tir tendu
    /// (angle le plus bas). Même intégration que le moteur : gravité de la balle (×<see cref="Ball.GravityFactor"/> au tir, pleine en passe
    /// ou en cloche) et freinage linéaire v ← v·(1 − amort·dt) (amortissement de la balle + défaut du projet 0,1, sauf en passe).
    /// </summary>
    public static Vector3 Solve(Vector3 from, Vector3 to, float speed, int mode)
    {
        var flat = new Vector3(to.X - from.X, 0, to.Z - from.Z);
        float distance = flat.Length();
        if (distance < 0.05f) return (to - from).Normalized() * speed;
        var dir = flat / distance;
        float lo = Mathf.DegToRad(-30f), hi = Mathf.DegToRad(45f);
        for (int i = 0; i < 30; i++)
        {
            float mid = (lo + hi) / 2f;
            float miss = HeightAt(from, dir, distance, speed, mid, mode) - to.Y;
            if (miss < 0f) lo = mid; else hi = mid;
        }
        float angle = (lo + hi) / 2f;
        return dir * speed * Mathf.Cos(angle) + Vector3.Up * speed * Mathf.Sin(angle);
    }

    /// <summary>Hauteur de la balle quand elle a parcouru <paramref name="distance"/> m à l'horizontale (−inf si elle n'y arrive pas).</summary>
    public static float HeightAt(Vector3 from, Vector3 dir, float distance, float speed, float angle, int mode)
    {
        const float dt = 1f / 60f;
        float g = 9.8f * (mode == 0 ? Ball.GravityFactor : 1f);
        float damp = mode == 0 ? 0.2f : 0f;
        float h = speed * Mathf.Cos(angle), v = speed * Mathf.Sin(angle), x = 0f, y = from.Y;
        for (int i = 0; i < 600; i++)
        {
            v -= g * dt;
            float k = Mathf.Max(1f - damp * dt, 0f);
            h *= k;
            v *= k;
            float nx = x + h * dt, ny = y + v * dt;
            if (nx >= distance) return Mathf.Lerp(y, ny, (distance - x) / Mathf.Max(nx - x, 1e-5f));
            x = nx;
            y = ny;
            if (y < -5f) break;
        }
        return float.NegativeInfinity;
    }
}
