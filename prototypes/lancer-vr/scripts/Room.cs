using Godot;

namespace LancerVR;

/// <summary>La salle vide : sol tracé, murs clairs, bandeaux lumineux, lumière douce avec ombres (les ombres des balles
/// aident à juger les distances en VR).</summary>
public static class Room
{
    public const float HalfWidth = 5f;
    public const float Front = 3f;
    public const float Back = -12f;
    public const float Height = 4.5f;

    public static void Build(Node3D parent, bool xr)
    {
        var env = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.78f, 0.88f),
            AmbientLightEnergy = 0.38f,
            TonemapMode = Environment.ToneMapper.Aces,
            TonemapExposure = 1.05f,
            GlowEnabled = !xr, // passe de rendu en plus : coupée au casque (Quest 2, 72 i/s)
            GlowIntensity = 0.5f,
            GlowBloom = 0.0f,
            GlowHdrThreshold = 1.1f,
        };
        parent.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            Name = "Lumiere",
            LightEnergy = 1.35f,
            LightColor = new Color(1f, 0.97f, 0.92f),
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 12f,
            ShadowBlur = 1.5f,
            RotationDegrees = new Vector3(-62f, 25f, 0f),
        };
        parent.AddChild(sun);

        var body = new StaticBody3D { Name = "Salle" };
        body.PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0f, Friction = 0.8f }; // Godot additionne les rebonds : celui de la balle suffit
        parent.AddChild(body);

        float w = HalfWidth * 2f, d = Front - Back, cz = (Front + Back) / 2f;
        var floorMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/floor.gdshader") };
        AddBox(body, new Vector3(w, 0.2f, d), new Vector3(0, -0.1f, cz), floorMat, "Sol", Vector3.Down);

        var wall = new StandardMaterial3D { AlbedoColor = new Color(0.6f, 0.63f, 0.68f), Roughness = 0.92f };
        var wallDark = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.2f), Roughness = 0.7f };
        AddBox(body, new Vector3(0.2f, Height, d), new Vector3(-HalfWidth - 0.1f, Height / 2f, cz), wall, "MurGauche", Vector3.Left);
        AddBox(body, new Vector3(0.2f, Height, d), new Vector3(HalfWidth + 0.1f, Height / 2f, cz), wall, "MurDroit", Vector3.Right);
        AddBox(body, new Vector3(w, Height, 0.2f), new Vector3(0, Height / 2f, Back - 0.1f), wall, "MurFond", Vector3.Forward);
        AddBox(body, new Vector3(w, Height, 0.2f), new Vector3(0, Height / 2f, Front + 0.1f), wall, "MurDos", Vector3.Back);
        AddBox(body, new Vector3(w, 0.2f, d), new Vector3(0, Height + 0.1f, cz), wallDark, "Plafond", Vector3.Up);

        // Plinthes sombres et bandeau lumineux (même cyan que les mains).
        var glow = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.2f, 0.85f, 1f), EmissionEnabled = true, Emission = new Color(0.25f, 0.9f, 1f), EmissionEnergyMultiplier = 1.6f,
        };
        foreach (var (size, pos) in new[]
        {
            (new Vector3(0.04f, 0.5f, d), new Vector3(-HalfWidth + 0.02f, 0.25f, cz)),
            (new Vector3(0.04f, 0.5f, d), new Vector3(HalfWidth - 0.02f, 0.25f, cz)),
            (new Vector3(w, 0.5f, 0.04f), new Vector3(0, 0.25f, Back + 0.02f)),
            (new Vector3(w, 0.5f, 0.04f), new Vector3(0, 0.25f, Front - 0.02f)),
        })
            AddMesh(parent, size, pos, wallDark);
        foreach (var (size, pos) in new[]
        {
            (new Vector3(0.05f, 0.03f, d), new Vector3(-HalfWidth + 0.03f, 0.52f, cz)),
            (new Vector3(0.05f, 0.03f, d), new Vector3(HalfWidth - 0.03f, 0.52f, cz)),
            (new Vector3(w, 0.03f, 0.05f), new Vector3(0, 0.52f, Back + 0.03f)),
            (new Vector3(w, 0.03f, 0.05f), new Vector3(0, 0.52f, Front - 0.03f)),
        })
            AddMesh(parent, size, pos, glow);

        // Rampes lumineuses au plafond.
        var lamp = new StandardMaterial3D
        {
            AlbedoColor = Colors.White, EmissionEnabled = true, Emission = new Color(1f, 0.98f, 0.94f), EmissionEnergyMultiplier = 2.2f,
        };
        for (int i = 0; i < 4; i++)
        {
            float z = Front - 2f - i * 3.6f;
            AddMesh(parent, new Vector3(6f, 0.04f, 0.18f), new Vector3(0, Height - 0.03f, z), lamp);
        }
    }

    /// <summary>
    /// Boîte visible + collision épaissie de 2 m vers l'extérieur (<paramref name="outward"/>) : la balle n'a pas de
    /// détection continue (elle mange de l'énergie au rebond dans Godot 4.3), une paroi épaisse l'empêche de traverser
    /// même à 40 m/s (55 cm par pas à 72 Hz).
    /// </summary>
    static void AddBox(StaticBody3D body, Vector3 size, Vector3 pos, Material mat, string name, Vector3 outward)
    {
        const float extra = 2f;
        var colSize = size + outward.Abs() * extra;
        body.AddChild(new CollisionShape3D { Name = name, Shape = new BoxShape3D { Size = colSize }, Position = pos + outward * (extra / 2f) });
        body.AddChild(new MeshInstance3D
        {
            Name = name + "Rendu", Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, // la lumière « traverse » le plafond
        });
    }

    static void AddMesh(Node3D parent, Vector3 size, Vector3 pos, Material mat) =>
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
}
