using Godot;

namespace EvaArene;

/// <summary>Dimensions en mètres. Même typographie dans la halle, sur le terrain et en pause.</summary>
public static class ArenaUi
{
    public static readonly Color Gold = new("76f2e7"), Ink = new("0d1a26"), Soft = new("bdcedb"),
        Blue = new("58dcff"), Orange = new("ffaa56"), Paper = new("f4f8fc"), Brass = new("95cdd6");
    // Palette des panneaux clairs. Les couleurs de repérage de l'arène restent séparées.
    public static readonly Color Carbon=new("1a1e24"), Slate=new("414e5c"), Teal=new("3bb2b8"),
        DeepTeal=new("076268"), Amber=new("e69a45"), Milk=new("f4f5f7"), Stroke=new("94a6b5");
    static FontVariation? heading;
    internal static Font Heading => heading ??= new FontVariation {
        BaseFont = ThemeDB.FallbackFont, VariationEmbolden=.55f
    };

    internal static StyleBoxFlat Glass(int radius)
    {
        var pane=new StyleBoxFlat {
            BgColor=new Color("0d1b29ed"), BorderColor=new Color("bfedff5a"),
            ShadowSize=radius/3, ShadowColor=new Color("06142233"),
            AntiAliasing=true, CornerDetail=8
        };
        pane.SetCornerRadiusAll(radius);
        pane.SetBorderWidthAll(radius>18?2:1);
        return pane;
    }

    public static Label3D Text(Node3D root, string value, Vector3 pos, float height, Color tint,
        bool headline = false, int order = 0, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        const int size = 96;
        var label = new Label3D {
            Text = value, Position = pos, FontSize = size, PixelSize = height / size, OutlineSize = 0,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Modulate = tint, DoubleSided = false, HorizontalAlignment = align,
            NoDepthTest = order >= 100, RenderPriority = order,
        };
        if (headline)
            label.Font = Heading;
        root.AddChild(label);
        return label;
    }

    // Le repère du panneau sert aussi aux cibles. Aucune copie de l'écran
    // ou lecture du tampon de profondeur n'est nécessaire dans les deux yeux.
    public static Node3D Pane(Node3D root, string name, Vector2 size, Vector3 pos, float yaw=0, int order=-9)
    {
        var node=new Node3D { Name=name,Position=pos,Rotation=new(0,yaw,0) };
        root.AddChild(node);
        var shape=Plate(node,size,new(0,0,-.024f),Milk,5,order);
        var mesh=(QuadMesh)shape.Mesh;
        mesh.SubdivideWidth=14;
        ((ShaderMaterial)shape.MaterialOverride).SetShaderParameter("bow",Mathf.Min(.016f,size.X*.016f));
        return node;
    }

    public static Label3D Caption(Node3D root,string text,float x,float y,float height,Color tint,
        bool bold=false, HorizontalAlignment align=HorizontalAlignment.Center,int order=1) =>
        Text(root,text,new(x,y,.002f),height,tint,bold,order,align);

    public static void Fit(Label3D label,float maxWidth,float height)
    {
        var font=label.Font ?? ThemeDB.FallbackFont;
        float width=font.GetStringSize(label.Text,fontSize:label.FontSize).X;
        label.PixelSize=Mathf.Min(height/label.FontSize,maxWidth/Mathf.Max(width,1));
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

    public static Sprite3D Emblem(Node3D root, string file, Vector3 pos, float width, int order=3)
    {
        var art = GD.Load<Texture2D>($"res://assets/ui/halle/{file}.svg");
        var sprite = new Sprite3D
        {
            Texture=art, Position=pos, PixelSize=width/art.GetWidth(),
            DoubleSided=false, NoDepthTest=order>=100, RenderPriority=order,
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        root.AddChild(sprite);
        return sprite;
    }

    public static void Rule(Node3D root, Vector3 pos, float width, Color color, int order=-1, float thickness=.0035f) =>
        Plate(root,new(width,thickness),pos,color,4,order);

    // Silhouettes originales en vectoriel, rasterisées une fois à la création du bouton.
    public static Sprite3D Icon(Node3D root, string symbol, Vector3 pos, float size, Color tint, int order = 0)
    {
        string shape = symbol switch {
            "plan" or "plan-haut" =>
                "<g stroke-width='.52' stroke='#708291' fill='#f4f5f7'>"+
                "<rect x='1' y='7.7' width='30' height='16.6' rx='1.7'/>"+
                "<path d='M16 8V24M5.2 8V24M26.8 8V24'/><circle cx='16' cy='16' r='3.7' fill='none'/>"+
                (symbol=="plan-haut"?"<path d='M8 19H13V24H8Z M19 8H24V13H19Z' fill='#b2c4cd'/>"+
                    "<path stroke='#1e5961' d='M9 22L10.5 20.5L12 22M20 11L21.5 9.5L23 11' fill='none'/>":
                    "<path d='M8 17H11V21H8Z M21 11H24V15H21Z' fill='#b2c4cd'/>")+
                "<path d='M10 11H13V12H10Z M19 20H22V21H19Z' fill='#929fad'/>"+
                "<g stroke='none'><circle cx='3.2' cy='11.4' r='1.1' fill='#e69a45'/><circle cx='3.2' cy='20.6' r='1.1' fill='#e69a45'/>"+
                "<circle cx='28.8' cy='11.4' r='1.1' fill='#3bb2b8'/><circle cx='28.8' cy='20.6' r='1.1' fill='#3bb2b8'/></g></g>",
            "arcs" => "<g stroke-width='.9' stroke='#1a767c'><path d='M16 26C1 20 1 11 13 9M16 26C31 20 31 11 19 9'/>"+
                "<path d='M11 7L13 9L11 11M21 7L19 9L21 11'/>"+
                "<path stroke='#bd6f1c' d='M16 26V5M13.5 7.5L16 5L18.5 7.5'/>"+
                "<circle fill='#3bb2b8' cx='16' cy='26' r='2.1'/></g>",
            "play" => "<path fill='white' stroke-width='1.8' d='M9 5L26 16L9 27Z'/>",
            "home" => "<path d='M3 15L16 4L29 15M6 14V27H13V19H19V27H26V14'/>",
            "help" => "<path d='M16 8Q9 4 3 6V25Q10 23 16 27Q23 23 29 25V6Q23 4 16 8ZM16 8V27'/>",
            "wifi" => "<path d='M2 11Q16 0 30 11M6 16Q16 8 26 16M11 21Q16 17 21 21'/><circle cx='16' cy='26' r='1.5' fill='white'/>",
            "cycle" => "<path d='M4 13A12 12 0 0 1 25 8L28 12M28 5V12H21M28 19A12 12 0 0 1 7 24L4 20M4 27V20H11'/>",
            "match" => "<circle cx='18' cy='15.5' r='11'/><path d='M8 18q11 0 15-12M13 25q7-10 15-11M8 9q8-1 10 5t8 7M1 21h5M4 27h6'/>",
            "tuto" => "<circle cx='16' cy='16' r='11'/><circle cx='16' cy='16' r='4'/><path d='M16 1v6m0 18v6M1 16h6m18 0h6'/>",
            "spectacle" => "<rect x='2' y='6' width='18' height='20' rx='4'/><path d='M20 13L30 8V24L20 19Z'/><circle cx='9' cy='13' r='2'/>",
            "salle" => "<rect x='2' y='4' width='28' height='19' rx='3'/><path d='M16 23v5m-6 0h12'/>",
            "options" => "<circle cx='16' cy='16' r='5'/><path d='M13 2H19L20 6L23 7L27 6L30 11L27 14V18L30 21L27 26L23 25L20 26L19 30H13L12 26L9 25L5 26L2 21L5 18V14L2 11L5 6L9 7L12 6Z'/>",
            "retour" => "<path d='M28 16H4M14 6L4 16L14 26'/>",
            "carte" => "<path d='M3 9L16 3L29 9L16 15Z M3 15L16 21L29 15M3 21L16 28L29 21'/>",
            "salon" => "<path d='M3 10V4h7m12 0h7v6M3 22v6h7m12 0h7v-6M16 8v16m-8-8h16'/>",
            "turn" => "<circle cx='23' cy='10' r='6'/><path d='M5 10h6M2 19h8l4-4M7 28l12-9'/>",
            "clic-gauche" or "clic-droit" =>
                "<rect x='6' y='1.5' width='20' height='29' rx='9' fill='#101c2a' stroke='#f4f8fc' stroke-width='1.6'/>"+
                "<path fill='#3bb2b8' stroke='none' d='"+(symbol=="clic-droit"?"M17 3Q25 3 25 13H17Z":"M15 3Q7 3 7 13H15Z")+"'/>"+
                "<path d='M6 14H26M16 2V14' stroke='#f4f8fc' stroke-width='1.4'/><rect x='14' y='6' width='4' height='6' rx='2' fill='#101c2a' stroke-width='1'/>",
            "espace" => "<rect x='1' y='7' width='30' height='18' rx='3' fill='#3bb2b8' stroke-width='1.5'/><path d='M6 15V19H26V15' stroke='#101c2a'/>",
            "passe-f" => "<rect x='4' y='4' width='24' height='24' rx='4' stroke-width='1.6' fill='#3bb2b8'/><path d='M12 23V9H21M12 15H19' stroke='#101c2a' stroke-width='3.2'/>",
            "passe-a" => "<circle cx='16' cy='16' r='13' fill='#3bb2b8' stroke-width='1.6'/><path d='M10 22L16 9L22 22M13 18H19' stroke='#101c2a' stroke-width='3'/>",
            "gachette" or "poignee" =>
                "<path stroke-width='1.5' fill='#101c2a' d='M5 8Q5 1 11 1H22Q28 1 27 8L24 12L19 28Q18 32 12 30L8 28Q6 26 8 20L11 12Q5 13 5 8Z'/>"+
                "<ellipse cx='16' cy='6' rx='9' ry='4' stroke-width='1.3'/><circle cx='12' cy='6' r='2' fill='white' stroke='none'/>"+
                (symbol=="poignee"?"<path d='M10 15L7 23' stroke='#3bb2b8' stroke-width='5'/><path d='M2 14L5 17L1 19' stroke='#3bb2b8' stroke-width='2'/>":
                 "<path d='M23 13L20 17' stroke='#3bb2b8' stroke-width='5'/><path d='M30 14L26 16L29 19' stroke='#3bb2b8' stroke-width='2'/>"),
            "paume" => "<path stroke-width='2' fill='#101c2a' stroke='#3bb2b8' d='M9 17V7a2.1 2.1 0 0 1 4.2 0v7V4a2.1 2.1 0 0 1 4.2 0v10V6a2.1 2.1 0 0 1 4.2 0v9V10a2.1 2.1 0 0 1 4.2 0v10Q25 30 17 30Q11 30 8 24L3 16Q4 12 9 17Z'/>",
            "posture" => "<circle cx='13' cy='5' r='3'/><path d='M13 11l1 7h8l4 10m-22-17 3 12h12m-10 0v6m4-16 5 2h5'/>",
            "gaucher" => "<path d='M9 17V7a2.1 2.1 0 0 1 4.2 0v7V4a2.1 2.1 0 0 1 4.2 0v10V6a2.1 2.1 0 0 1 4.2 0v9V10a2.1 2.1 0 0 1 4.2 0v10Q25 30 17 30Q11 30 8 24L3 16Q4 12 9 17Z'/>",
            "pause" => "<path stroke-width='6' d='M10 6v20M22 6v20'/>",
            _ => "<path d='M10 5l11 11-11 11'/>"
        };
        using var img = new Image();
        img.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='128' height='128' viewBox='0 0 32 32'>" +
            "<g fill='none' stroke='white' stroke-linejoin='round' stroke-linecap='round' stroke-width='2.1'>" +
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
