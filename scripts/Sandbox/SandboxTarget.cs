using System;
using Godot;
using DogeballVR.Gameplay;

namespace DogeballVR.Sandbox;

/// <summary>
/// Cible du bac à sable : un disque debout (lancer, effet) ou un anneau au sol (cloche). Une balle lancée par le joueur qui la traverse
/// compte une touche, avec l'écart au centre ; le disque s'allume un instant. Les anneaux peints donnent l'écart d'un coup d'œil (20, 40, 60 cm).
/// </summary>
public partial class SandboxTarget : Node3D
{
    public const float Radius = 0.6f;
    /// <summary>Rayon de l'anneau au sol (cloche) : plus large que la cible debout, la cloche se dose moins finement.</summary>
    public const float FloorRadius = 0.9f;
    /// <summary>Rayon de cette cible.</summary>
    public float Size => OnFloor ? FloorRadius : Radius;
    /// <summary>Joueur dont les balles comptent.</summary>
    public int PlayerId { get; set; }
    /// <summary>Vrai : anneau posé au sol (cloche) ; faux : disque debout face au joueur.</summary>
    public bool OnFloor { get; set; }
    /// <summary>Balle du joueur entrée dans la cible : écart au centre (m).</summary>
    public event Action<Ball, float>? Hit;

    readonly StandardMaterial3D[] rings = new StandardMaterial3D[3];
    double flash;

    public override void _Ready()
    {
        var holder = new Node3D { Name = "Disque", RotationDegrees = OnFloor ? new Vector3(-90, 0, 0) : Vector3.Zero };
        AddChild(holder);
        var colors = new[] { new Color("ff6414"), Colors.White, new Color("ff6414") };
        for (int i = 0; i < 3; i++)
        {
            float r = Size * (3 - i) / 3f;
            rings[i] = new StandardMaterial3D { AlbedoColor = colors[i], ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
            holder.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.02f + 0.01f * i, RadialSegments = 40 },
                MaterialOverride = rings[i], RotationDegrees = new Vector3(90, 0, 0), Position = new Vector3(0, 0, 0.005f * i),
            });
        }
        if (!OnFloor)
        {
            // Pied du disque : on voit qu'il est posé, pas flottant.
            holder.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.08f, Position.Y, 0.08f) }, MaterialOverride = Visual.Materials.Flat(new Color("2b3658")),
                Position = new Vector3(0, -Position.Y / 2, -0.05f),
            });
        }
        if (!OnFloor)
        {
            // Le disque arrête la balle (elle retombe au pied et revient sur son socle) ; la zone de touche est devant lui.
            var board = new StaticBody3D { Name = "Plaque" };
            VisibilityChanged += () => board.CollisionLayer = Visible ? 1u : 0u;   // cible cachée : elle n'arrête plus les balles du lanceur
            board.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = Size, Height = 0.04f }, RotationDegrees = new Vector3(90, 0, 0), Position = new Vector3(0, 0, -0.03f) });
            AddChild(board);
        }
        var area = new Area3D { Name = "Zone", Monitoring = true, Monitorable = false };
        area.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = Size, Height = OnFloor ? 0.6f : 0.4f },
            RotationDegrees = OnFloor ? Vector3.Zero : new Vector3(90, 0, 0), Position = OnFloor ? Vector3.Zero : new Vector3(0, 0, 0.17f),
        });
        AddChild(area);
        area.BodyEntered += OnBody;
    }

    void OnBody(Node3D body)
    {
        if (!Visible || body is not Ball ball || ball.IsHeld || ball.OwnerPlayerId != PlayerId) return;
        var local = ToLocal(ball.GlobalPosition);
        float offset = OnFloor ? new Vector2(local.X, local.Z).Length() : new Vector2(local.X, local.Y).Length();
        flash = 0.4;
        Audio.Sfx.Play(this, Audio.SfxKind.Hit, ball.GlobalPosition);
        Hit?.Invoke(ball, Mathf.Min(offset, Size));
    }

    public override void _Process(double delta)
    {
        if (flash <= 0) return;
        flash -= delta;
        rings[1].AlbedoColor = flash > 0 ? new Color("ff9f1c") : Colors.White;
    }
}
