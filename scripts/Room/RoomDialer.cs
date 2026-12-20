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
    bool entering;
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
        Make("USB", -.659f, .122f, .427f, JoinUsb);
        Make("Retour", -.659f, -.104f, .427f, () => { Cancel(); Back?.Invoke(); });
        Make("OK", .643f, 0, .38f, Validate);
        Visible = false;
    }

    void Make(string key, float x, float y, float width, Action action)
    {
        var b = new VrButton3D { Name = key == "." ? "Point" : key, Id = "pad", Text = key,
            Size = new(width, .157f), Position = new(x, y, 0), Tint = ArenaUi.Lime, Pressed = action };
        AddChild(b);
        b.SetAvailable(false);
    }

    public void ShowPage(bool show)
    {
        Visible = show;
        foreach (var child in GetChildren()) if (child is VrButton3D button) button.SetAvailable(show);
        if (!show) return;
        input = address = "";
        Prompt();
        if (!attempted && Main.Args.TryGetValue("join", out string? ip))
        {
            attempted = true;
            Connect(ip, int.TryParse(Main.Args.GetValueOrDefault("pin"), out int code) ? code : 0);
        }
    }

    void Prompt()
    {
        display.Text = input.Length > 0 ? input : address == "" ? "Adresse IP du PC" : "Code à 4 chiffres";
        help.Text = address == "" ? "USB en liaison directe ou saisis l’adresse du PC puis OK" : "Saisis le code affiché sur le PC puis OK";
    }

    void Type(string key)
    {
        if (tcp != null || wire != null) return;
        if (key == "Effacer")
        {
            if (input.Length > 0) input = input[..^1];
            else address = "";
        }
        else if (input.Length < (address == "" ? 15 : 4) && (key != "." || address == "")) input += key;
        Prompt();
    }

    void Validate()
    {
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
        pin = code;
        tcp = new TcpClient(AddressFamily.InterNetwork);
        pending = tcp.ConnectAsync(host, RoomWire.Port);
        deadline = Time.GetTicksMsec() + 4500;
        display.Text = "Connexion…";
        help.Text = "Le PC doit avoir ouvert la salle.";
    }

    void Cancel()
    {
        tcp?.Dispose();
        wire?.Dispose();
        tcp = null;
        pending = null;
        wire = null;
    }

    public override void _ExitTree() => Cancel();

    public override void _Process(double delta)
    {
        if (entering || (pending == null && wire == null)) return;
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
            Prompt();
            help.Text = "Connexion impossible. Vérifie le PC, le code et les places.";
            GD.Print("[Salle] échec de connexion, ", e.Message);
        }
    }
}
