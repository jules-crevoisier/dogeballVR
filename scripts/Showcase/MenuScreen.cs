using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Menu de départ en 3D, posé autour de la tête du joueur (rayon 1,25 m, à portée du bras) : titre, trois gros boutons de mode
/// (Tuto 30 s, Match 2 contre 2, Spectacle) et deux bascules (Arène EVA / Salon, Gaucher). Ancré dans la salle.
/// Les boutons sont des <see cref="VrButton3D"/> (Area3D couche 64, IVrPressable) : le pointeur vient du lot VR.
/// </summary>
public partial class MenuScreen : Node3D
{
    public const float Radius = 1.25f;
    /// <summary>Mode choisi (Tuto, Vitrine = match 2 contre 2, Spectacle).</summary>
    public event Action<GameMode>? ModeChosen;
    public event Action<bool>? SalonToggled;
    public event Action<bool>? LeftHandedToggled;
    public readonly Dictionary<string, VrButton3D> Buttons = new();
    Label3D? title, hint;
    VrButton3D? salonBtn, leftBtn, turnBtn;
    public bool Salon { get; private set; }
    public bool LeftHanded { get; private set; }


    public override void _Ready()
    {
        Salon = Main.Salon; LeftHanded = ShowcaseSettings.LeftHanded;
        ArenaStyle.Lobby(this);
        title = new Label3D { Text = "DOGEBALL   /   VR", Font = GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf"),
            FontSize = 112, PixelSize = .00135f, OutlineSize = 0, Position = new(0,.47f,-1.34f) };
        AddChild(title);
        AddChild(new Label3D { Text = "T R O Y E S     /     LES PANS DE BOIS     •     02   ×   02",
            FontSize = 42, PixelSize = .001f, Modulate = new Color("85e8ff"), Position = new(0,.303f,-1.32f) });
        hint = new Label3D { FontSize = 36, PixelSize = .001f, OutlineSize = 0, Position = new(0,-.415f,-1.29f) };
        AddChild(hint);
        Add("tuto", "ENTRAÎNEMENT\n30 secondes", 26, .07f, () => ModeChosen?.Invoke(GameMode.Tuto), new Color("ff672a"));
        Add("match", "JOUER  2 × 2\nAvec 3 bots", 0, .07f, () => ModeChosen?.Invoke(GameMode.Vitrine), new Color("19ceaa"));
        Add("spectacle", "SPECTACLE\n4 bots", -26, .07f, () => ModeChosen?.Invoke(GameMode.Spectacle), new Color("159aff"));
        salonBtn = Add("salon", "", 26, -.18f, ToggleSalon, new Color("5397cb"));
        turnBtn = Add("turn", "", 0, -.18f, ToggleTurn, new Color("5397cb"));
        leftBtn = Add("gaucher", "", -26, -.18f, ToggleLeft, new Color("5397cb"));
        UpdateToggles();
        Place(Vector3.Zero, 0f, 1.5f);
    }

    VrButton3D Add(string id, string text, float yawDeg, float dy, Action onPress, Color tint)
    {
        var b = new VrButton3D { Id = id, Text = text, Tint = tint, Name = "Bouton_" + id, Pressed = onPress };
        if (id is "tuto" or "match" or "spectacle") b.Size = new Vector2(0.535f, 0.22f); else b.Size = new Vector2(0.535f, 0.14f);
        b.SetMeta("yaw", yawDeg); b.SetMeta("dy", dy);
        AddChild(b);
        Buttons[id] = b;
        return b;
    }

    void ToggleSalon() { Salon = !Salon; UpdateToggles(); SalonToggled?.Invoke(Salon); }
    void ToggleLeft() { LeftHanded = !LeftHanded; UpdateToggles(); LeftHandedToggled?.Invoke(LeftHanded); }

    void ToggleTurn()
    {
        if (!Salon) return;
        ShowcaseSettings.Blink = !ShowcaseSettings.Blink;
        UpdateToggles();
    }

    void UpdateToggles()
    {
        salonBtn?.SetText(Salon ? "Mode : Salon" : "Mode : Arène EVA");
        turnBtn?.SetText(!Salon ? "Marche réelle" : ShowcaseSettings.Blink ? "Téléportation" : "Sur place");
        SetHint(Salon ? "Poignée pour attraper   /   Gâchette pour charger et lancer\n" +
            (ShowcaseSettings.Blink ? "Maintiens X, vise le sol avec la main gauche et relâche pour te déplacer" : "Déplacements virtuels désactivés")
            : "Déplacement physique uniquement   /   Prévois une zone de 15 × 8 m\nPointe puis appuie sur la gâchette pour choisir");
        leftBtn?.SetText(LeftHanded ? "Gaucher : oui" : "Gaucher : non");
    }

    public void SetHint(string s) { if (hint != null) hint.Text = s; }

    /// <summary>Place le menu autour de <paramref name="head"/>, face au lacet <paramref name="yaw"/>, à <paramref name="eyeHeight"/> du sol.</summary>
    public void Place(Vector3 head, float yaw, float eyeHeight)
    {

        var center = new Vector3(head.X, head.Y > 0.1f ? head.Y : eyeHeight, head.Z);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), center);
        foreach (var b in Buttons.Values)
        {
            float a = Mathf.DegToRad((float)b.GetMeta("yaw"));
            b.Position = new Basis(Vector3.Up, a) * Vector3.Forward * Radius + Vector3.Up * (float)b.GetMeta("dy");
            b.Rotation = new Vector3(0, a, 0);
        }
    }

}

public static class ShowcaseSettings
{
    public static bool Blink = true;
    public static bool LeftHanded;
}
