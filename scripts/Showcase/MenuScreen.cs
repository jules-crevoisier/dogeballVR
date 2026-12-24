using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Accueil au rond central, calé une seule fois à l’ouverture.</summary>
public partial class MenuScreen : Node3D
{
    public const float Radius = 1.43f;
    public event Action<GameMode>? ModeChosen;
    public event Action? CurveLesson;
    public event Action<bool>? SalonToggled;
    public event Action<bool>? LeftHandedToggled;
    public readonly Dictionary<string, VrButton3D> Buttons = new();
    public bool Salon { get; private set; }
    public bool LeftHanded { get; private set; }
    readonly Node3D balcony = new() { Name = "Terrain" };
    const float BallY = -.158f;
    const float TileTilt = .30f;   // ≈ 17°
    readonly Node3D serve = new() { Name="Accueil", Position=Vector3.Forward*Radius };
    Label3D arenaName=null!, deck=null!;
    readonly Node3D settings = new() { Name = "Reglages", Position = Vector3.Forward * Radius };
    readonly RoomDialer dialer = new() { Name = "Salle", Position = Vector3.Forward * Radius };
    Label3D details = null!;

    public override void _Ready()
    {
        if (!courtLoaded) { courtLoaded = true; LoadSavedCourt(); }
        Salon = Main.Salon;
        LeftHanded = ShowcaseSettings.LeftHanded;
        AddChild(balcony);
        Halle.Lobby(balcony);
        AddChild(serve);
        AddChild(settings);
        if (!Main.HeadsetView && GetViewport().GetCamera3D() is { } camera && DisplayServer.GetName() != "headless")
        {
            var mouse = new VrPointer { Name = "Souris" };
            AddChild(mouse);
            mouse.InitMouse(camera);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        AddChild(dialer);
        dialer.Back = () => ShowSettings(false);
        var middle=ArenaUi.Pane(serve,"Match",new(.876f,1.14f),new(0,-.29f,-.13f));
        arenaName=ArenaUi.Caption(middle,"",0,.497f,.07f,ArenaUi.Carbon,true);
        deck=ArenaUi.Caption(middle,"",0,.43f,.046f,ArenaUi.Slate);
        var left=Wing(serve,"Activités",-1);
        var right=Wing(serve,"Commandes",1);
        Add("match","Jouer","",0,BallY,new(.466f,.466f),()=>ModeChosen?.Invoke(GameMode.Vitrine));
        Add("tuto","Tutoriel solo","Lancer, attraper, parer",0,.104f,new(.542f,.179f),()=>ModeChosen?.Invoke(GameMode.Tuto),left);
        Add("spectacle","Spectateur","",0,-.104f,new(.542f,.179f),()=>ModeChosen?.Invoke(GameMode.Spectacle),left);
        Add("salle","Salle PC","Entraînement à 2 ou match",0,.104f,new(.542f,.179f),OpenRoom,right);
        Add("options","Réglages","",0,-.104f,new(.542f,.179f),()=>ShowSettings(true),right);
        // Choix du terrain à l'accueil : cinq grandes vignettes en arc juste au-dessus du panneau central, chacune
        // tournée vers le joueur, à viser ou à toucher.
        for(int i=0;i<Courts.Count;i++)
        {
            int court=i;
            float a=(i-(Courts.Count-1)*.5f)*TileStep;
            // lacet vers le joueur, puis inclinées vers ses yeux (elles sont au-dessus du regard)
            var at=new Transform3D(new Basis(Vector3.Up,-a)*new Basis(Vector3.Right,TileTilt),new Vector3(Mathf.Sin(a)*TileRadius,TileY,-Mathf.Cos(a)*TileRadius));
            Add("terrain_"+i,Courts.Titles[i],"",0,0,new(.405f,.335f),()=>ChooseCourt((CourtId)court),null,at);
        }
        BuildSettings();
        ShowSettings(false);
        if ((Main.Args.ContainsKey("join") && (Main.VrActive || Main.SimulatedHeadset)) || (Main.VrActive && FileAccess.FileExists("user://salle-wifi.once") &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath("user://salle-wifi.once")) == Error.Ok)) OpenRoom();
        // Démarrage groupé facultatif par le régisseur USB. Une seule connexion, uniquement vers la boucle locale.
        if (Main.VrActive && FileAccess.FileExists("user://salle-usb.once") &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath("user://salle-usb.once")) == Error.Ok)
        {
            OpenRoom();
            dialer.JoinUsb();
        }
        Place(Vector3.Zero, 0f, 1.5f);
    }

    public override void _ExitTree()
    {
        if (HasNode("Souris")) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    static Node3D Wing(Node3D root,string name,int side) =>
        ArenaUi.Pane(root,name,new(.641f,.544f),new(side*.733f,-.197f,.068f),-side*.433f);

    void BuildSettings()
    {
        var body=ArenaUi.Pane(settings,"Préférences",new(1.09f,1.125f),Vector3.Zero);
        var effects=ArenaUi.Pane(settings,"Lancers",new(.555f,.882f),new(.836f,0,.097f),-.47f);
        ArenaUi.Caption(body,"Réglages",-.451f,.428f,.087f,ArenaUi.Carbon,true,HorizontalAlignment.Left);
        Add("salon","","Espace",0,.241f,new(.964f,.141f),ToggleSalon,body);
        Add("turn","","Lancer",0,.077f,new(.964f,.141f),ToggleTurn,body);
        Add("gaucher","","Main",0,-.087f,new(.964f,.141f),ToggleLeft,body);
        Add("posture","","Posture",0,-.251f,new(.964f,.141f),TogglePosture,body);
        Add("retour","Retour","",.274f,-.427f,new(.407f,.132f),()=>ShowSettings(false),body);
        details=ArenaUi.Caption(body,"",-.445f,-.429f,.042f,ArenaUi.Slate,false,HorizontalAlignment.Left);
        ArenaUi.Caption(effects,"Effets",-.21f,.316f,.064f,ArenaUi.Carbon,true,HorizontalAlignment.Left);
        ArenaUi.Icon(effects,"arcs",new(0,.085f,.002f),.391f,Colors.White);
        ArenaUi.Caption(effects,"Serre une poignée pour\ncourber, deux pour lober.",0,-.113f,.038f,ArenaUi.Slate);
        Add("courbe","S’entraîner","",0,-.286f,new(.471f,.147f),()=>CurveLesson?.Invoke(),effects);
    }

    /// <summary>Vignettes de terrain : écart angulaire (rad), rayon (m) et hauteur du centre par rapport aux yeux (m).</summary>
    const float TileStep=.285f, TileRadius=1.52f, TileY=.47f;

    void Add(string id, string text, string caption, float x, float y, Vector2 size, Action onPress, Node3D? pane=null, Transform3D? at=null)
    {
        // Les zones de clic prennent la même orientation que les panneaux.
        // On les laisse directement sous Menu pour les deux rayons et la souris.
        var b = new VrButton3D {
            Id=id, Text=text, Caption=caption, Name="Bouton_"+id, Pressed=onPress, Size=size,
            Transform=at ?? (pane==null ? serve.Transform : pane.GetParent<Node3D>().Transform*pane.Transform)
                * new Transform3D(Basis.Identity,new Vector3(x,y,0))
        };
        AddChild(b);
        Buttons[id] = b;
    }

    void OpenRoom()
    {
        if (!Main.VrActive && !Main.SimulatedHeadset && Main.Mode!=GameMode.Test)
        {
            Main.Instance?.HostFromLobby();
            return;
        }
        serve.Visible = settings.Visible = false;
        foreach (var button in Buttons.Values) button.SetAvailable(false);
        dialer.ShowPage(true);
    }

    void ShowSettings(bool open)
    {
        dialer.ShowPage(false);
        serve.Visible = !open;
        settings.Visible = open;
        foreach (var (id, button) in Buttons)
            button.SetAvailable(open == (id is "salon" or "turn" or "gaucher" or "posture" or "courbe" or "retour"));
        UpdateToggles();
    }

    void ChooseCourt(CourtId id)
    {
        Main.SelectedCourt=id;
        // au casque, la carte choisie est gardée pour la prochaine ouverture du jeu
        if (Main.VrActive) using (var f=FileAccess.Open(CourtFile,FileAccess.ModeFlags.Write)) f?.StoreString(((int)id).ToString());
        UpdateToggles();
    }

    const string CourtFile="user://carte.txt";
    static bool courtLoaded;

    static void LoadSavedCourt()
    {
        if (!Main.VrActive || !FileAccess.FileExists(CourtFile)) return;
        using var f=FileAccess.Open(CourtFile,FileAccess.ModeFlags.Read);
        if (f!=null && int.TryParse(f.GetAsText().Trim(),out int i) && i>=0 && i<Courts.Count) Main.SelectedCourt=(CourtId)i;
    }

    void ToggleSalon() { Salon = !Salon; UpdateToggles(); SalonToggled?.Invoke(Salon); }
    void ToggleLeft() { LeftHanded = !LeftHanded; UpdateToggles(); LeftHandedToggled?.Invoke(LeftHanded); }

    void ToggleTurn()
    {
        if (!Salon) return;
        ShowcaseSettings.Physical = !ShowcaseSettings.Physical;
        UpdateToggles();
    }

    void TogglePosture()
    {
        if (!Salon || !ShowcaseSettings.Physical) return;
        ShowcaseSettings.Posture=ShowcaseSettings.Posture switch {
            TestPosture.Auto => TestPosture.Seated,
            TestPosture.Seated => TestPosture.Standing,
            _ => TestPosture.Auto
        };
        UpdateToggles();
    }

    void UpdateToggles()
    {
        var selected=Main.SelectedCourt;
        arenaName.Text=Courts.Title(selected);
        deck.Text=Courts.Descriptions[(int)selected];
        ArenaUi.Fit(deck,.8f,.046f);
        Buttons["match"].ShowPreview(VrButton3D.Thumbnail(selected));
        for(int i=0;i<Courts.Count;i++) Buttons["terrain_"+i].SetChosen(i==(int)selected);
        Buttons["salon"].SetText(Salon ? ShowcaseSettings.Physical ? "Test 2 m" : "Salon" : "Arène EVA");
        Buttons["turn"].SetText(!Salon ? "Geste EVA" : ShowcaseSettings.Physical ? "Au geste" : "Gâchette");
        Buttons["turn"].SetAvailable(settings.Visible, Salon);
        Buttons["gaucher"].SetText(LeftHanded ? "Gauche" : "Droite");
        bool test=Salon && ShowcaseSettings.Physical;
        Buttons["posture"].SetText(!test ? "Réelle" : ShowcaseSettings.Posture switch {
            TestPosture.Seated => "Assis", TestPosture.Standing => "Debout", _ => "Auto"
        });
        Buttons["posture"].SetAvailable(settings.Visible, test);
        details.Text = !Salon ? "Marche libre   15 × 8 m" : test ? "X et Y changent de poste." : "X pour se déplacer.";
        ArenaUi.Fit(details,.49f,.041f);
    }

    public void Place(Vector3 head, float yaw, float eyeHeight)
    {
        var center = new Vector3(head.X, head.Y > .1f ? head.Y : eyeHeight, head.Z);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), center);
        balcony.Position = Vector3.Down * center.Y;
    }
}

public enum TestPosture { Auto, Seated, Standing }

public static class ShowcaseSettings
{
    public static TestPosture Posture=TestPosture.Auto;
    public static bool Physical = true;
    public static bool Compact => Main.Salon && Physical;
    public static bool LeftHanded;
}
