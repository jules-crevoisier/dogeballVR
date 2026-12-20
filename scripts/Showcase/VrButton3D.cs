using System;
using Godot;

namespace EvaArene;

public static class BotLayers
{
    public const uint Ui = 64;
}

/// <summary>La surface de pointage reste fixe quand la face s'avance au survol.</summary>
public partial class VrButton3D : Area3D, IVrPressable
{
    public string Id = "";
    public string Text = "";
    public string Caption = "";
    public Vector2 Size = new(.56f, .2f);
    public Color Tint = ArenaUi.Soft;
    public Action? Pressed;
    public bool Hovered { get; private set; }
    public bool Enabled { get; private set; } = true;
    readonly Node3D art = new();
    Label3D label = null!;
    Label3D? sub;
    Sprite3D icon = null!;
    Sprite3D? arrow;
    ShaderMaterial mat = null!;
    double flashUntil;

    public void SetText(string t)
    {
        Text = t;
        if (label != null) label.Text = t;
    }

    public override void _Ready()
    {
        CollisionLayer = BotLayers.Ui;
        CollisionMask = 0;
        Monitoring = false;
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Size.X, Size.Y, .064f) } });
        AddChild(art);
        bool play = Id == "match";
        bool row = Id is "salon" or "turn" or "gaucher";
        bool pill = Id is "options" or "retour" or "salle";
        mat = (ShaderMaterial)ArenaUi.Plate(art, Size, Vector3.Zero, Tint, play ? 2 : pill ? 3 : 1).MaterialOverride;
        if (Id == "pad")
        {
            icon = new Sprite3D();
            art.AddChild(icon);
            label = ArenaUi.Text(art, Text, new(0, 0, .009f), Text.Length > 3 ? .045f : .074f, Colors.White, Text.Length <= 3);
        }
        else if (row)
        {
            icon = ArenaUi.Icon(art, Id, new(-.62f, 0, .009f), .076f, Tint);
            sub = ArenaUi.Text(art, Caption, new(-.54f, 0, .009f), .055f, Tint, false, 0, HorizontalAlignment.Left);
            label = ArenaUi.Text(art, Text, new(.525f, 0, .009f), .065f, Colors.White, true, 0, HorizontalAlignment.Right);
            arrow = ArenaUi.Icon(art, "suivant", new(.615f, 0, .009f), .05f, Tint);
        }
        else if (pill)
        {
            icon = ArenaUi.Icon(art, Id, new(-Size.X / 2 + .099f, 0, .009f), .068f, Tint);
            label = ArenaUi.Text(art, Text, new(.046f, 0, .009f), .049f, Colors.White);
        }
        else if (play)
        {
            icon = ArenaUi.Icon(art, Id, new(-.193f, .036f, .009f), .13f, Tint);
            label = ArenaUi.Text(art, Text, new(.042f, .036f, .009f), .134f, Colors.White, true);
            sub = ArenaUi.Text(art, Caption, new(0, -.076f, .009f), .048f, Tint);
        }
        else
        {
            icon = ArenaUi.Icon(art, Id, new(0, .070f, .009f), .089f, Tint);
            label = ArenaUi.Text(art, Text, new(0, -.016f, .009f), .068f, Colors.White, true);
            sub = ArenaUi.Text(art, Caption, new(0, -.09f, .009f), .043f, Tint);
        }
        Refresh();
    }

    public void SetAvailable(bool show, bool enabled = true)
    {
        Visible = show;
        Enabled = show && enabled;
        CollisionLayer = Enabled ? BotLayers.Ui : 0;
        if (!Enabled) { Hovered = false; flashUntil = 0; }
        Refresh();
    }

    public void Hover(bool on)
    {
        Hovered = on && Enabled;
        Refresh();
    }

    public void Press()
    {
        if (Main.VrActive) Haptics.Sink?.Invoke(ShowcaseSettings.LeftHanded ? 0 : 1, .32f, .035f);
        flashUntil = GameClock.Now + .16;
        Refresh();
        Pressed?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (flashUntil > 0 && GameClock.Now > flashUntil) { flashUntil = 0; Refresh(); }
    }

    void Refresh()
    {
        bool flash = Enabled && flashUntil > GameClock.Now;
        bool focus = flash || Hovered;
        mat.SetShaderParameter("active", focus ? 1f : 0f);
        bool dark = focus || Id == "match";
        label.Modulate = dark ? ArenaUi.Ink : Enabled ? Colors.White : ArenaUi.Soft;
        if (sub != null) sub.Modulate = dark ? ArenaUi.Ink : ArenaUi.Soft;
        icon.Modulate = dark ? ArenaUi.Ink : Tint;
        if (arrow != null) { arrow.Visible = Enabled; arrow.Modulate = icon.Modulate; }
        art.Position = Vector3.Back * (flash ? .004f : focus ? .018f : 0);
        art.Scale = Vector3.One * (flash ? .978f : focus ? 1.035f : 1);
    }
}
