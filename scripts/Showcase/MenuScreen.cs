using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Menu de départ en 3D, posé autour de la tête du joueur (rayon 1,05 m, à portée du bras) : titre, trois gros boutons de mode
/// (Tuto 30 s, Match 2 contre 2, Spectacle) et deux bascules (Arène EVA / Salon, Gaucher). Suit le regard si le joueur se retourne.
/// Les boutons sont des <see cref="VrButton3D"/> (Area3D couche 64, IVrPressable) : le pointeur vient du lot VR.
/// </summary>
public partial class MenuScreen : Node3D
{
    public const float Radius = 1.05f;
    /// <summary>Mode choisi (Tuto, Vitrine = match 2 contre 2, Spectacle).</summary>
    public event Action<GameMode>? ModeChosen;
    public event Action<bool>? SalonToggled;
    public event Action<bool>? LeftHandedToggled;
    public readonly Dictionary<string, VrButton3D> Buttons = new();
    Label3D? title, hint;
    VrButton3D? salonBtn, leftBtn;
    public bool Salon { get; private set; }
    public bool LeftHanded { get; private set; }
    float anchorYaw;
    double offAxisSince = -1;

    public override void _Ready()
    {
        Salon = Main.Salon; LeftHanded = ShowcaseSettings.LeftHanded;
        title = new Label3D { Text = "DOGEBALL — Les Pans de Bois", FontSize = 96, PixelSize = 0.0012f, OutlineSize = 16, Modulate = new Color("ffb27a"), OutlineModulate = new Color("1a0d05") };
        AddChild(title);
        hint = new Label3D { Text = "", FontSize = 48, PixelSize = 0.0012f, OutlineSize = 10, Modulate = new Color("d8e6ff") };
        AddChild(hint);
        Add("tuto", "Tuto (30 s)", -36f, 0.12f, () => ModeChosen?.Invoke(GameMode.Tuto), new Color("ff6a1a"));
        Add("match", "Match 2 contre 2", 0f, 0.12f, () => ModeChosen?.Invoke(GameMode.Vitrine), new Color("2e9bff"));
        Add("spectacle", "Spectacle", 36f, 0.12f, () => ModeChosen?.Invoke(GameMode.Spectacle), new Color("a35cff"));
        salonBtn = Add("salon", "", -22f, -0.2f, ToggleSalon, new Color("5a6b7a"));
        leftBtn = Add("gaucher", "", 22f, -0.2f, ToggleLeft, new Color("5a6b7a"));
        UpdateToggles();
        Place(Vector3.Zero, 0f, 1.5f);
    }

    VrButton3D Add(string id, string text, float yawDeg, float dy, Action onPress, Color tint)
    {
        var b = new VrButton3D { Id = id, Text = text, Tint = tint, Name = "Bouton_" + id, Pressed = onPress };
        if (id is "tuto" or "match" or "spectacle") b.Size = new Vector2(0.56f, 0.24f); else b.Size = new Vector2(0.5f, 0.14f);
        b.SetMeta("yaw", yawDeg); b.SetMeta("dy", dy);
        AddChild(b);
        Buttons[id] = b;
        return b;
    }

    void ToggleSalon() { Salon = !Salon; UpdateToggles(); SalonToggled?.Invoke(Salon); }
    void ToggleLeft() { LeftHanded = !LeftHanded; UpdateToggles(); LeftHandedToggled?.Invoke(LeftHanded); }

    void UpdateToggles()
    {
        salonBtn?.SetText(Salon ? "Mode : Salon" : "Mode : Arène EVA");
        leftBtn?.SetText(LeftHanded ? "Gaucher : oui" : "Gaucher : non");
    }

    public void SetHint(string s) { if (hint != null) hint.Text = s; }

    /// <summary>Place le menu autour de <paramref name="head"/>, face au lacet <paramref name="yaw"/>, à <paramref name="eyeHeight"/> du sol.</summary>
    public void Place(Vector3 head, float yaw, float eyeHeight)
    {
        anchorYaw = yaw;
        var center = new Vector3(head.X, head.Y > 0.1f ? head.Y : eyeHeight, head.Z);
        foreach (var kv in Buttons)
        {
            float a = Mathf.DegToRad((float)kv.Value.GetMeta("yaw"));
            float dy = (float)kv.Value.GetMeta("dy");
            var dir = new Basis(Vector3.Up, yaw + a) * Vector3.Forward;
            var pos = center + dir * Radius + new Vector3(0, dy - 0.1f, 0);
            kv.Value.GlobalPosition = pos;
            kv.Value.LookAt(pos + (pos - new Vector3(center.X, pos.Y, center.Z)), Vector3.Up);
        }
        var tp = center + (new Basis(Vector3.Up, yaw) * Vector3.Forward) * (Radius + 0.05f) + new Vector3(0, 0.42f, 0);
        if (title != null) { title.GlobalPosition = tp; title.LookAt(tp + (tp - new Vector3(center.X, tp.Y, center.Z)), Vector3.Up); }
        var hp = center + (new Basis(Vector3.Up, yaw) * Vector3.Forward) * (Radius + 0.02f) + new Vector3(0, -0.48f, 0);
        if (hint != null) { hint.GlobalPosition = hp; hint.LookAt(hp + (hp - new Vector3(center.X, hp.Y, center.Z)), Vector3.Up); }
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
    /// <summary>Gaucher : la main de lancer du joueur humain est la gauche (lot VR : à lire pour inverser les rôles des mains).</summary>
    public static bool LeftHanded;
}
