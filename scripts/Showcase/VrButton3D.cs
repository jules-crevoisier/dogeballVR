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
    float lift;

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
        if (Id is "match" or "tuto" or "spectacle" or "options" or "salle")
        {
            CourtChoice();
            return;
        }
        if (Id.StartsWith("terrain_")) { MapTile(); return; }
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Size.X, Size.Y, .064f) } });
        AddChild(art);
        bool row=Id is "salon" or "turn" or "gaucher" or "posture";
        bool map=Id=="carte";
        int mode=Id is "courbe" or "retour" ? 14 : Id=="pad" ? 12 : 11;
        mat=(ShaderMaterial)ArenaUi.Plate(art,Size,Vector3.Zero,ArenaUi.Teal,mode,-2).MaterialOverride;
        if (row)
        {
            icon=ArenaUi.Icon(art,Id,new(-.402f,0,.009f),.064f,ArenaUi.Slate);
            sub=ArenaUi.Text(art,Caption,new(-.337f,0,.009f),.053f,ArenaUi.Carbon,true,0,HorizontalAlignment.Left);
            label=ArenaUi.Text(art,Text,new(.338f,0,.009f),.051f,ArenaUi.DeepTeal,false,0,HorizontalAlignment.Right);
            arrow=ArenaUi.Icon(art,"suivant",new(.407f,0,.009f),.044f,ArenaUi.Slate);
        }
        else
        {
            if(Id=="pad")
            {
                icon=new Sprite3D();
                art.AddChild(icon);
            }
            else icon=ArenaUi.Icon(art,map?"cycle":Id=="courbe"?"turn":Id,
                new(-Size.X*.35f,0,.007f),.051f,ArenaUi.Carbon);
            label=ArenaUi.Text(art,Text,new(Id=="pad"?0:.034f,0,.009f),
                Id=="pad"?(Text.Length>3?(Size.X<.28f?.036f:.054f):.072f):map?.044f:.049f,ArenaUi.Carbon,true);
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
        if (!Hovered && on && Enabled) AudioDirector.Current?.Play2D("h10_vise", -7f, 1f, .09f);
        Hovered = on && Enabled;
        Refresh();
    }

    public void Press()
    {
        if (!Enabled) return;
        AudioDirector.Current?.Play2D("h10_valide", -4f);
        if (Main.VrActive) Haptics.Sink?.Invoke(ShowcaseSettings.LeftHanded ? 0 : 1, .32f, .035f);
        flashUntil = GameClock.Now + .16;
        Refresh();
        Pressed?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        float target = flashUntil > 0 ? -.38f : Hovered ? 1f : 0f;
        if (target != lift)
        {
            lift = Mathf.MoveToward(lift,target,(float)delta*10f);
            float motion = Tuning.C.Feel.ReduceFlashes ? 0f : lift;
            if(!court)
            {
                art.Position=Vector3.Back*(.014f*motion);
                art.Scale=Vector3.One*((chosen?1.06f:1f)+.009f*motion);
            }
        }
        if (court && Visible) MoveChoice((float)delta);
        if (flashUntil > 0 && GameClock.Now > flashUntil) { flashUntil = 0; Refresh(); }
    }

    void Refresh()
    {
        bool flash = Enabled && flashUntil > GameClock.Now;
        bool focus = flash || Hovered;
        if(court) { Highlight(focus); return; }
        if(thumb!=null) { RefreshTile(focus); return; }
        mat.SetShaderParameter("active", focus ? 1f : 0f);
        mat.SetShaderParameter("dim",Enabled ? 0f : 1f);
        label.Modulate=!Enabled?ArenaUi.Slate:sub==null?ArenaUi.Carbon:ArenaUi.DeepTeal;
        if(sub!=null)sub.Modulate=Enabled?ArenaUi.Carbon:ArenaUi.Slate;
        icon.Modulate=focus||Id is "courbe" or "retour"?ArenaUi.Carbon:ArenaUi.Slate;
        if(arrow!=null){arrow.Visible=Enabled;arrow.Modulate=ArenaUi.DeepTeal;}
    }
}
