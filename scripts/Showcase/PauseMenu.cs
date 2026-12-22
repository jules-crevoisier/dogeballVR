using Godot;

namespace EvaArene;

/// <summary>Menu fixe à l'ouverture. Intersection manuelle car la physique est en pause.</summary>
public partial class PauseMenu : Node3D
{
    const float Distance = 1.54f;
    readonly Node3D actions = new() { Name = "Choix" };
    readonly Node3D guide = new() { Name = "Commandes" };
    readonly ShaderMaterial[] faces = new ShaderMaterial[4];
    readonly Label3D[] labels = new Label3D[4], shortcuts = new Label3D[4];
    static readonly float[] Y = { .091f, -.153f, -.397f, -.557f };
    const float ButtonWidth = 1.174f;
    Label3D score = null!, state = null!;
    MeshInstance3D cursor = null!;
    Label3D mode = null!, launch = null!, move = null!, pass = null!;
    int hovered = -1;
    bool pressed;
    Input.MouseModeEnum previousMouse;
    public bool Help => guide.Visible;

    public override void _Ready()
    {
        TopLevel = true;
        AddChild(actions);
        AddChild(guide);
        ArenaUi.Pane(actions,"Pause",new(1.386f,1.435f),Vector3.Zero,0,101);
        ArenaUi.Caption(actions,"Pause",-.562f,.446f,.155f,ArenaUi.Carbon,true,HorizontalAlignment.Left,110);
        state=ArenaUi.Caption(actions,"",.37f,.514f,.05f,ArenaUi.Slate,true,order:110);
        score=ArenaUi.Caption(actions,"",.37f,.407f,.091f,ArenaUi.DeepTeal,true,order:110);
        ActionKey(0,Main.HeadsetView ? "A" : "P","Reprendre");
        ActionKey(1,"X","Commandes");
        ActionKey(2,Main.HeadsetView ? "Y" : "L","Retour à l’accueil");
        mode=ArenaUi.Caption(actions,"",0,-.597f,.045f,ArenaUi.Slate,order:110);

        ArenaUi.Pane(guide,"Guide",new(1.89f,1.488f),Vector3.Zero,0,101);
        ArenaUi.Caption(guide,"Commandes",-.821f,.584f,.101f,ArenaUi.Carbon,true,HorizontalAlignment.Left,110);
        ArenaUi.Caption(guide,Main.HeadsetView ? "Quest" : "Clavier et souris",.819f,.578f,.055f,ArenaUi.DeepTeal,true,HorizontalAlignment.Right,110);
        ArenaUi.Rule(guide,new(0,.477f,0),1.65f,ArenaUi.Stroke,105);
        Label3D Line(int i,string title,string text)
        {
            float spacing=Main.HeadsetView?.096f:.12f;
            float y=(Main.HeadsetView?.41f:.385f)-spacing*i;
            ArenaUi.Caption(guide,title,-.821f,y,.049f,ArenaUi.DeepTeal,true,HorizontalAlignment.Left,110);
            if(i<(Main.HeadsetView ? 8 : 6))
                ArenaUi.Rule(guide,new(0,y-.5f*spacing,0),1.645f,new Color("bac6ce"),105,.002f);
            return ArenaUi.Caption(guide,text,-.421f,y,.049f,ArenaUi.Carbon,false,HorizontalAlignment.Left,110);
        }
        launch=Line(0,"Lancer","");
        Line(1,"Attraper",Main.HeadsetView ? "Au contact, presse l’index de la main choisie." : "Maintiens le clic droit au contact.");
        Line(2,"Parer",Main.HeadsetView ? "Frappe main ouverte, même étourdi." : "Presse Espace au contact.");
        pass=Line(3,"Passe","");
        Line(4,"Transfert",Main.HeadsetView ? "À l’arrêt, serre l’autre index, puis libère le premier." : "Appuie sur F pour changer de main à l’atelier.");
        Line(5,"Courbe",Main.HeadsetView ? "Serre la poignée du côté choisi avec le majeur." : "Maj et pivot pendant la visée.");
        if(Main.HeadsetView)
        {
            Line(6,"Lob","Serre les deux poignées et lance.");
            Line(7,"Contre","Après la réception, renvoie avec l’index seul.");
        }
        move=Line(Main.HeadsetView ? 8 : 6,"Déplacement","");
        ActionKey(3,"X","Retour");
        cursor=ArenaUi.Plate(this,new(.041f,.041f),new(0,0,.025f),ArenaUi.Milk,8,115);
        SetHelp(false);
    }

    void ActionKey(int i, string key, string text)
    {
        var root = i == 3 ? guide : actions;
        bool primary = i == 0;
        var plate=ArenaUi.Plate(root,new(ButtonWidth,.216f),new(0,Y[i],-.006f),
            ArenaUi.Teal,primary?14:11,106);
        faces[i]=(ShaderMaterial)plate.MaterialOverride;
        string symbol=i switch {0=>"play",1=>"help",2=>"home",_=>"retour"};
        ArenaUi.Icon(root,symbol,new(-.457f,Y[i],.006f),.083f,ArenaUi.Carbon,109);
        ArenaUi.Plate(root,new(.115f,.115f),new(.454f,Y[i],.001f),primary?ArenaUi.Milk:new Color("d4e0e7"),1,108);
        shortcuts[i]=ArenaUi.Caption(root,key,.454f,Y[i],.06f,ArenaUi.Carbon,true,order:110);
        labels[i]=ArenaUi.Caption(root,text,-.35f,Y[i],.078f,ArenaUi.Carbon,true,HorizontalAlignment.Left,110);
    }

    public void Open(Camera3D camera)
    {
        // Sur le PC la caméra TV peut plonger et zoomer fortement. La pause
        // doit rester cadrée même avec le champ serré d'un gros plan.
        var basis = Main.HeadsetView ? new Basis(Vector3.Up,camera.GlobalBasis.GetEuler().Y)
                                  : camera.GlobalBasis.Orthonormalized();
        float size=1;
        if(!Main.HeadsetView)
        {
            var viewport=camera.GetViewport().GetVisibleRect().Size;
            float half=Distance*Mathf.Tan(Mathf.DegToRad(camera.Fov*.5f));
            float aspect=viewport.X/Mathf.Max(1f,viewport.Y);
            size=Mathf.Min(1.09f, half*Mathf.Min(.787f,.82f*aspect));
        }
        GlobalTransform = new Transform3D(basis.Scaled(Vector3.One*size), camera.GlobalPosition - basis.Z * Distance);
        previousMouse = Input.MouseMode;
        if (!Main.HeadsetView && DisplayServer.GetName() != "headless") Input.MouseMode = Input.MouseModeEnum.Visible;
        Visible = true;
        SetHelp(false);
        bool tutorial = ShowcaseDirector.Instance?.Tuto != null;
        mode.Text = "";
        if (RoomClient.Current != null) mode.Text = "Le match continue dans la salle.";
        if (!tutorial && MatchDirector.Current is { } m)
        {
            state.Text = m.Practice ? "Libre" : "Manche " + Mathf.Max(1,m.Round);
            if(m.Practice && RoomClient.Current!=null)mode.Text="L’entraînement continue dans la salle.";
            score.Text = m.Practice ? $"{m.RoundKo[0]}  –  {m.RoundKo[1]}" : $"{m.RoundsWon[0]}    –    {m.RoundsWon[1]}";
        }
        else
        {
            state.Text = "Atelier";
            score.Text = $"{(ShowcaseDirector.Instance?.Tuto?.Step ?? 0)+1}   /   {ExerciseGuide.Count}";
        }
        launch.Text = Main.HeadsetView ? "Tiens avec l’index. Relâche-le pour lancer." :
            "Clic gauche. Maj + pivot pour courber.";
        pass.Text = Main.HeadsetView ? "Balle en main, appuie sur A." : "Balle en main, appuie sur F pour la passe.";
        move.Text = !Main.HeadsetView ? "ZQSD ou WASD et souris" :
            tutorial ? "Y pour refaire. X pour passer l’exercice." :
            !Main.Salon ? "Marche dans l’arène." :
            ShowcaseSettings.Compact ? "X avance, Y recule. A à vide pour revenir." : "Maintiens X, vise le sol et relâche.";
    }

    public void Close()
    {
        if (Visible && !Main.HeadsetView && DisplayServer.GetName() != "headless") Input.MouseMode = previousMouse;
        Visible = false;
    }

    public void SetHelp(bool open)
    {
        guide.Visible = open;
        actions.Visible = !open;
        Focus(-1);
        cursor.Visible = false;
        pressed = true; // exiger un relâchement à chaque changement de page
    }

    void Focus(int next)
    {
        if (next == hovered) return;
        if (hovered >= 0)
        {
            faces[hovered].SetShaderParameter("active", 0f);
        }
        hovered = next;
        if (hovered < 0) return;
        faces[hovered].SetShaderParameter("active", 1f);
        labels[hovered].Modulate=ArenaUi.Carbon;
    }

    public int Point(Camera3D cam, VrRig? rig)
    {
        Vector3 start, dir;
        bool trigger;
        if (rig != null)
        {
            var c = rig.Controllers[ShowcaseSettings.LeftHanded ? 0 : 1];
            if (!c.GetHasTrackingData()) { cursor.Visible = false; pressed = true; Focus(-1); return -1; }
            start = c.GlobalPosition;
            dir = -c.GlobalBasis.Z;
            trigger = c.GetFloat("trigger") >= (pressed ? Tuning.C.Vr.GrabOff : Tuning.C.Vr.GrabOn);
        }
        else
        {
            var mouse = cam.GetViewport().GetMousePosition();
            start = cam.ProjectRayOrigin(mouse);
            dir = cam.ProjectRayNormal(mouse);
            trigger = Input.IsMouseButtonPressed(MouseButton.Left);
        }
        var a = ToLocal(start);
        var d = GlobalBasis.Inverse() * dir;
        bool forward = d.Z < -.01f && a.Z > 0;
        var p = forward ? a - d * (a.Z / d.Z) : Vector3.Zero;
        int choice = -1;
        if (forward && Mathf.Abs(p.X) < ButtonWidth * .5f)
            for (int i = Help ? 3 : 0; i < (Help ? 4 : 3); i++)
                if (Mathf.Abs(p.Y - Y[i]) < .103f) choice = i;
        Focus(choice);
        cursor.Visible = rig != null && forward && Mathf.Abs(p.X) < 1 && Mathf.Abs(p.Y) < .78f;
        cursor.Position = new(p.X, p.Y, .02f);
        bool tap = trigger && !pressed;
        pressed = trigger;
        return tap ? choice : -1;
    }
}
