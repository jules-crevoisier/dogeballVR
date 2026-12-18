using System.Collections.Generic;
using Godot;

namespace LancerVR;

/// <summary>Le ballon : corps physique libre, ou tenu (cinématique) par une main ou par le partenaire.</summary>
public partial class Ball : RigidBody3D
{
    public enum State { Free, Pulled, Held, Partner }
    public enum By { Nobody, Player, Partner }

    public static readonly List<Ball> All = new();

    public State Mode { get; private set; } = State.Free;
    /// <summary>Main qui tient ou attire la balle.</summary>
    public VrHand? Holder { get; private set; }
    /// <summary>Dernier à avoir lancé la balle (pour les passes et les cibles).</summary>
    public By LastThrower { get; set; } = By.Nobody;
    public double ThrownAt { get; set; } = -10;
    public float ThrowSpeed { get; set; }
    public Vector3 ThrowOrigin { get; set; }
    /// <summary>Position à l'image précédente (balayage des attrapes).</summary>
    public Vector3 PreviousPosition { get; private set; }

    ShaderMaterial material = null!;
    AudioStreamPlayer3D voice = null!;
    BallTrail trail = null!;
    float highlight, highlightTarget, shownHighlight = -1f;
    static readonly StringName ParamHighlight = "highlight";
    double lastBump;

    // Attirée vers la main
    Vector3 pullFrom;
    float pullT;

    public static Ball Create(Vector3 position)
    {
        var ball = new Ball { Name = "Balle" };
        ball.Build();
        ball.Position = position;
        return ball;
    }

    void Build()
    {
        Mass = Tuning.BallMass;
        GravityScale = Tuning.Gravity;
        ContinuousCd = false; // la détection continue de Godot 4.3 fait perdre ~40 % de la hauteur de rebond : murs et cibles épais à la place
        FreezeMode = FreezeModeEnum.Kinematic;
        ContactMonitor = true;
        MaxContactsReported = 4;
        CanSleep = true;
        // L'air est calculé à part (BallFlight : traînée et effet) : pas d'amortissement linéaire du moteur.
        LinearDamp = 0f;
        LinearDampMode = DampMode.Replace;
        // La rotation s'use très peu en vol ; au sol, c'est la résistance au roulement (plus bas) qui arrête la balle.
        AngularDampMode = DampMode.Replace;
        AngularDamp = 0.05f;
        // Un ballon de hand est une coque (2/3·m·r²), pas une boule pleine (2/5) : compte pour l'effet gardé au rebond.
        Inertia = Vector3.One * (2f / 3f) * Tuning.BallMass * Tuning.BallRadius * Tuning.BallRadius;
        PhysicsMaterialOverride = new PhysicsMaterial { Bounce = Tuning.BallBounce, Friction = Tuning.BallFriction, Rough = false };
        AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = Tuning.BallRadius } });

        material = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/ball.gdshader") };
        var mesh = new MeshInstance3D
        {
            Name = "Rendu",
            Mesh = new SphereMesh { Radius = Tuning.BallRadius, Height = Tuning.BallRadius * 2f, RadialSegments = 40, Rings = 20 },
            MaterialOverride = material,
        };
        AddChild(mesh);

        voice = new AudioStreamPlayer3D { UnitSize = 3f, MaxPolyphony = 3, Bus = "Master" };
        AddChild(voice);

        trail = new BallTrail { TopLevel = true };
        AddChild(trail);

        BodyEntered += OnBodyEntered;
    }

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready() => PreviousPosition = GlobalPosition;

    /// <summary>Halo quand une main peut la prendre (proche ou visée).</summary>
    public void Highlight(float amount) => highlightTarget = Mathf.Max(highlightTarget, amount);

    public override void _Process(double delta)
    {
        highlight = Mathf.MoveToward(highlight, highlightTarget, (float)delta * 6f);
        highlightTarget = 0f;
        if (!Mathf.IsEqualApprox(highlight, shownHighlight)) { shownHighlight = highlight; material.SetShaderParameter(ParamHighlight, highlight); }
        trail.Feed(GlobalPosition, Mode == State.Free ? LinearVelocity.Length() : 0f, (float)delta);
    }

    /// <summary>Dernier contact rapide repéré par le balayage : point de contact sur le ballon et instant.</summary>
    public Vector3 SweepImpact { get; private set; }
    public double SweepImpactAt { get; private set; } = -10;

    Vector3 nudge;
    int nudgeLeft, nudgeTotal;
    SphereShape3D? sweepShape;

    /// <summary>Décale la balle en vol de <paramref name="shift"/>, réparti sur <paramref name="frames"/> images.</summary>
    public void Nudge(Vector3 shift, int frames)
    {
        nudge = shift;
        nudgeTotal = nudgeLeft = Mathf.Max(1, frames);
    }

    public override void _PhysicsProcess(double delta)
    {
        PreviousPosition = GlobalPosition;
        if (Mode != State.Free || Freeze) { nudgeLeft = 0; return; }
        if (nudgeLeft > 0)
        {
            // Recalage balayé : il s'arrête devant un obstacle au lieu de passer à travers.
            var step = nudge / nudgeTotal;
            var r = Cast(step);
            GlobalPosition += step * Mathf.Min(1f, r);
            nudgeLeft = r < 1f ? 0 : nudgeLeft - 1;
        }
        if (Sleeping) return;
        float dt = (float)delta;
        Sweep(dt);
        RollingResistance(dt);
        // Traînée et effet, appliqués au prochain pas de la physique.
        ApplyCentralForce(BallFlight.AirForce(LinearVelocity, AngularVelocity));
    }

    /// <summary>
    /// Balayage manuel : à plus de 8 cm par pas, la balle est avancée jusqu'au contact si un obstacle est sur sa route.
    /// Le moteur fait alors le rebond sans enfoncement, donc sans perte (la détection continue de Godot 4.3, elle,
    /// mange ~40 % de la hauteur de rebond). Les cibles et les poteaux, fins, ne sont pas traversés.
    /// </summary>
    void Sweep(float dt)
    {
        var motion = LinearVelocity * dt;
        if (motion.Length() < 0.08f) return;
        var r = CastMotion(motion, out _);
        if (r >= 1f) return;
        // Avance jusqu'au contact (fraction sûre), puis colle la balle à la surface (2 mm d'enfoncement) d'après le point
        // et la normale du contact : le moteur crée alors le contact à ce pas-ci et fait le rebond complet. Sans ça, le
        // pas suivant enfoncerait la balle de v·dt (et un centre passé sous la surface d'une boîte n'est plus repoussé).
        GlobalPosition += motion * r;
        if (RestContact(out var point, out var normal))
        {
            GlobalPosition = point + normal * (Tuning.BallRadius - 0.002f);
            SweepImpact = point;
            SweepNormal = normal;
        }
        else
        {
            SweepImpact = GlobalPosition + motion.Normalized() * Tuning.BallRadius;
            SweepNormal = -motion.Normalized();
        }
        SweepImpactAt = Lancer.Now;
    }

    /// <summary>Normale de la surface touchée lors du dernier balayage (vers la balle).</summary>
    public Vector3 SweepNormal { get; private set; } = Vector3.Up;

    SphereShape3D? restShape;

    /// <summary>Point de contact et normale avec l'obstacle le plus proche (sphère élargie de 4 mm).</summary>
    bool RestContact(out Vector3 point, out Vector3 normal)
    {
        restShape ??= new SphereShape3D { Radius = Tuning.BallRadius + 0.004f };
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = restShape, Transform = GlobalTransform, CollisionMask = CollisionMask,
            Exclude = new Godot.Collections.Array<Rid> { GetRid() },
        };
        var info = GetWorld3D().DirectSpaceState.GetRestInfo(query);
        point = normal = Vector3.Zero;
        if (info.Count == 0) return false;
        point = info["point"].AsVector3();
        normal = info["normal"].AsVector3();
        if (normal.LengthSquared() < 1e-6f) return false;
        normal = normal.Normalized();
        return true;
    }

    float Cast(Vector3 motion) => motion.LengthSquared() < 1e-8f ? 1f : CastMotion(motion, out _);

    /// <summary>Fraction sûre du mouvement avant contact (1 = rien sur la route), et fraction du premier recouvrement.</summary>
    float CastMotion(Vector3 motion, out float unsafeFraction)
    {
        sweepShape ??= new SphereShape3D { Radius = Tuning.BallRadius };
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = sweepShape, Transform = GlobalTransform, Motion = motion, CollisionMask = CollisionMask,
            Exclude = new Godot.Collections.Array<Rid> { GetRid() },
        };
        var r = GetWorld3D().DirectSpaceState.CastMotion(query);
        unsafeFraction = r.Length >= 2 ? r[1] : 1f;
        return r.Length >= 2 ? r[0] : 1f;
    }

    /// <summary>Au sol, la balle qui roule ralentit (environ 0,4 m/s², parquet de salle).</summary>
    void RollingResistance(float dt)
    {
        var v = LinearVelocity;
        if (GlobalPosition.Y > Tuning.BallRadius + 0.01f || Mathf.Abs(v.Y) > 0.3f) return;
        var h = new Vector3(v.X, 0f, v.Z);
        float sp = h.Length();
        if (sp < 1e-3f) return;
        float k = Mathf.Max(0f, sp - 0.4f * dt) / sp;
        LinearVelocity = h * k + new Vector3(0f, v.Y, 0f);
        AngularVelocity *= k;
    }

    /// <summary>Appelé par la main à chaque image pendant le rappel. Vrai quand la balle est arrivée.</summary>
    public bool StepPull(Vector3 target, float delta)
    {
        pullT += delta / Mathf.Max(0.05f, Tuning.PullSeconds);
        float k = 1f - Mathf.Pow(1f - Mathf.Clamp(pullT, 0f, 1f), 2f); // départ vif, arrivée douce
        var p = pullFrom.Lerp(target, k);
        p += Vector3.Up * Mathf.Sin(k * Mathf.Pi) * 0.25f * Mathf.Min(1f, pullFrom.DistanceTo(target) / 3f); // petite courbe
        GlobalPosition = p;
        return pullT >= 1f;
    }

    /// <summary>Tenue ou attirée : la balle ne pousse plus rien (elle est déplacée hors de la physique).</summary>
    void Solid(bool on)
    {
        CollisionLayer = on ? 1u : 0u;
        CollisionMask = on ? 1u : 0u;
    }

    public void StartPull(VrHand hand)
    {
        Solid(false);
        Mode = State.Pulled;
        Holder = hand;
        Freeze = true;
        pullFrom = GlobalPosition;
        pullT = 0f;
        Play(Sfx.Whoosh, -6f);
    }

    public void TakeBy(VrHand hand)
    {
        Solid(false);
        Mode = State.Held;
        Holder = hand;
        FreezeMode = FreezeModeEnum.Kinematic;
        Freeze = true;
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
    }

    public void TakeByPartner()
    {
        Solid(false);
        Mode = State.Partner;
        Holder = null;
        FreezeMode = FreezeModeEnum.Kinematic;
        Freeze = true;
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        Play(Sfx.Catch, -4f);
    }

    /// <summary>Remet la balle libre avec une vitesse (lancer, lâcher, renvoi du partenaire).</summary>
    public void Launch(Vector3 velocity, Vector3 spin, By by, double now)
    {
        Solid(true);
        Mode = State.Free;
        Holder = null;
        Freeze = false;
        Sleeping = false;
        LinearVelocity = velocity;
        AngularVelocity = spin;
        LastThrower = by;
        ThrownAt = now;
        ThrowSpeed = velocity.Length();
        ThrowOrigin = GlobalPosition;
        if (velocity.Length() > 4f) Play(Sfx.Whoosh, Mathf.Lerp(-14f, -4f, Mathf.Clamp((velocity.Length() - 4f) / 12f, 0f, 1f)));
    }

    /// <summary>Remise en place (bouton A/X) : libre, immobile.</summary>
    /// <summary>Nombre de remises en place (A/X, sortie de salle) : une balle téléportée n'est plus « celle qui vient de frôler la main ».</summary>
    public int Resets { get; private set; }

    public void Reset(Vector3 position)
    {
        Resets++;
        Holder?.Forget(this);
        Solid(true);
        Mode = State.Free;
        Holder = null;
        Freeze = false;
        GlobalPosition = position;
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        LastThrower = By.Nobody;
        PreviousPosition = position;
        trail.Clear();
    }

    /// <summary>La balle touche quelque chose (sol, mur, cible, partenaire) : pour la trace du tir.</summary>
    public static event System.Action<Ball, Node>? Contact;

    void OnBodyEntered(Node body)
    {
        Contact?.Invoke(this, body);
        if (body is Target target) target.Hit(this);
        double now = Time.GetTicksMsec() / 1000.0;
        float speed = LinearVelocity.Length();
        if (speed < 0.6f || now - lastBump < 0.06) return;
        lastBump = now;
        Play(Sfx.Bounce, Mathf.Lerp(-22f, 0f, Mathf.Clamp(speed / 12f, 0f, 1f)), Mathf.Lerp(1.15f, 0.9f, Mathf.Clamp(speed / 12f, 0f, 1f)));
    }

    public void Play(AudioStream stream, float db, float pitch = 1f)
    {
        voice.Stream = stream;
        voice.VolumeDb = db;
        voice.PitchScale = pitch * (float)GD.RandRange(0.96, 1.04);
        voice.Play();
    }
}
