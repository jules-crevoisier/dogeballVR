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
        frame = ArenaUi.Plate(art, new Vector2(w + .016f, h + .016f), new Vector3(0, Size.Y * .5f - .012f - h * .5f, .004f), ArenaUi.Teal, 14, -1);
        thumb = new Sprite3D
        {
            Texture = tex, PixelSize = w / Mathf.Max(1, tex.GetWidth()), DoubleSided = false, Shaded = false,
            Position = new Vector3(0, Size.Y * .5f - .012f - h * .5f, .008f), RenderPriority = 1,
        };
        // une image plus haute que 16:9 (plan de secours) est réduite pour tenir dans la case
        if (tex.GetHeight() * thumb.PixelSize > h) thumb.PixelSize = h / tex.GetHeight();
        art.AddChild(thumb);
        icon = ArenaUi.Icon(art, "carte", new(-w * .5f + .03f, -Size.Y * .5f + .03f, .009f), .036f, ArenaUi.Slate);
        label = ArenaUi.Text(art, Text, new(-w * .5f + .06f, -Size.Y * .5f + .03f, .009f), .04f, ArenaUi.Carbon, true, 1, HorizontalAlignment.Left);
        ArenaUi.Fit(label, w - .07f, .04f);
        Refresh();
    }

    /// <summary>Vignette du terrain choisi : cadre turquoise allumé et coche.</summary>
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
        if (thumb != null) thumb.Modulate = chosen || focus ? Colors.White : new Color(.72f, .74f, .78f);
        label.Modulate = Enabled ? ArenaUi.Carbon : ArenaUi.Slate;
        icon.Modulate = chosen ? ArenaUi.DeepTeal : ArenaUi.Slate;
    }
}
