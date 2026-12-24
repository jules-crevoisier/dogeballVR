using Godot;
namespace EvaArene;

/// <summary>Les cinq cibles de l'accueil sur la piste. La collision ne bouge
/// jamais avec l'animation et le ballon ne participe pas à la simulation.</summary>
public partial class VrButton3D
{
    StudioBall? ball;
    float phase;
    bool court;
    void CourtChoice()
    {
        court=true;
        AddChild(art);
        if(Id=="match")
        {
            AddChild(new CollisionShape3D { Shape=new SphereShape3D { Radius=.229f } });
            AddChild(new CollisionShape3D { Position=new(0,-.355f,.234f),Rotation=new(-.26f,0,0),
                Shape=new BoxShape3D { Size=new(.405f,.138f,.054f) } });
            var pivot=new Node3D();
            art.AddChild(pivot);
            ball=StudioBall.Mount(pivot,.204f,0);
            var play=new Node3D { Position=new(0,-.355f,.234f),Rotation=new(-.26f,0,0) };
            art.AddChild(play);
            mat=(ShaderMaterial)ArenaUi.Plate(play,new(.454f,.143f),Vector3.Zero,ArenaUi.Teal,14,9).MaterialOverride;
            icon=ArenaUi.Icon(play,"play",new(-.107f,0,.006f),.059f,ArenaUi.Carbon,12);
            label=ArenaUi.Text(play,Text,new(.036f,0,.006f),.068f,ArenaUi.Carbon,true,12);
        }
        else
        {
            AddChild(new CollisionShape3D { Shape=new BoxShape3D { Size=new(Size.X,Size.Y,.043f) } });
            mat=(ShaderMaterial)ArenaUi.Plate(art,Size,Vector3.Zero,ArenaUi.Teal,11,-2).MaterialOverride;
            bool hasCaption=Caption.Length>0;
            float titleY=hasCaption ? .028f : 0;
            icon=ArenaUi.Icon(art,Id,new(-.197f,titleY,.008f),hasCaption ? .062f : .075f,ArenaUi.Slate,1);
            label=ArenaUi.Text(art,Text,new(-.132f,titleY,.009f),.052f,ArenaUi.Carbon,true,1,HorizontalAlignment.Left);
            ArenaUi.Fit(label,.363f,.052f);
            if(hasCaption)
            {
                // La seconde ligne utilise aussi la largeur sous l’icône.
                float width=Size.X-.078f;
                sub=ArenaUi.Text(art,Caption,new(-width*.5f,-.032f,.009f),.038f,ArenaUi.DeepTeal,false,1,HorizontalAlignment.Left);
                ArenaUi.Fit(sub,width,.038f);
            }
        }
        Refresh();
        MoveChoice(0);
    }

    Sprite3D? preview;

    /// <summary>
    /// Bouton « Jouer » : grand aperçu de la carte choisie à la place du ballon (on voit où l'on va jouer).
    /// </summary>
    internal void ShowPreview(Texture2D tex)
    {
        if (ball == null) return;
        ball.Visible = false;
        if (preview == null)
        {
            const float w = .62f;
            var border = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(w + .024f, w * 9f / 16f + .024f) }, Position = new Vector3(0, .012f, .012f),
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = ArenaUi.Teal },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            art.AddChild(border);
            preview = new Sprite3D { Shaded = false, DoubleSided = false, Position = new Vector3(0, .012f, .016f), RenderPriority = 1 };
            art.AddChild(preview);
        }
        preview.Texture = tex;
        preview.PixelSize = .62f / Mathf.Max(1, tex.GetWidth());
    }

    void MoveChoice(float dt)
    {
        float focus=Mathf.Max(0,lift);
        if(ball!=null)
        {
            if(!Tuning.C.Feel.ReduceFlashes) phase+=dt;
            float floatY=.002f*Mathf.Sin(phase*1.71f);
            ball.Position=new(0,floatY+.012f+focus*.044f,.017f*focus);
            ball.GetParent<Node3D>().Rotation=new(-.111f+.045f*Mathf.Sin(phase),-.25f+.18f*Mathf.Sin(.658f*phase)+.22f*focus,
                              .037f*Mathf.Cos(.9f*phase)+.152f*focus);
            ball.Preview(focus*.78f,dt);
        }
        else
        {
            art.Position=Vector3.Back*(.012f*focus);
        }
    }

    void Highlight(bool focus)
    {
        mat.SetShaderParameter("active",focus?1f:0f);
        icon.Modulate=ball!=null ? ArenaUi.Carbon : focus?ArenaUi.DeepTeal:ArenaUi.Slate;
    }
}
