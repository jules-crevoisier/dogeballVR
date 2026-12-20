using Godot;

namespace EvaArene;

/// <summary>Menu fixe à l'ouverture. Intersection manuelle car la physique est en pause.</summary>
public partial class PauseMenu : Node3D
{
    const float Distance = 1.54f;
    readonly Node3D actions = new() { Name = "Choix" };
    readonly Node3D guide = new() { Name = "Commandes" };
    readonly ShaderMaterial[] faces = new ShaderMaterial[4];
    readonly Label3D[] labels = new Label3D[4];
    static readonly float[] Y = { .087f, -.142f, -.371f, -.645f };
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
        ArenaUi.Plate(this, new(5.5f, 4), new(0, 0, -.12f), ArenaUi.Ink, 5, 101);
        ArenaUi.Icon(actions, "pause", new(-.289f, .373f, 0), .133f, ArenaUi.Lime, 110);
        ArenaUi.Text(actions, "PAUSE", new(.056f, .373f, 0), .192f, Colors.White, true, 110);
        ActionKey(0, Main.VrActive ? "A" : "P", "REPRENDRE");
        ActionKey(1, "X", "COMMANDES");
        ActionKey(2, Main.VrActive ? "Y" : "L", "RETOUR AU LOBBY");
        mode = ArenaUi.Text(actions, "", new(0, -.565f, 0), .048f, ArenaUi.Soft, false, 110);
        ArenaUi.Plate(guide, new(1.84f, 1.185f), new(0, .085f, -.045f), ArenaUi.Ink, 0, 104);
        ArenaUi.Text(guide, "COMMANDES", new(0, .52f, 0), .124f, Colors.White, true, 110);

        Label3D Line(int i, string title, string text)
        {
            float y = .323f - .132f * i;
            ArenaUi.Text(guide, title, new(-.805f, y, 0), .062f, ArenaUi.Lime, true, 110, HorizontalAlignment.Left);
            return ArenaUi.Text(guide, text, new(-.383f, y, 0), .049f, Colors.White, false, 110, HorizontalAlignment.Left);
        }
        launch = Line(0, "LANCER", "");
        Line(1, "CATCH", Main.VrActive ? "Serre la poignée au contact et garde-la serrée." : "Maintiens le clic droit au contact.");
        Line(2, "PARADE", Main.VrActive ? "Frappe vers la balle, main ouverte." : "Appuie sur Espace à l’arrivée de la balle.");
        pass = Line(3, "PASSE", "");
        Line(4, "TRANSFERT", Main.VrActive ? "Serre l’autre main et ouvre la première." : "Dans l’atelier, appuie sur F.");
        move = Line(5, "MOUVEMENT", "");
        ActionKey(3, "X", "RETOUR");
        cursor = ArenaUi.Plate(this, new(.028f, .028f), new(0, 0, .02f), new Color("198bff"), 4, 115);
        SetHelp(false);
    }

    void ActionKey(int i, string key, string text)
    {
        var root = i == 3 ? guide : actions;
        bool primary = i == 0;
        var plate = ArenaUi.Plate(root, new(1.06f, .193f), new(0, Y[i], -.015f),
            primary ? ArenaUi.Lime : ArenaUi.Soft, primary ? 2 : 1, 106);
        faces[i] = (ShaderMaterial)plate.MaterialOverride;
        ArenaUi.Plate(root, new(.109f, .109f), new(-.389f, Y[i], -.008f), ArenaUi.Ink, 3, 107);
        ArenaUi.Text(root, key, new(-.389f, Y[i], 0), .066f, Colors.White, true, 110);
        labels[i] = ArenaUi.Text(root, text, new(.047f, Y[i], 0), .081f, primary ? ArenaUi.Ink : Colors.White, true, 110);
    }

    public void Open(Camera3D camera)
    {
        var yaw = camera.GlobalBasis.GetEuler().Y;
        var basis = new Basis(Vector3.Up, yaw);
        GlobalTransform = new Transform3D(basis, camera.GlobalPosition - basis.Z * Distance);
        previousMouse = Input.MouseMode;
        if (!Main.VrActive && DisplayServer.GetName() != "headless") Input.MouseMode = Input.MouseModeEnum.Visible;
        Visible = true;
        SetHelp(false);
        bool tutorial = ShowcaseDirector.Instance?.Tuto != null;
        mode.Text = Main.VrActive ? "B   ·   Activer ou couper la trace locale" : "Choisis avec la souris ou le clavier";
        if (RoomClient.Current != null) mode.Text = "Le match continue dans la salle.";
        launch.Text = !Main.VrActive ? "Maintiens puis relâche le clic gauche." :
            ShowcaseSettings.Compact ? "Lance au geste ou presse la gâchette côté balle." :
            Main.Salon ? "Maintiens puis relâche la gâchette." : "Vise, avance la main et relâche la poignée.";
        pass.Text = Main.VrActive ? "Balle en main, appuie sur A." : "Vise ton partenaire et lance.";
        move.Text = !Main.VrActive ? "ZQSD ou WASD et souris" :
            tutorial ? "Y pour refaire. A pour sauter, sauf à la passe." :
            !Main.Salon ? "Marche dans l’arène." :
            ShowcaseSettings.Compact ? "X avance, Y recule. A à vide pour revenir." : "Maintiens X, vise le sol et relâche.";
    }

    public void Close()
    {
        if (Visible && !Main.VrActive && DisplayServer.GetName() != "headless") Input.MouseMode = previousMouse;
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
            labels[hovered].Modulate = hovered == 0 ? ArenaUi.Ink : Colors.White;
        }
        hovered = next;
        if (hovered < 0) return;
        faces[hovered].SetShaderParameter("active", 1f);
        labels[hovered].Modulate = ArenaUi.Ink;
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
        if (forward && Mathf.Abs(p.X) < .51f)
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
