using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Menu de départ en 3D, posé autour de la tête du joueur (rayon 1,25 m, à portée du bras) : titre, trois gros boutons de mode
/// (Tuto 30 s, Match 2 contre 2, Spectacle) et deux bascules (Arène EVA / Salon, Gaucher). Suit le regard si le joueur se retourne.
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
    float anchorYaw;
    double offAxisSince = -1;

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
        ShowcaseSettings.TurnSpeed = ShowcaseSettings.TurnSpeed switch { 60 => 90, 90 => 120, 120 => 0, _ => 60 };
        UpdateToggles();
    }

    void UpdateToggles()
    {
        salonBtn?.SetText(Salon ? "Mode : Salon" : "Mode : Arène EVA");
        float speed = ShowcaseSettings.TurnSpeed;
        turnBtn?.SetText(!Salon ? "Rotation physique" : speed == 0 ? "Crans de 30°" : $"Fluide  {speed}°/s");
        SetHint(Salon ? "X maintenu + pas sur place   /   Stick G pour marcher   /   Stick D pour tourner\nPointe puis appuie sur la gâchette pour choisir"
            : "Déplacement physique uniquement   /   Prévois une zone de 15 × 8 m\nPointe puis appuie sur la gâchette pour choisir");
        leftBtn?.SetText(LeftHanded ? "Gaucher : oui" : "Gaucher : non");
    }

    public void SetHint(string s) { if (hint != null) hint.Text = s; }

    /// <summary>Place le menu autour de <paramref name="head"/>, face au lacet <paramref name="yaw"/>, à <paramref name="eyeHeight"/> du sol.</summary>
    public void Place(Vector3 head, float yaw, float eyeHeight)
    {
        anchorYaw = yaw;
        var center = new Vector3(head.X, head.Y > 0.1f ? head.Y : eyeHeight, head.Z);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), center);
        foreach (var b in Buttons.Values)
        {
            float a = Mathf.DegToRad((float)b.GetMeta("yaw"));
            b.Position = new Basis(Vector3.Up, a) * Vector3.Forward * Radius + Vector3.Up * (float)b.GetMeta("dy");
            b.Rotation = new Vector3(0, a, 0);
        }
    }

    /// <summary>Suit le regard : si le joueur tourne la tête de plus de 55° pendant 1,5 s, le menu se recale devant lui.</summary>
    public void Follow(Vector3 head, float headYaw)
    {
        float diff = Mathf.Abs(Mathf.AngleDifference(anchorYaw, headYaw));
        double now = GameClock.Now;
        if (diff < Mathf.DegToRad(55f)) { offAxisSince = -1; return; }
        if (offAxisSince < 0) offAxisSince = now;
        if (now - offAxisSince > 1.5) { Place(head, headYaw, head.Y); offAxisSince = -1; }
    }
}

/// <summary>Réglages de l'utilisateur posés par le menu et lus par les autres lots (pointeur VR, sécurité).</summary>
public static class ShowcaseSettings
{
    /// <summary>Degrés par seconde en Salon. Zéro sélectionne les crans.</summary>
    public static float TurnSpeed = 90;
    public static bool LeftHanded;
}
