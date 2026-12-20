using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Accueil dans la coursive de la halle. Choix ancrés à hauteur du regard à l'ouverture.</summary>
public partial class MenuScreen : Node3D
{
    public const float Radius = 1.43f;
    public event Action<GameMode>? ModeChosen;
    public event Action<bool>? SalonToggled;
    public event Action<bool>? LeftHandedToggled;
    public readonly Dictionary<string, VrButton3D> Buttons = new();
    public bool Salon { get; private set; }
    public bool LeftHanded { get; private set; }
    readonly Node3D balcony = new() { Name = "Coursive" };
    readonly Node3D brand = new() { Name = "Accueil", Position = Vector3.Forward * Radius };
    readonly Node3D settings = new() { Name = "Reglages", Position = Vector3.Forward * Radius };
    readonly RoomDialer dialer = new() { Name = "Salle", Position = Vector3.Forward * Radius };
    Node3D trophy = null!;
    Label3D hint = null!, details = null!;

    public override void _Ready()
    {
        Salon = Main.Salon;
        LeftHanded = ShowcaseSettings.LeftHanded;
        AddChild(balcony);
        Halle.Lobby(balcony);
        ArenaUi.Plate(this, new(3.6f, 2.95f), new(0, 0, -1.81f), ArenaUi.Ink, 5, -20);
        AddChild(brand);
        AddChild(settings);
        MakeBrand();
        if (!Main.VrActive && GetViewport().GetCamera3D() is { } camera && DisplayServer.GetName() != "headless")
        {
            var mouse = new VrPointer { Name = "Souris" };
            AddChild(mouse);
            mouse.InitMouse(camera);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        Add("tuto", "ENTRAÎNEMENT", "7 exercices", -.644f, -.086f, new(.57f, .312f),
            () => ModeChosen?.Invoke(GameMode.Tuto), ArenaUi.Orange);
        Add("match", "JOUER", "2 contre 2", 0, -.086f, new(.737f, .343f),
            () => ModeChosen?.Invoke(GameMode.Vitrine), ArenaUi.Lime);
        Add("spectacle", "SPECTATEUR", "Voir un match", .644f, -.086f, new(.57f, .312f),
            () => ModeChosen?.Invoke(GameMode.Spectacle), ArenaUi.Blue);
        AddChild(dialer);
        dialer.Back = () => ShowSettings(false);
        Add("salle", "Salle PC", "", .461f, -.41f, new(.514f, .151f), OpenRoom, ArenaUi.Blue);
        Add("options", "", "", -.282f, -.41f, new(.843f, .151f), () => ShowSettings(true), ArenaUi.Soft);
        hint = ArenaUi.Text(brand, "", new(0, -.585f, .002f), .045f, Colors.White);
        ArenaUi.Text(settings, "RÉGLAGES", new(0, .46f, 0), .164f, Colors.White, true);
        Add("salon", "", "Espace de jeu", 0, .196f, new(1.48f, .185f), ToggleSalon, ArenaUi.Lime);
        Add("turn", "", "Lancer", 0, -.028f, new(1.48f, .185f), ToggleTurn, ArenaUi.Lime);
        Add("gaucher", "", "Pointeur", 0, -.252f, new(1.48f, .185f), ToggleLeft, ArenaUi.Lime);
        details = ArenaUi.Text(settings, "", new(0, -.435f, 0), .048f, Colors.White);
        Add("retour", "Retour", "", 0, -.603f, new(.435f, .15f), () => ShowSettings(false), ArenaUi.Lime);
        foreach (var l in new[] { hint, details })
        {
            l.OutlineSize = 12;
            l.OutlineModulate = ArenaUi.Ink;
        }
        ShowSettings(false);
        if (Main.Args.ContainsKey("join") || (Main.VrActive && FileAccess.FileExists("user://salle-wifi.once") &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath("user://salle-wifi.once")) == Error.Ok)) OpenRoom();
        // Démarrage groupé facultatif par le régisseur USB. Une seule connexion, uniquement vers la boucle locale.
        if (Main.VrActive && FileAccess.FileExists("user://salle-usb.once") &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath("user://salle-usb.once")) == Error.Ok)
        {
            OpenRoom();
            dialer.JoinUsb();
        }
        Place(Vector3.Zero, 0f, 1.5f);
    }

    public override void _ExitTree()
    {
        if (HasNode("Souris")) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    void MakeBrand()
    {
        var crest = new Node3D { Position = new(0, .619f, -.08f), RotationDegrees = new(0, 0, 14) };
        brand.AddChild(crest);
        trophy = Halle.Model(crest, "flux");
        trophy.Scale = Vector3.One * 1.43f;
        trophy.RotationDegrees = new(20, -32, 0);
        foreach (int side in new[] { -1, 1 })
        {
            var orbit = new MeshInstance3D {
                Mesh = new TorusMesh { InnerRadius = .242f, OuterRadius = .252f, Rings = 64, RingSegments = 6 },
                RotationDegrees = new(0, 0, side * 4), Position = new(0, side * .021f, 0),
                MaterialOverride = new StandardMaterial3D {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = side < 0 ? ArenaUi.Orange : ArenaUi.Blue
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            crest.AddChild(orbit);
        }
        var mark = new Node3D { Position = new(0, .277f, 0) };
        brand.AddChild(mark);
        foreach (bool shadow in new[] { true, false })
        {
            float dy = shadow ? -.017f : 0;
            float z = shadow ? -.006f : .002f;
            ArenaUi.Text(mark, "DOGEBALL", new(-.124f, dy, z), .251f, shadow ? ArenaUi.Ink : Colors.White, true, shadow ? -2 : 0);
            ArenaUi.Text(mark, "VR", new(.490f, dy, z), .251f, shadow ? ArenaUi.Ink : ArenaUi.Lime, true, shadow ? -2 : 0);
        }
    }

    public override void _Process(double delta)
    {
        if (brand.Visible)
        {
            trophy.RotateY((float)delta * .43f);
            hint.Visible = !Buttons["tuto"].Hovered && !Buttons["spectacle"].Hovered && !Buttons["match"].Hovered && !Buttons["options"].Hovered && !Buttons["salle"].Hovered;
        }
    }

    void Add(string id, string text, string caption, float x, float y, Vector2 size, Action onPress, Color tint)
    {
        float angle = x / Radius;
        var b = new VrButton3D {
            Id = id, Text = text, Caption = caption, Tint = tint, Name = "Bouton_" + id, Pressed = onPress, Size = size,
            Rotation = new(0, -angle * .65f, 0), Position = new(Mathf.Sin(angle) * Radius, y, -Mathf.Cos(angle * .8f) * Radius)
        };
        AddChild(b);
        Buttons[id] = b;
    }

    void OpenRoom()
    {
        brand.Visible = settings.Visible = false;
        foreach (var button in Buttons.Values) button.SetAvailable(false);
        dialer.ShowPage(true);
    }

    void ShowSettings(bool open)
    {
        dialer.ShowPage(false);
        brand.Visible = !open;
        settings.Visible = open;
        foreach (var (id, button) in Buttons)
            button.SetAvailable(open == (id is "salon" or "turn" or "gaucher" or "retour"));
        UpdateToggles();
    }

    void ToggleSalon() { Salon = !Salon; UpdateToggles(); SalonToggled?.Invoke(Salon); }
    void ToggleLeft() { LeftHanded = !LeftHanded; UpdateToggles(); LeftHandedToggled?.Invoke(LeftHanded); }

    void ToggleTurn()
    {
        if (!Salon) return;
        ShowcaseSettings.Physical = !ShowcaseSettings.Physical;
        UpdateToggles();
    }

    void UpdateToggles()
    {
        string space = !Salon ? "Arène EVA" : ShowcaseSettings.Physical ? "Test 2 m" : "Salon";
        Buttons["options"].SetText("Réglages   ·   " + space);
        Buttons["salon"].SetText(Salon ? "CHEZ MOI" : "ARÈNE EVA");
        Buttons["turn"].SetText(!Salon ? "GESTE EVA" : ShowcaseSettings.Physical ? "GESTE" : "GÂCHETTE");
        Buttons["turn"].SetAvailable(settings.Visible, Salon);
        Buttons["gaucher"].SetText(LeftHanded ? "MAIN GAUCHE" : "MAIN DROITE");
        hint.Text = Main.VrActive ? "Pointe et presse la gâchette" : "Vise et clique pour choisir";
        details.Text = !Salon ? "Marche réelle en arène   ·   15 × 8 m" :
            ShowcaseSettings.Physical ? "Test 2 m   ·   X et Y pour changer de poste en match" :
            "Salon   ·   Maintiens X pour viser le sol et relâche pour te déplacer";
    }

    public void Place(Vector3 head, float yaw, float eyeHeight)
    {
        var center = new Vector3(head.X, head.Y > .1f ? head.Y : eyeHeight, head.Z);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), center);
        balcony.Position = Vector3.Down * center.Y;
    }
}

public static class ShowcaseSettings
{
    public static bool Physical = true;
    public static bool Compact => Main.Salon && Physical;
    public static bool LeftHanded;
}
