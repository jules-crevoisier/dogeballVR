using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Menu de départ en 3D, posé autour de la tête du joueur (rayon 1,25 m, à portée du bras) : titre, trois gros boutons de mode
/// (Tuto 30 s, Match 2 contre 2, Spectacle) et deux bascules (Arène EVA / Salon, Gaucher). Ancré dans la salle.
/// Les boutons sont des <see cref="VrButton3D"/> (Area3D couche 64, IVrPressable) : le pointeur vient du lot VR.
/// </summary>
public partial class MenuScreen : Node3D
{
    public const float Radius = 1.43f;
    Node3D balcony=null!;
    /// <summary>Mode choisi (Tuto, Vitrine = match 2 contre 2, Spectacle).</summary>
    public event Action<GameMode>? ModeChosen;
    public event Action<bool>? SalonToggled;
    public event Action<bool>? LeftHandedToggled;
    public readonly Dictionary<string, VrButton3D> Buttons = new();
    Label3D? hint;
    VrButton3D? salonBtn, leftBtn, turnBtn;
    public bool Salon { get; private set; }
    public bool LeftHanded { get; private set; }


    public override void _Ready()
    {
        Salon = Main.Salon; LeftHanded = ShowcaseSettings.LeftHanded;
        balcony=new Node3D { Name="Coursive" };
        AddChild(balcony);
        Halle.Lobby(balcony);
        var acid=new Color("deff49");
        var pale=new Color("bed7ec");
        VrButton3D.Panel(this,new(1.61f,1.217f),new(0,0,-1.468f),acid);
        void Small(string text,float x,float y,float px,Color c)
        {
            AddChild(new Label3D { Text=text, Position=new(x,y,-1.44f),FontSize=64,PixelSize=px/64f, OutlineSize=0,Modulate=c });
        }
        Small("T R O Y E S     /     H A L L E    1 0",0,.491f,.039f,acid);
        Halle.Mark(this,"DOGEBALL",new(-.103f,.325f,-1.434f),0,.19f,Colors.White);
        Halle.Mark(this,"VR",new(.368f,.325f,-1.434f),0,.19f,acid);
        hint = new Label3D { FontSize = 48, PixelSize = .000797f, OutlineSize = 0, Position = new(0,-.336f,-1.42f) };
        AddChild(hint);
        Small("PAUSE    /    Clic stick gauche            B    /    Trace locale",0,-.478f,.035f,pale);
        Add("tuto", "ENTRAÎNEMENT\n4 exercices", 1, .049f, () => ModeChosen?.Invoke(GameMode.Tuto), new Color("ffa660"));
        Add("match", "JOUER  2 × 2\nAvec 3 bots", 0, .049f, () => ModeChosen?.Invoke(GameMode.Vitrine), acid);
        Add("spectacle", "SPECTACLE\nRegarder les bots", -1, .049f, () => ModeChosen?.Invoke(GameMode.Spectacle), new Color("59cfff"));
        salonBtn = Add("salon", "", 1, -.167f, ToggleSalon, pale);
        turnBtn = Add("turn", "", 0, -.167f, ToggleTurn, pale);
        leftBtn = Add("gaucher", "", -1, -.167f, ToggleLeft, pale);
        UpdateToggles();
        Place(Vector3.Zero, 0f, 1.5f);
    }

    VrButton3D Add(string id, string text, float column, float dy, Action onPress, Color tint)
    {
        var b = new VrButton3D { Id = id, Text = text, Tint = tint, Name = "Bouton_" + id, Pressed = onPress };
        b.Size=new Vector2(column==0?.536f:.422f,id is "tuto" or "match" or "spectacle"?.241f:.119f);
        b.SetMeta("column", column); b.SetMeta("dy", dy);
        AddChild(b);
        Buttons[id] = b;
        return b;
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
        salonBtn?.SetText(Salon ? (ShowcaseSettings.Physical ? "Test 2 m" : "Salon") : "Arène EVA");
        turnBtn?.SetText(!Salon ? "Marche réelle" : ShowcaseSettings.Physical ? "Lancer au geste" : "Lancer gâchette");
        SetHint(!Salon ? "EVA   /   Déplacement physique uniquement   •   15 × 8 m" :
            ShowcaseSettings.Physical ? "En match   /   X avance d’un poste   •   Y revient   •   A rejoint le départ" :
            "Poignée pour attraper   /   Gâchette pour tirer   /   X pour viser le sol");
        leftBtn?.SetText(LeftHanded ? "Main gauche" : "Main droite");
    }

    public void SetHint(string s) { if (hint != null) hint.Text = s; }

    /// <summary>Place le menu autour de <paramref name="head"/>, face au lacet <paramref name="yaw"/>, à <paramref name="eyeHeight"/> du sol.</summary>
    public void Place(Vector3 head, float yaw, float eyeHeight)
    {

        var center = new Vector3(head.X, head.Y > 0.1f ? head.Y : eyeHeight, head.Z);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), center);
        balcony.Position=Vector3.Down*(head.Y>.1f?head.Y:eyeHeight);
        foreach (var b in Buttons.Values)
        {
            b.Position=new Vector3(-.506f*(float)b.GetMeta("column"),(float)b.GetMeta("dy"),-Radius);
        }
    }

}

public static class ShowcaseSettings
{
    public static bool Physical = true;
    public static bool Compact => Main.Salon && Physical;
    public static bool LeftHanded;
}
