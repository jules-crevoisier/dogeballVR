using Godot;

namespace EvaArene;

/// <summary>Dimensions en mètres. Même typographie dans la halle, sur le terrain et en pause.</summary>
public static class ArenaUi
{
    public static readonly Color Lime = new("dfff48"), Ink = new("081528"), Soft = new("c0daee"),
        Blue = new("56ddff"), Orange = new("ff9454");

    public static Label3D Text(Node3D root, string value, Vector3 pos, float height, Color tint,
        bool headline = false, int order = 0, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        const int size = 96;
        var label = new Label3D {
            Text = value, Position = pos, FontSize = size, PixelSize = height / size, OutlineSize = 0,
            Modulate = tint, DoubleSided = false, HorizontalAlignment = align,
            NoDepthTest = order >= 100, RenderPriority = order,
        };
        if (headline)
            label.Font = new FontVariation {
                BaseFont = GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf"),
                VariationTransform = new Transform2D(new Vector2(1, .132f), Vector2.Down, Vector2.Zero)
            };
        root.AddChild(label);
        return label;
    }

    public static MeshInstance3D Plate(Node3D root, Vector2 size, Vector3 pos, Color accent, int mode = 0, int order = -5)
    {
        var mat = new ShaderMaterial {
            Shader = GD.Load<Shader>(order >= 100 ? "res://shaders/pause.gdshader" : "res://shaders/console.gdshader"),
            RenderPriority = order
        };
        mat.SetShaderParameter("accent", accent);
        mat.SetShaderParameter("ratio", size.X / size.Y);
        mat.SetShaderParameter("mode", (float)mode);
        var face = new MeshInstance3D {
            Mesh = new QuadMesh { Size = size }, Position = pos, MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(face);
        return face;
    }

    // Silhouettes originales en vectoriel, rasterisées une fois à la création du bouton.
    public static Sprite3D Icon(Node3D root, string symbol, Vector3 pos, float size, Color tint, int order = 0)
    {
        string shape = symbol switch {
            "match" => "<path fill='white' stroke-width='3' d='M8 5L26 16L8 27Z'/>",
            "tuto" => "<circle cx='16' cy='16' r='11'/><circle cx='16' cy='16' r='4'/><path d='M16 1v6m0 18v6M1 16h6m18 0h6'/>",
            "spectacle" => "<path d='M1.5 16Q16 -5 30.5 16Q16 37 1.5 16Z'/><circle cx='16' cy='16' r='5'/>",
            "salle" => "<rect x='2' y='4' width='28' height='19' rx='3'/><path d='M16 23v5m-6 0h12'/>",
            "options" => "<path d='M3 9h6m6 0h14M3 23h14m6 0h6'/><circle cx='12' cy='9' r='3.7'/><circle cx='20' cy='23' r='3.7'/>",
            "retour" => "<path d='M28 16H4M14 6L4 16L14 26'/>",
            "salon" => "<path d='M3 10V4h7m12 0h7v6M3 22v6h7m12 0h7v-6M16 8v16m-8-8h16'/>",
            "turn" => "<circle cx='23' cy='10' r='6'/><path d='M5 10h6M2 19h8l4-4M7 28l12-9'/>",
            "gaucher" => "<path d='M9 17V7a2.1 2.1 0 0 1 4.2 0v7V4a2.1 2.1 0 0 1 4.2 0v10V6a2.1 2.1 0 0 1 4.2 0v9V10a2.1 2.1 0 0 1 4.2 0v10Q25 30 17 30Q11 30 8 24L3 16Q4 12 9 17Z'/>",
            "pause" => "<path stroke-width='6' d='M10 6v20M22 6v20'/>",
            _ => "<path d='M10 5l11 11-11 11'/>"
        };
        using var img = new Image();
        img.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='128' height='128' viewBox='0 0 32 32'>" +
            "<g fill='none' stroke='white' stroke-linejoin='round' stroke-linecap='round' stroke-width='2.5'>" +
            shape + "</g></svg>");
        img.GenerateMipmaps();
        var icon = new Sprite3D {
            Texture = ImageTexture.CreateFromImage(img), PixelSize = size / 128, Modulate = tint, Position = pos,
            NoDepthTest = order >= 100, RenderPriority = order, DoubleSided = false
        };
        root.AddChild(icon);
        return icon;
    }
}
