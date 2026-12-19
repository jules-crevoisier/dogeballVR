using Godot;

namespace EvaArene;

/// <summary>Branchement du lot « arène » : environnement (ciel, lumière, décor de fond) et sécurité de l'humain (alerte de bord, grille, recalage).</summary>
public static partial class Lots
{
    static partial void SetupEnvironmentImpl(Main m)
    {
        // Ciel : panorama du lot 3D s'il existe, sinon ciel procédural chaud de fin d'après-midi.
        var env = new Godot.Environment();
        var sky = new Sky { RadianceSize = Sky.RadianceSizeEnum.Size32 };
        const string panorama = "res://assets/textures/ciel.png";
        if (ResourceLoader.Exists(panorama) && GD.Load<Texture2D>(panorama) is Texture2D tex)
            sky.SkyMaterial = new PanoramaSkyMaterial { Panorama = tex };
        else
            sky.SkyMaterial = new ProceduralSkyMaterial
            {
                SkyTopColor = new Color("3b78c9"), SkyHorizonColor = new Color("ffcf9c"),
                GroundHorizonColor = new Color("d9b48f"), GroundBottomColor = new Color("6b5a4a"),
                SkyCurve = 0.16f, SunAngleMax = 30f, SunCurve = 0.12f,
            };
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        env.AmbientLightSkyContribution = 1f;
        env.AmbientLightEnergy = 0.95f;
        // Mobile / Quest : tonemap filmic léger, couleurs vives ; ni SSAO, ni SSR, ni glow, ni brouillard.
        env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
        env.TonemapExposure = 1.0f;
        env.TonemapWhite = 6.0f;
        env.AdjustmentEnabled = true;
        env.AdjustmentSaturation = 1.12f;
        env.AdjustmentContrast = 1.05f;
        env.SsaoEnabled = false; env.SsrEnabled = false; env.GlowEnabled = false; env.FogEnabled = false; env.SdfgiEnabled = false;
        m.AddChild(new WorldEnvironment { Name = "Environnement", Environment = env });

        // Une seule lumière directionnelle, soleil bas et chaud ; ombres seulement hors casque.
        var sun = new DirectionalLight3D
        {
            Name = "Soleil",
            LightColor = new Color("ffd8a6"),
            LightEnergy = 1.15f,
            RotationDegrees = new Vector3(-42f, -38f, 0f),
            ShadowEnabled = !Main.VrActive,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 30f,
        };
        m.AddChild(sun);
        // Le décor de fond (place_troyes.glb ou secours) est posé par Arena.BuildVisuals.
    }

    static partial void SetupSafetyImpl(Main m, Player human)
    {
        m.AddChild(new HumanSafety { Name = "SecuriteHumain", Human = human });
    }
}
