using System;
using System.Collections.Generic;
using Godot;
using DogeballVR.Gameplay;

namespace DogeballVR.Sandbox;

/// <summary>
/// Menu du bac à sable dans le casque : un panneau à deux colonnes (exercices à gauche, actions de l'exercice à droite) qu'on vise
/// avec un rayon laser sortant de l'une ou l'autre manette et qu'on valide à la gâchette. Le rayon n'apparaît que lorsqu'il touche le
/// panneau : il ne gêne pas les lancers. Le survol d'un bouton donne un petit tic de vibration, la validation un tic plus franc.
/// </summary>
public partial class SandboxMenu : Node3D
{
    /// <summary>Un bouton : texte (lu à chaque image pour les bascules), action, et vrai s'il est l'élément choisi.</summary>
    public sealed record Item(Func<string> Text, Action Click, Func<bool>? Selected = null);

    public const float Width = 0.96f, Height = 0.94f;
    const float Pad = 0.025f, ButtonH = 0.062f, Gap = 0.012f, ColumnGap = 0.03f, HeaderH = 0.07f;
    /// <summary>Portée du rayon (m).</summary>
    public const float RayReach = 4f;

    static readonly Color Back = new("141821");
    static readonly Color Idle = new("2b3245");
    static readonly Color Hover = new("44506d");
    static readonly Color Chosen = new("ff6414");

    sealed class Button
    {
        public Item Item = null!;
        public Rect2 Rect;
        public MeshInstance3D Mesh = null!;
        public StandardMaterial3D Material = null!;
        public Label3D Label = null!;
        public string Shown = "";
    }

    readonly List<Button> left = new(), right = new();
    Node3D buttonsRoot = null!;
    Label3D leftHeader = null!, rightHeader = null!;

    /// <summary>Manettes qui pointent le menu (gauche, droite).</summary>
    public List<HandThrower> Pointers { get; } = new();
    readonly Dictionary<HandThrower, (MeshInstance3D Beam, MeshInstance3D Dot, Button? Hovered)> lasers = new();

    public override void _Ready()
    {
        var back = new MeshInstance3D { Name = "Fond", Mesh = new QuadMesh { Size = new Vector2(Width, Height) }, MaterialOverride = Unshaded(Back) };
        AddChild(back);
        buttonsRoot = new Node3D { Name = "Boutons" };
        AddChild(buttonsRoot);
        float colW = (Width - 2 * Pad - ColumnGap) / 2f;
        leftHeader = Text("EXERCICES", 34, new Vector3(-Width / 2 + Pad + colW / 2, Height / 2 - Pad - HeaderH / 2, 0.003f), UI.UiKit.Grey);
        rightHeader = Text("ACTIONS", 34, new Vector3(Width / 2 - Pad - colW / 2, Height / 2 - Pad - HeaderH / 2, 0.003f), UI.UiKit.Grey);
        AddChild(leftHeader);
        AddChild(rightHeader);
        foreach (var p in Pointers) AddLaser(p);
    }

    void AddLaser(HandThrower hand)
    {
        var beam = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.004f, 0.004f, 1f) }, MaterialOverride = Unshaded(new Color(1f, 0.6f, 0.25f, 0.8f), true),
            TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        var dot = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.008f, Height = 0.016f, RadialSegments = 8, Rings = 4 }, MaterialOverride = Unshaded(Colors.White),
            TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(beam);
        AddChild(dot);
        lasers[hand] = (beam, dot, null);
        hand.ButtonPressed += name => { if (name == "trigger_click" || name == "ax_button") Press(hand); };   // gâchette, ou A / X
    }

    /// <summary>Remplace les exercices (colonne de gauche).</summary>
    public void SetExercises(IReadOnlyList<Item> items) => Fill(left, items, true);

    /// <summary>Remplace les actions de l'exercice (colonne de droite).</summary>
    public void SetActions(string title, IReadOnlyList<Item> items)
    {
        rightHeader.Text = title.ToUpperInvariant();
        Fill(right, items, false);
    }

    void Fill(List<Button> column, IReadOnlyList<Item> items, bool isLeft)
    {
        foreach (var b in column) { b.Mesh.QueueFree(); b.Label.QueueFree(); }
        column.Clear();
        foreach (var l in new List<HandThrower>(lasers.Keys)) lasers[l] = (lasers[l].Beam, lasers[l].Dot, null);
        float colW = (Width - 2 * Pad - ColumnGap) / 2f;
        float x = isLeft ? -Width / 2 + Pad + colW / 2 : Width / 2 - Pad - colW / 2;
        float top = Height / 2 - Pad - HeaderH - Gap;
        for (int i = 0; i < items.Count; i++)
        {
            float y = top - ButtonH / 2 - i * (ButtonH + Gap);
            var mat = Unshaded(Idle);
            var mesh = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(colW, ButtonH) }, MaterialOverride = mat, Position = new Vector3(x, y, 0.002f) };
            var label = Text(items[i].Text(), 30, new Vector3(x, y, 0.004f), Colors.White);
            buttonsRoot.AddChild(mesh);
            buttonsRoot.AddChild(label);
            column.Add(new Button { Item = items[i], Rect = new Rect2(x - colW / 2, y - ButtonH / 2, colW, ButtonH), Mesh = mesh, Material = mat, Label = label, Shown = label.Text });
        }
    }

    static Label3D Text(string text, int size, Vector3 at, Color color) => new()
    {
        Text = text, FontSize = size, PixelSize = 0.0011f, Position = at, Modulate = color, OutlineSize = 0,
        Font = UI.UiKit.Font, DoubleSided = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    static StandardMaterial3D Unshaded(Color c, bool alpha = false) => new()
    {
        AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = alpha ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
    };

    /// <summary>
    /// Point visé sur le panneau (repère local, mètres, centre du panneau à l'origine) par un rayon du monde, ou null s'il le manque
    /// (derrière, parallèle, trop loin ou hors du panneau).
    /// </summary>
    public Vector2? Aim(Vector3 from, Vector3 dir)
    {
        var n = GlobalBasis.Z.Normalized();
        float denom = dir.Dot(n);
        if (Mathf.Abs(denom) < 1e-4f) return null;
        float t = (GlobalPosition - from).Dot(n) / denom;
        if (t <= 0f || t > RayReach) return null;
        var local = ToLocal(from + dir * t);
        if (Mathf.Abs(local.X) > Width / 2 || Mathf.Abs(local.Y) > Height / 2) return null;
        return new Vector2(local.X, local.Y);
    }

    Button? ButtonAt(Vector2 p)
    {
        foreach (var b in left) if (b.Rect.HasPoint(p)) return b;
        foreach (var b in right) if (b.Rect.HasPoint(p)) return b;
        return null;
    }

    /// <summary>Vrai si cette manette vise un bouton du menu.</summary>
    public bool Hovering(HandThrower hand) => lasers.TryGetValue(hand, out var l) && l.Hovered != null;

    /// <summary>Texte du bouton visé par ce rayon (essais sans casque), ou null.</summary>
    public string? TextAt(Vector3 from, Vector3 dir) => Aim(from, dir) is Vector2 p ? ButtonAt(p)?.Label.Text : null;

    /// <summary>Valide le bouton visé par ce rayon ; faux s'il ne vise aucun bouton (essais sans casque et gâchette).</summary>
    public bool ClickRay(Vector3 from, Vector3 dir)
    {
        if (Aim(from, dir) is not Vector2 p || ButtonAt(p) is not Button b) return false;
        b.Item.Click();
        Audio.Sfx.Play(this, Audio.SfxKind.UiClick, GlobalPosition);
        return true;
    }

    /// <summary>Centre (monde) du bouton dont le texte commence par <paramref name="text"/> : essais sans casque.</summary>
    public Vector3? CenterOf(string text)
    {
        foreach (var b in left) if (b.Label.Text.StartsWith(text, StringComparison.Ordinal)) return ToGlobal(new Vector3(b.Rect.GetCenter().X, b.Rect.GetCenter().Y, 0));
        foreach (var b in right) if (b.Label.Text.StartsWith(text, StringComparison.Ordinal)) return ToGlobal(new Vector3(b.Rect.GetCenter().X, b.Rect.GetCenter().Y, 0));
        return null;
    }

    void Press(HandThrower hand)
    {
        if (!lasers.TryGetValue(hand, out var l) || l.Hovered == null) return;
        hand.Pulse(0.35f, 0.04f);
        l.Hovered.Item.Click();
        Audio.Sfx.Play(this, Audio.SfxKind.UiClick, GlobalPosition);
    }

    public override void _Process(double delta)
    {
        foreach (var b in left) Refresh(b);
        foreach (var b in right) Refresh(b);
        var hovered = new HashSet<Button>();
        foreach (var hand in new List<HandThrower>(lasers.Keys))
        {
            var (beam, dot, was) = lasers[hand];
            if (!IsInstanceValid(hand)) continue;
            var from = hand.GlobalPosition;
            var dir = -hand.GlobalBasis.Z.Normalized();
            var hit = hand.HeldBall == null ? Aim(from, dir) : null;   // balle en main : pas de rayon, on lance
            Button? now = hit is Vector2 p ? ButtonAt(p) : null;
            if (hit is Vector2 at)
            {
                var point = ToGlobal(new Vector3(at.X, at.Y, 0.006f));
                float len = from.DistanceTo(point);
                beam.Visible = dot.Visible = true;
                beam.GlobalTransform = new Transform3D(Basis.LookingAt(dir, Mathf.Abs(dir.Y) > 0.99f ? Vector3.Forward : Vector3.Up).Scaled(new Vector3(1, 1, len)), from + dir * len / 2);
                dot.GlobalPosition = point;
            }
            else beam.Visible = dot.Visible = false;
            if (now != was && now != null) hand.Pulse(0.12f, 0.02f);
            lasers[hand] = (beam, dot, now);
            if (now != null) hovered.Add(now);
        }
        foreach (var b in left) Paint(b, hovered.Contains(b));
        foreach (var b in right) Paint(b, hovered.Contains(b));
    }

    static void Refresh(Button b)
    {
        var t = b.Item.Text();
        if (t != b.Shown) { b.Label.Text = t; b.Shown = t; }
    }

    static void Paint(Button b, bool hover)
    {
        bool chosen = b.Item.Selected?.Invoke() == true;
        b.Material.AlbedoColor = chosen ? Chosen : hover ? Hover : Idle;
    }
}
