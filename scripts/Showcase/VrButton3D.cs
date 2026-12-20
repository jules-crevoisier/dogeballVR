using System;
using Godot;

namespace EvaArene;

/// <summary>Couches du lot Bots/Vitrine.</summary>
public static class BotLayers
{
    /// <summary>Couche de collision 7 (valeur 64) : boutons 3D cliquables (IVrPressable) visés par le pointeur VR ou la souris.</summary>
    public const uint Ui = 64;
}

/// <summary>
/// Bouton 3D (panneau lumineux + texte) cliquable : Area3D couche 64 qui implémente <see cref="IVrPressable"/>.
/// Le pointeur (lot VR : rayon de la main droite + gâchette, ou souris) appelle Hover puis Press.
/// </summary>
public partial class VrButton3D : Area3D, IVrPressable
{
    public string Id = "";
    public string Text = "";
    public Vector2 Size = new(0.56f, 0.2f);
    public Color Tint = new("ff6a1a");
    /// <summary>Appelé à l'appui.</summary>
    public Action? Pressed;
    public bool Hovered { get; private set; }
    /// <summary>Texte affiché avec l'état d'une bascule (« Salon : non »).</summary>
    public void SetText(string t) { Text = t; if (label != null) label.Text = t; }

    MeshInstance3D? face;
    Label3D? label;
    ShaderMaterial? mat;
    Label3D? sub;
    double flashUntil;

    public override void _Ready()
    {
        CollisionLayer = BotLayers.Ui; CollisionMask = 0;
        Monitorable = true; Monitoring = false;
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Size.X, Size.Y, 0.08f) } });
        face = Panel(this,Size,Vector3.Zero,Tint,Id=="match"?2:1);
        mat=(ShaderMaterial)face.MaterialOverride;
        string[] lines=Text.Split('\n');
        label = Halle.Mark(this,lines[0],new(0,lines.Length>1?.028f:0,.009f),0,Id=="match"?.076f:lines.Length>1?.053f:.038f,Colors.White);
        if(lines.Length>1)
        {
            sub = new Label3D { Text=lines[1], FontSize=52, PixelSize=.00061f, OutlineSize=0, Position=new(0,-.055f,.01f) };
            AddChild(sub);
        }
        Refresh();
    }

    public static MeshInstance3D Panel(Node3D root,Vector2 size,Vector3 pos,Color tint,int mode=0)
    {
        var mat=new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/console.gdshader") };
        mat.SetShaderParameter("ink",new Color(mode==0?"0a121f":"203348"));
        mat.SetShaderParameter("accent",tint);
        mat.SetShaderParameter("ratio",size.X/size.Y);
        mat.SetShaderParameter("mode",(float)mode);
        var face=new MeshInstance3D { Mesh=new QuadMesh { Size=size }, Position=pos, MaterialOverride=mat,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(face);
        return face;
    }

    public void Hover(bool on)
    {
        Hovered = on;
        Refresh();
    }

    public void Press()
    {
        if (Main.VrActive) Haptics.Sink?.Invoke(ShowcaseSettings.LeftHanded ? 0 : 1, .32f, .035f);
        flashUntil = GameClock.Now + 0.25;
        Refresh();
        Pressed?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (flashUntil > 0 && GameClock.Now > flashUntil) { flashUntil = 0; Refresh(); }
    }

    void Refresh()
    {
        if (mat == null) return;
        bool flash = flashUntil > GameClock.Now;
        bool focus=flash||Hovered;
        mat.SetShaderParameter("active",focus?1f:0f);
        var ink=new Color("071421");
        if(label!=null) label.Modulate=focus||Id=="match"?ink:Colors.White;
        if(sub!=null) sub.Modulate=focus||Id=="match"?ink:new Color("aeceed");
        if(face!=null) face.Scale=focus?new Vector3(1.025f,1.05f,1):Vector3.One;
    }
}
