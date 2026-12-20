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
                SkyTopColor = new Color("2d7fe0"), SkyHorizonColor = new Color("ffcf9c"),
                GroundHorizonColor = new Color("d9b48f"), GroundBottomColor = new Color("6b5a4a"),
                SkyCurve = 0.16f, SunAngleMax = 30f, SunCurve = 0.12f,
            };
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        env.AmbientLightSkyContribution = 1f;
        env.AmbientLightEnergy = 0.55f;
        // Mobile / Quest : tonemap filmic léger, couleurs vives ; ni SSAO, ni SSR, ni glow, ni brouillard.
        env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
        env.TonemapExposure = 1.05f;
        env.TonemapWhite = 6.0f;
        env.AdjustmentEnabled = true;
        env.AdjustmentSaturation = 1.18f;
        env.AdjustmentContrast = 1.12f;
        env.SsaoEnabled = false; env.SsrEnabled = false; env.GlowEnabled = false; env.SdfgiEnabled = false;
        // Brouillard de profondeur léger, bleu-pêche (fond de place qui s'estompe ; le terrain de 15 m reste net).
        env.FogEnabled = true;
        env.FogLightColor = new Color("f3c9a4");
        env.FogLightEnergy = 1f;
        env.FogDensity = 0.007f;
        env.FogSkyAffect = 0.15f;
        env.FogSunScatter = 0.35f;
        m.AddChild(new WorldEnvironment { Name = "Environnement", Environment = env });

        // Une seule lumière directionnelle, soleil bas et chaud ; ombres seulement hors casque.
        var sun = new DirectionalLight3D
        {
            Name = "Soleil",
            LightColor = new Color("ffc27d"),
            LightEnergy = 1.85f,
            RotationDegrees = new Vector3(-27f, -52f, 0f),
            ShadowEnabled = !Main.VrActive,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 30f,
            ShadowBias = 0.04f,
            ShadowBlur = 1.6f,
        };
        m.AddChild(sun);
        // Le décor de fond (place_troyes.glb ou secours) est posé par Arena.BuildVisuals.
    }

    static partial void SetupSafetyImpl(Main m, Player human)
    {
        m.AddChild(new HumanSafety { Name = "SecuriteHumain", Human = human });
    }
}
