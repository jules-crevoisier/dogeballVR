using System;
using Godot;

namespace LancerVR;

/// <summary>Cible ronde posée devant un mur : compte les balles lancées par le joueur et la précision (cm du centre).</summary>
public partial class Target : StaticBody3D
{
    public float Radius = 0.5f;
    public int Hits;
    public event Action<Target, Ball, float>? Struck; // distance au centre (m)

    StandardMaterial3D face = null!;
    double flashUntil;

    public static Target Create(Vector3 position, Vector3 facing, float radius)
    {
        var t = new Target { Name = "Cible", Radius = radius };
        t.Position = position;
        t.Build();
        t.LookAtFromPosition(position, position - facing, Vector3.Up); // la face (+Z local) regarde vers « facing »
        return t;
    }

    void Build()
    {
        PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0f };
        // Collision fine (comme la cible) : le balayage de la balle (Ball.Sweep) l'empêche de passer au travers.
        var shape = new CylinderShape3D { Radius = Radius, Height = 0.06f };
        AddChild(new CollisionShape3D { Shape = shape, RotationDegrees = new Vector3(90, 0, 0) });

        // Émission toujours active (énergie à 0 au repos) : activer l'option au premier impact recompilerait le shader (à-coup).
        face = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.95f, 0.93f), Roughness = 0.6f,
            EmissionEnabled = true, Emission = new Color(0.4f, 1f, 0.9f), EmissionEnergyMultiplier = 0f,
        };
        AddChild(Disc(Radius, 0.06f, face, 0f));
        var red = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.22f, 0.16f), Roughness = 0.5f };
        var white = new StandardMaterial3D { AlbedoColor = new Color(0.97f, 0.97f, 0.95f), Roughness = 0.6f };
        AddChild(Disc(Radius * 0.8f, 0.064f, red, 0f));
        AddChild(Disc(Radius * 0.58f, 0.068f, white, 0f));
        AddChild(Disc(Radius * 0.36f, 0.072f, red, 0f));
        var core = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.85f, 0.3f), EmissionEnabled = true, Emission = new Color(1f, 0.7f, 0.2f), EmissionEnergyMultiplier = 0.6f };
        AddChild(Disc(Radius * 0.14f, 0.076f, core, 0f));
    }

    static MeshInstance3D Disc(float r, float h, Material m, float z) => new()
    {
        Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 40, Rings = 1 },
        MaterialOverride = m,
        RotationDegrees = new Vector3(90, 0, 0),
        Position = new Vector3(0, 0, z),
    };

    public void Hit(Ball ball)
    {
        if (ball.LastThrower != Ball.By.Player) return;
        // Point de contact du balayage si la balle arrivait vite (après le pas, elle est déjà repartie).
        var at = Lancer.Now - ball.SweepImpactAt < 0.05 ? ball.SweepImpact : ball.GlobalPosition;
        var local = ToLocal(at);
        if (local.Z < -0.04f) return; // touchée par le dos : ne compte pas
        ball.LastThrower = Ball.By.Nobody; // un seul point par lancer
        float off = new Vector2(local.X, local.Y).Length();
        Hits++;
        flashUntil = Lancer.Now + 0.35;
        ball.Play(Sfx.Ding, off < Radius * 0.36f ? -2f : -8f, off < Radius * 0.36f ? 1.2f : 1f);
        Struck?.Invoke(this, ball, off);
    }

    public override void _Process(double delta)
    {
        bool flash = Lancer.Now < flashUntil;
        face.EmissionEnergyMultiplier = flash ? 1.5f : 0f;
    }
}
