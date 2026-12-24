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
        if (m.Arena?.GroundCourt != true && ResourceLoader.Exists(panorama) && GD.Load<Texture2D>(panorama) is Texture2D tex)
            sky.SkyMaterial = new PanoramaSkyMaterial { Panorama = tex };
        else
            sky.SkyMaterial = new ProceduralSkyMaterial
            {
                SkyTopColor = new Color("379bea"), SkyHorizonColor = new Color("ffebd4"),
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
        env.AdjustmentEnabled = !Halle.Mobile;
        env.AdjustmentSaturation = 1.1f;
        env.AdjustmentContrast = 1.18f;
        env.SsaoEnabled = false; env.SsrEnabled = false; env.GlowEnabled = false; env.SdfgiEnabled = false;
        // Brouillard de profondeur léger, bleu-pêche (fond de place qui s'estompe ; le terrain de 15 m reste net).
        env.FogEnabled = !Halle.Mobile;
        env.FogLightColor = new Color("e0d3c4");
        env.FogLightEnergy = 1f;
        env.FogDensity = 0.0045f;
        env.FogSkyAffect = 0.0f;
        env.FogSunScatter = 0.35f;
        if (m.Arena?.GroundCourt == true)
        {
            env.TonemapMode = Godot.Environment.ToneMapper.Linear;
            env.TonemapExposure = .83f;
            env.FogEnabled = false;
            env.AdjustmentEnabled = false;
        }
        if (m.Arena?.Station == true)
        {
            if (!Halle.Mobile) m.GetViewport().Msaa3D=Main.Flags.Contains("legere") ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X;
            env.TonemapExposure=1.0f;
            env.GlowEnabled = !Halle.Mobile;
            env.GlowIntensity = .57f;
            env.GlowStrength = .89f;
            env.GlowHdrThreshold = 1.09f;
            env.GlowBloom = .02f;
            sky.SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/verriere.gdshader") };
        }
        if (Quartier.Active)
        {
            // Le Quartier : décor à lumière cuite (non éclairé), ciel panoramique du coucher de soleil ; rien ne recalcule la lumière.
            sky.SkyMaterial = Quartier.Sky();
            env.TonemapMode = Godot.Environment.ToneMapper.Linear;
            env.TonemapExposure = 1f;
            env.GlowEnabled = false;
            env.FogEnabled = false;
            env.AdjustmentEnabled = false;
            env.AmbientLightColor = new Color("8f9cc0");
            env.AmbientLightEnergy = 0.55f;
        }
        m.AddChild(new WorldEnvironment { Name = "Environnement", Environment = env });

        // Une seule lumière directionnelle, soleil bas et chaud ; ombres seulement hors casque.
        var sun = new DirectionalLight3D
        {
            Name = "Soleil",
            LightColor = new Color(m.Arena?.GroundCourt == true ? "ffe9cf" : "ffcb8a"),
            LightEnergy = m.Arena?.GroundCourt == true ? 1.45f : 2.0f,
            RotationDegrees = new Vector3(-21f, -52f, 0f),
            ShadowEnabled = !Halle.Mobile,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 30f,
            ShadowBias = 0.04f,
            ShadowBlur = 1.6f,
        };
        if (m.Arena?.Station == true)
        {
            sun.RotationDegrees = new Vector3(-24.4f, -106.78f, 0);
            sun.DirectionalShadowMaxDistance = 21f;
            sun.ShadowNormalBias = 1.75f;
            sun.ShadowBias = .115f;
            sun.ShadowBlur = 1.06f;
        }
        if (Quartier.Active)
        {
            // soleil couchant du rendu cuit : bas, orangé, venant de l'ouest ; il n'éclaire que les joueurs et les balles
            sun.Basis = Basis.LookingAt(Quartier.SunDirection, Vector3.Up);
            sun.LightColor = new Color("ffb27a");
            sun.LightEnergy = 1.6f;
        }
        m.AddChild(sun);
        if (m.Arena != null && !m.Arena.GroundCourt) ArenaStyle.Court(m.Arena);
        // Le décor de fond (place_troyes.glb ou secours) est posé par Arena.BuildVisuals.
    }

    static partial void SetupSafetyImpl(Main m, Player human)
    {
        m.AddChild(new HumanSafety { Name = "SecuriteHumain", Human = human });
    }
}
