using Godot;
using System;
using System.IO;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace EvaArene;

/// <summary>Connexion directe à un PC de la salle. Ni compte, ni relais Internet.</summary>
public partial class RoomDialer : Node3D
{
    internal Action? Back;
    TcpClient? tcp;
    Task? pending;
    RoomWire? wire;
    ulong deadline;
    string input = "";
    Label3D display = null!, help = null!;
    bool entering, manual;
    Sprite3D status=null!;
    RoomDiscovery? discovery;
    VrButton3D mode = null!, other = null!, join = null!, retry = null!;
    readonly List<VrButton3D> keypad = new();
    readonly RoomList rooms = new();
    int selected;
    ulong searchEnd, decideAt;
    StableEyes eyes;
    string? deferredIp;
    string connecting = "";
    static bool attempted;

    public override void _Ready()
    {
        ArenaUi.Pane(this,"Connexion",new(2.067f,1.482f),Vector3.Zero);
        ArenaUi.Icon(this,"wifi",new(-.827f,.563f,0),.106f,ArenaUi.DeepTeal);
        ArenaUi.Caption(this,"Salle PC",-.71f,.563f,.103f,ArenaUi.Carbon,true,HorizontalAlignment.Left);
        display=ArenaUi.Caption(this,"",.882f,.558f,.063f,ArenaUi.DeepTeal,true,HorizontalAlignment.Right);
        ArenaUi.Rule(this,new(0,.41f,0),1.81f,ArenaUi.Stroke);
        help=ArenaUi.Caption(this,"",0,-.565f,.053f,ArenaUi.Slate);
        status=ArenaUi.Icon(this,"salle",new(0,.207f,0),.176f,ArenaUi.Slate);

        string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "Effacer" };
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            keypad.Add(Make(key, (i % 3 - 1) * .267f, .22f - i / 3 * .182f, .245f, () => Type(key)));
        }
        mode = Make("Saisir IP", -.688f, .22f, .462f, () => { Cancel(); Search(!manual); });
        other = Make("Autre PC", .67f, .015f, .46f, () => {
            if (rooms.Count > 1) { selected = (selected + 1) % rooms.Count; Choose(); }
        });
        join = Make("Rejoindre", 0, .015f, .78f, () => {
            if (selected < rooms.Count) Connect(rooms[selected]);
        });
        retry = Make("Relancer", 0, -.19f, .78f, () => Search(false));
        Make("USB", -.688f, .015f, .462f, JoinUsb);
        Make("Retour", -.688f, -.194f, .462f, () => { Cancel(); Back?.Invoke(); });
        keypad.Add(Make("OK", .671f, -.046f, .456f, Validate));
        Visible = false;
    }

    VrButton3D Make(string key, float x, float y, float width, Action action)
    {
        var b = new VrButton3D { Name = key == "." ? "Point" : key, Id = "pad", Text = key,
            Size = new(width, .157f), Position = new(x, y, 0), Tint = ArenaUi.Gold, Pressed = action };
        AddChild(b);
        b.SetAvailable(false);
        return b;
    }

    public void ShowPage(bool show)
    {
        Visible = show;
        foreach (var child in GetChildren()) if (child is VrButton3D button) button.SetAvailable(show);
        Cancel();
        if (!show) return;
        Search(Main.SimulatedHeadset);
        if (!attempted && Main.Args.TryGetValue("join", out string? ip))
        {
            attempted = true;
            Connect(ip);
        }
    }

    void Search(bool byHand)
    {
        discovery?.Dispose();
        discovery = null;
        input = "";
        selected = 0;
        decideAt = 0;
        eyes=default;
        rooms.Clear();
        manual = byHand;
        status.Visible=!manual;
        mode.SetText(manual ? "Détecter" : "Saisir IP");
        foreach (var key in keypad) key.SetAvailable(manual);
        other.SetAvailable(false);
        join.SetAvailable(false);
        retry.SetAvailable(false);
        if (manual) { Prompt(); return; }
        searchEnd = Time.GetTicksMsec() + 3900;
        display.Text = "Recherche en Wi-Fi…";
        help.Text = "Ouvre la salle sur le même Wi-Fi.";
        try { discovery = new RoomDiscovery(false); }
        catch (Exception) { Search(true); }
    }

    void Found(Guid id, string ip)
    {
        rooms.Add(id, ip);
        if (decideAt != 0) return;
        GD.Print("[Salle] PC détecté en Wi-Fi");
        display.Text = "Salle détectée";
        decideAt = Time.GetTicksMsec() + 900;
    }

    void Choose()
    {
        display.Text = "PC   " + rooms[selected];
        help.Text = rooms.Count > 1 ? $"Salle {selected + 1} sur {rooms.Count}   •   Choisis ton PC puis Rejoindre." :
            "Dernier PC utilisé   •   Vérifie que la salle est ouverte.";
        other.SetAvailable(rooms.Count > 1);
        join.SetAvailable(true);
        retry.SetAvailable(true);
    }

    void Prompt()
    {
        display.Text = input.Length > 0 ? input : "Adresse IP du PC";
        help.Text = "";
    }

    void Type(string key)
    {
        if (tcp != null || wire != null) return;
        if (!manual) return;
        if (key == "Effacer")
        {
            if (input.Length > 0) input = input[..^1];
        }
        else if (input.Length < 15) input += key;
        Prompt();
    }

    void Validate()
    {
        if (!manual) return;
        if (!IPAddress.TryParse(input, out var ip) || ip.ToString() != input || !RoomWire.Private(ip))
        { help.Text = "Vérifie l’adresse du réseau local."; return; }
        Connect(input);
    }

    internal void JoinUsb() => Connect("127.0.0.1");

    void Connect(string ip)
    {
        if (!IPAddress.TryParse(ip, out var host) || !RoomWire.Private(host) || tcp != null || wire != null) return;
        if (Main.VrActive && eyes.Reference==0) { deferredIp=ip; return; }
        discovery?.Dispose();
        discovery = null;
        join.SetAvailable(false);
        other.SetAvailable(false);
        retry.SetAvailable(false);
        foreach (var key in keypad) key.SetAvailable(false);
        connecting = ip;
        tcp = new TcpClient(AddressFamily.InterNetwork);
        pending = tcp.ConnectAsync(host, RoomWire.Port);
        deadline = Time.GetTicksMsec() + 4500;
        display.Text = "Connexion…";
        help.Text = "Le PC doit avoir ouvert la salle.";
    }

    void Cancel()
    {
        deferredIp=null;
        discovery?.Dispose();
        discovery = null;
        tcp?.Dispose();
        wire?.Dispose();
        tcp = null;
        pending = null;
        wire = null;
    }

    public override void _ExitTree() => Cancel();

    public override void _Process(double delta)
    {
        if (entering || !Visible) return;
        // Garder le suivi pendant toute la connexion, y compris si le joueur
        // s'est relevé après avoir choisi la salle en position assise.
        if (Main.VrActive && VrRig.Current is { } rig)
        {
            float y=rig.HeadLocal.Origin.Y;
            bool ready=XrBoot.Focused && (rig.Hands[0].Tracked || rig.Hands[1].Tracked)
                && y is >.70f and <2.3f;
            bool first=eyes.Reference==0;
            eyes.Observe(ready ? y : 0,(float)delta);
            if (first && (discovery!=null || deferredIp!=null))
            {
                searchEnd=Time.GetTicksMsec()+3900;
                display.Text=ready ? "Calibrage…" : "Prends tes manettes";
                help.Text="Garde ta position de jeu un instant.";
                if (eyes.Reference==0) return;
                display.Text="Recherche en Wi-Fi…";
                help.Text="Ouvre la salle sur le même Wi-Fi.";
            }
            if (deferredIp is { } address)
            {
                deferredIp=null;
                Connect(address);
            }
        }
        if (pending == null && wire == null)
        {
            if (discovery == null) return;
            discovery.Poll(Found);
            ulong now = Time.GetTicksMsec();
            if (rooms.Count > 0 ? now >= decideAt : now >= searchEnd)
            {
                string? previous = discovery.Previous;
                discovery.Dispose();
                discovery = null;
                if (rooms.Single is string ip) Connect(ip);
                else if (rooms.Count > 1) Choose();
                else if (previous != null) { rooms.Add(Guid.Empty, previous); Choose(); }
                else
                {
                    display.Text = "Aucun PC détecté";
                    retry.SetAvailable(true);
                    help.Text = "Vérifie le Wi-Fi ou utilise Saisir IP.";
                }
            }
            return;
        }
        try
        {
            if (Time.GetTicksMsec() > deadline) throw new IOException("Délai dépassé");
            if (pending != null && pending.IsCompleted)
            {
                pending.GetAwaiter().GetResult();
                wire = new RoomWire(tcp!);
                tcp = null;
                pending = null;
                wire.Send(w =>
                {
                    w.Write(RoomWire.Protocol);
                    w.Write(Main.Salon);
                    w.Write(ShowcaseSettings.LeftHanded);
                });
            }
            wire?.Poll(r =>
            {
                if (r.ReadInt32() != RoomWire.Protocol) throw new InvalidDataException();
                int seat = r.ReadByte();
                if (seat >= 4) throw new InvalidDataException();
                var court=Courts.Read(r);
                if (!Main.SimulatedHeadset) RoomDiscovery.Remember(connecting);
                RoomClient.Pending = (wire!,seat,court,Main.Salon,eyes.Reference);
                wire = null;
                entering = true;
            });
            if (entering)
            {
                Haptics.Unbind();
                PlayArea.Reset();
                GameEvents.ClearAll();
                GetTree().ReloadCurrentScene();
            }
        }
        catch (Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
        {
            Cancel();
            if (manual) { foreach (var key in keypad) key.SetAvailable(true); Prompt(); }
            else if (rooms.Count > 0) Choose();
            else { display.Text = "PC inaccessible"; retry.SetAvailable(true); }
            help.Text = "Connexion impossible. Vérifie la salle et les places libres.";
            GD.Print("[Salle] échec de connexion, ", e.Message);
        }
    }
}
