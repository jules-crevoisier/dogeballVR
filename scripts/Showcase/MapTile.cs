using Godot;
namespace EvaArene;

/// <summary>
/// Vignette de terrain de l'accueil (Id « terrain_N ») : grande image de la carte, nom dessous, cadre turquoise quand
/// elle est choisie. On la vise et on valide à la gâchette, ou on la touche du doigt, comme les autres boutons.
/// </summary>
public partial class VrButton3D
{
    Sprite3D? thumb;
    MeshInstance3D? frame;
    bool chosen;

    /// <summary>Image de la vignette : capture de la carte (assets/ui/cartes), sinon son plan vu de dessus.</summary>
    internal static Texture2D Thumbnail(CourtId id)
    {
        string path = "res://assets/ui/cartes/" + Courts.File(id) + ".jpg";
        return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : Courts.Plan(id);
    }

    void MapTile()
    {
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Size.X, Size.Y, .05f) } });
        AddChild(art);
        mat = (ShaderMaterial)ArenaUi.Plate(art, Size, Vector3.Zero, ArenaUi.Teal, 11, -2).MaterialOverride;
        var id = (CourtId)int.Parse(Id.Substring("terrain_".Length));
        var tex = Thumbnail(id);
        float w = Size.X - .024f, h = Mathf.Min(w * 9f / 16f, Size.Y - .07f);
        frame = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(w + .03f, h + .03f) }, Position = new Vector3(0, Size.Y * .5f - .012f - h * .5f, .005f),
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ArenaUi.Teal, RenderPriority = 0 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        art.AddChild(frame);
        thumb = new Sprite3D
        {
            Texture = tex, PixelSize = w / Mathf.Max(1, tex.GetWidth()), DoubleSided = false, Shaded = false,
            Position = new Vector3(0, Size.Y * .5f - .012f - h * .5f, .008f), RenderPriority = 1,
        };
        // une image plus haute que 16:9 (plan de secours) est réduite pour tenir dans la case
        if (tex.GetHeight() * thumb.PixelSize > h) thumb.PixelSize = h / tex.GetHeight();
        art.AddChild(thumb);
        // nom seul, centré sous l'image, à l'écart des coins arrondis de la plaque
        icon = new Sprite3D { Visible = false };
        art.AddChild(icon);
        label = ArenaUi.Text(art, Text, new(0, -Size.Y * .5f + .056f, .009f), .055f, ArenaUi.Carbon, true, 1, HorizontalAlignment.Center);
        ArenaUi.Fit(label, w - .05f, .055f);
        Refresh();
    }

    /// <summary>Vignette du terrain choisi : cadre turquoise, vignette agrandie, autres assombries.</summary>
    public void SetChosen(bool on)
    {
        chosen = on;
        Refresh();
    }

    void RefreshTile(bool focus)
    {
        mat.SetShaderParameter("active", focus || chosen ? 1f : 0f);
        mat.SetShaderParameter("dim", Enabled ? 0f : 1f);
        if (frame != null) frame.Visible = chosen;
        art.Scale = Vector3.One * (chosen ? 1.06f : 1f);
        if (thumb != null) thumb.Modulate = chosen || focus ? Colors.White : new Color(.85f, .86f, .9f);
        label.Modulate = Enabled ? ArenaUi.Carbon : ArenaUi.Slate;
        icon.Modulate = chosen ? ArenaUi.DeepTeal : ArenaUi.Slate;
    }
}
