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
                SkyTopColor = new Color("5f93cf"), SkyHorizonColor = new Color("ecd8c0"),
                GroundHorizonColor = new Color("cdbba5"), GroundBottomColor = new Color("7d7064"),
                SkyCurve = 0.16f, SunAngleMax = 30f, SunCurve = 0.12f,
            };
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        // Ambiance ciel froide (les faces à l'ombre du soleil tirent vers le bleu) contre soleil chaud rasant : modèle les volumes sans ombres.
        env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
        env.AmbientLightColor = new Color("a9bdd8");
        env.AmbientLightEnergy = 0.42f;
        // Mobile / Quest : tonemap filmic léger, couleurs vives ; ni SSAO, ni SSR, ni glow, ni brouillard.
        env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
        env.TonemapExposure = 1.05f;
        env.TonemapWhite = 4.0f;
        env.AdjustmentEnabled = !Main.VrActive;
        env.AdjustmentSaturation = 1.1f;
        env.AdjustmentContrast = 1.18f;
        env.SsaoEnabled = false; env.SsrEnabled = false; env.GlowEnabled = false; env.SdfgiEnabled = false;
        // Brouillard de profondeur léger, bleu-pêche (fond de place qui s'estompe ; le terrain de 15 m reste net).
        env.FogEnabled = !Main.VrActive;
        env.FogLightColor = new Color("e0d3c4");
        env.FogLightEnergy = 1f;
        env.FogDensity = 0.0045f;
        env.FogSkyAffect = 0.0f;
        env.FogSunScatter = 0.35f;
        m.AddChild(new WorldEnvironment { Name = "Environnement", Environment = env });

        // Une seule lumière directionnelle, soleil bas et chaud ; ombres seulement hors casque.
        var sun = new DirectionalLight3D
        {
            Name = "Soleil",
            LightColor = new Color("ffcb8a"),
            LightEnergy = 2.0f,
            RotationDegrees = new Vector3(-21f, -52f, 0f),
            ShadowEnabled = !Main.VrActive,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 30f,
            ShadowBias = 0.04f,
            ShadowBlur = 1.6f,
        };
        m.AddChild(sun);
        if (m.Arena != null) ArenaStyle.Court(m.Arena);
        // Le décor de fond (place_troyes.glb ou secours) est posé par Arena.BuildVisuals.
    }

    static partial void SetupSafetyImpl(Main m, Player human)
    {
        m.AddChild(new HumanSafety { Name = "SecuriteHumain", Human = human });
    }
}
