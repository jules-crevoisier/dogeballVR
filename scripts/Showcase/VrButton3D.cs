using System;
using Godot;

namespace EvaArene;

/// <summary>Couches du lot Bots/Vitrine.</summary>
public static class BotLayers
{
    /// <summary>Couche de collision 7 (valeur 64) : boutons 3D cliquables (IVrPressable) visés par le pointeur VR ou la souris.</summary>
    public const uint Ui = 64;
}

/// <summary>
/// Bouton 3D (panneau lumineux + texte) cliquable : Area3D couche 64 qui implémente <see cref="IVrPressable"/>.
/// Le pointeur (lot VR : rayon de la main droite + gâchette, ou souris) appelle Hover puis Press.
/// </summary>
public partial class VrButton3D : Area3D, IVrPressable
{
    public string Id = "";
    public string Text = "";
    public Vector2 Size = new(0.56f, 0.2f);
    public Color Tint = new("ff6a1a");
    /// <summary>Appelé à l'appui.</summary>
    public Action? Pressed;
    public bool Hovered { get; private set; }
    /// <summary>Texte affiché avec l'état d'une bascule (« Salon : non »).</summary>
    public void SetText(string t) { Text = t; if (label != null) label.Text = t; }

    MeshInstance3D? face;
    Label3D? label;
    StandardMaterial3D? mat;
    double flashUntil;

    public override void _Ready()
    {
        CollisionLayer = BotLayers.Ui; CollisionMask = 0;
        Monitorable = true; Monitoring = false;
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Size.X, Size.Y, 0.08f) } });
        mat = new StandardMaterial3D
        {
            AlbedoColor = new Color("1c304b"), EmissionEnabled = false, Emission = Tint, EmissionEnergyMultiplier = 0.35f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        face = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(Size.X, Size.Y, 0.03f) }, MaterialOverride = mat };
        face.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddChild(face);
        label = new Label3D { Text = Text, FontSize = 48, PixelSize = .00098f, Position = new Vector3(0, 0, 0.02f), Modulate = Colors.White, OutlineSize = 3, OutlineModulate = Colors.Black, Width = Size.X / .00098f };
        AddChild(label);
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(Size.X, .008f, .01f) },
            Position = new(0, Size.Y / 2, .016f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Tint } });
    }

    public void Hover(bool on)
    {
        Hovered = on;
        Refresh();
    }

    public void Press()
    {
        if (Main.VrActive) Haptics.Sink?.Invoke(ShowcaseSettings.LeftHanded ? 0 : 1, .32f, .035f);
        flashUntil = GameClock.Now + 0.25;
        Refresh();
        Pressed?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (flashUntil > 0 && GameClock.Now > flashUntil) { flashUntil = 0; Refresh(); }
    }

    void Refresh()
    {
        if (mat == null) return;
        bool flash = flashUntil > GameClock.Now;
        mat.EmissionEnergyMultiplier = flash ? 2.2f : Hovered ? 1.3f : 0.35f;
        mat.AlbedoColor = flash ? Tint : Hovered ? Tint.Darkened(0.45f) : new Color("1c304b");
        if (face != null) face.Scale = Hovered ? new Vector3(1.06f, 1.06f, 1f) : Vector3.One;
    }
}
