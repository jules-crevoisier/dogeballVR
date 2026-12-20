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
    int pin;
    ulong deadline;
    string input = "", address = "";
    Label3D display = null!, help = null!;
    bool entering, manual;
    RoomDiscovery? discovery;
    VrButton3D mode = null!, other = null!;
    readonly List<string> rooms = new();
    int selected;
    ulong searchEnd;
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
            Make(key, (i % 3 - 1) * .267f, .22f - i / 3 * .182f, .245f, () => Type(key));
        }
        mode = Make("Saisir IP", -.688f, .22f, .462f, () => { Cancel(); Search(!manual); });
        other = Make("Autre PC", .671f, .22f, .456f, () => {
            if (rooms.Count > 1) { Cancel(); selected = (selected + 1) % rooms.Count; Choose(); }
        });
        Make("USB", -.688f, .015f, .462f, JoinUsb);
        Make("Retour", -.688f, -.194f, .462f, () => { Cancel(); Back?.Invoke(); });
        Make("OK", .671f, -.046f, .456f, Validate);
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
            Connect(ip, int.TryParse(Main.Args.GetValueOrDefault("pin"), out int code) ? code : 0);
        }
    }

    void Search(bool byHand)
    {
        discovery?.Dispose();
        discovery = null;
        input = address = "";
        selected = 0;
        rooms.Clear();
        manual = byHand;
        mode.SetText(manual ? "Détecter" : "Saisir IP");
        other.SetAvailable(false);
        if (!manual)
        {
            searchEnd = Time.GetTicksMsec() + 3900;
            try { discovery = new RoomDiscovery(false); }
            catch (Exception) { Search(true); return; }
        }
        Prompt();
    }

    void Found(string ip)
    {
        rooms.Add(ip);
        if (rooms.Count == 1) Choose();
        else if (input.Length == 0 && selected == 0 && ip.StartsWith("192.168.", StringComparison.Ordinal) &&
                 !rooms[0].StartsWith("192.168.", StringComparison.Ordinal))
        {
            (rooms[0], rooms[^1]) = (rooms[^1], rooms[0]);
            Choose();
        }
        other.SetAvailable(rooms.Count > 1);
    }

    void Choose()
    {
        input = "";
        address = rooms[selected];
        GD.Print("[Salle] PC détecté en Wi-Fi");
        Prompt();
    }

    void Prompt()
    {
        if (!manual)
        {
            display.Text = address == "" ? "Recherche en Wi-Fi…" : input.Length == 0 ? "Code à 4 chiffres" : input;
            help.Text = address == "" ? "Ouvre Salle-LAN sur le PC du même réseau." :
                "PC  " + address + "    ·    Entre le code affiché sur son écran puis OK";
            return;
        }
        display.Text = input.Length > 0 ? input : address == "" ? "Adresse IP du PC" : "Code à 4 chiffres";
        help.Text = address == "" ? "USB en liaison directe ou saisis l’adresse du PC puis OK" : "Saisis le code affiché sur le PC puis OK";
    }

    void Type(string key)
    {
        if (tcp != null || wire != null) return;
        if (!manual && address == "") return;
        if (key == "Effacer")
        {
            if (input.Length > 0) input = input[..^1];
            else if (manual) address = "";
        }
        else if (input.Length < (address == "" ? 15 : 4) && (key != "." || address == "")) input += key;
        Prompt();
    }

    void Validate()
    {
        if (tcp != null || wire != null || (!manual && address == "")) return;
        if (address == "")
        {
            if (!IPAddress.TryParse(input, out var ip) || ip.ToString() != input || !RoomWire.Private(ip))
            { help.Text = "Vérifie l’adresse du réseau local."; return; }
            address = input;
            input = "";
            Prompt();
        }
        else if (input.Length == 4 && int.TryParse(input, out int code)) Connect(address, code);
    }

    internal void JoinUsb() => Connect("127.0.0.1", 0);

    void Connect(string ip, int code)
    {
        if (!IPAddress.TryParse(ip, out var host) || !RoomWire.Private(host) || tcp != null || wire != null) return;
        connecting = ip;
        pin = code;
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
            if (Time.GetTicksMsec() > searchEnd)
            {
                string? previous = discovery.Previous;
                discovery.Dispose();
                discovery = null;
                if (rooms.Count == 0 && previous != null)
                {
                    address = previous;
                    Prompt();
                    help.Text = "Dernier PC utilisé   " + address + "    ·    Vérifie le code sur son écran.";
                }
                else if (rooms.Count == 0) { Search(true); help.Text = "Aucun PC trouvé. Relance Détecter ou entre son IP."; }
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
                wire.Send(w => { w.Write(RoomWire.Protocol); w.Write(pin); });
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
            input = "";
            Prompt();
            help.Text = "Connexion impossible. Vérifie le PC, le code et les places.";
            GD.Print("[Salle] échec de connexion, ", e.Message);
        }
    }
}
