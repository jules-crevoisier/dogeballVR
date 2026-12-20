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
    RoomDiscovery? discovery;
    VrButton3D mode = null!, other = null!, join = null!, retry = null!;
    readonly List<VrButton3D> keypad = new();
    readonly RoomList rooms = new();
    int selected;
    ulong searchEnd, decideAt;
    string connecting = "";
    static bool attempted;

    public override void _Ready()
    {
        ArenaUi.Text(this, "SALLE PC", new(0, .557f, 0), .137f, Colors.White, true);
        display = ArenaUi.Text(this, "", new(0, .39f, 0), .069f, ArenaUi.Lime);
        help = ArenaUi.Text(this, "", new(0, -.562f, 0), .048f, Colors.White);
        help.OutlineSize = display.OutlineSize = 12;
        help.OutlineModulate = display.OutlineModulate = ArenaUi.Ink;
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
            Size = new(width, .157f), Position = new(x, y, 0), Tint = ArenaUi.Lime, Pressed = action };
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
        Search(false);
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
        rooms.Clear();
        manual = byHand;
        mode.SetText(manual ? "Détecter" : "Saisir IP");
        foreach (var key in keypad) key.SetAvailable(manual);
        other.SetAvailable(false);
        join.SetAvailable(false);
        retry.SetAvailable(false);
        if (manual) { Prompt(); return; }
        searchEnd = Time.GetTicksMsec() + 3900;
        display.Text = "Recherche en Wi-Fi…";
        help.Text = "Ouvre Salle-LAN sur le PC du même réseau.";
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
        help.Text = "Saisis l’adresse locale du PC puis OK.";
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
        discovery?.Dispose();
        discovery = null;
        join.SetAvailable(false);
        other.SetAvailable(false);
        retry.SetAvailable(false);
        connecting = ip;
        tcp = new TcpClient(AddressFamily.InterNetwork);
        pending = tcp.ConnectAsync(host, RoomWire.Port);
        deadline = Time.GetTicksMsec() + 4500;
        display.Text = "Connexion…";
        help.Text = "Le PC doit avoir ouvert la salle.";
    }

    void Cancel()
    {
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
        if (entering) return;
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
                wire.Send(w => w.Write(RoomWire.Protocol));
            }
            wire?.Poll(r =>
            {
                if (r.ReadInt32() != RoomWire.Protocol) throw new InvalidDataException();
                int seat = r.ReadByte();
                if (seat >= 4) throw new InvalidDataException();
                RoomDiscovery.Remember(connecting);
                RoomClient.Pending = (wire!, seat);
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
            if (manual) Prompt();
            else if (rooms.Count > 0) Choose();
            else { display.Text = "PC inaccessible"; retry.SetAvailable(true); }
            help.Text = "Connexion impossible. Vérifie la salle et les places libres.";
            GD.Print("[Salle] échec de connexion, ", e.Message);
        }
    }
}
