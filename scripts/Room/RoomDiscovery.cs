using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Godot;

namespace EvaArene;

/// <summary>Découverte IPv4 limitée au LAN. Une même salle peut répondre sur plusieurs interfaces.</summary>
internal sealed class RoomDiscovery : IDisposable
{
    readonly Socket socket;
    readonly byte[] data = new byte[64];
    readonly byte[] query, reply;
    readonly bool host;
    readonly List<IPAddress> destinations = new();
    readonly HashSet<IPAddress> found = new();
    ulong next;
    int attempts;
    internal string? Previous { get; private set; }

    internal static IPAddress Broadcast(IPAddress ip, IPAddress mask)
    {
        var a = ip.GetAddressBytes();
        var m = mask.GetAddressBytes();
        for (int i = 0; i < 4; i++) a[i] |= (byte)~m[i];
        return new IPAddress(a);
    }

    internal RoomDiscovery(bool server)
    {
        host = server;
        query = Encoding.ASCII.GetBytes("DBVR?"+RoomWire.Protocol.ToString("X8")+Guid.NewGuid().ToString("N"));
        reply = new byte[query.Length + 16];
        query.CopyTo(reply, 0);
        if (host) Guid.NewGuid().TryWriteBytes(reply.AsSpan(query.Length));
        reply[4] = (byte)'!';
        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Blocking = false;
            socket.Bind(new IPEndPoint(IPAddress.Any, host ? RoomWire.Port : 0));
            if (server) return;
            socket.EnableBroadcast = true;
            destinations.Add(IPAddress.Broadcast);
            // Certaines versions d'Android restreignent l'énumération des interfaces.
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType is not (NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)) continue;
                    foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (!RoomWire.Private(unicast.Address) || IPAddress.IsLoopback(unicast.Address)) continue;
                        var b = Broadcast(unicast.Address, unicast.IPv4Mask);
                        if (RoomWire.Private(b) && b != unicast.Address && !destinations.Contains(b)) destinations.Add(b);
                    }
                }
            }
            catch (Exception e) { GD.Print("[Salle] Diffusion simple : ", e.GetType().Name); }
            var saved = new ConfigFile();
            if (saved.Load("user://salle.cfg") == Error.Ok &&
                IPAddress.TryParse(saved.GetValue("lan","pc","").AsString(),out var pc) &&
                RoomWire.Private(pc) && !IPAddress.IsLoopback(pc))
            {
                Previous = pc.ToString();
                destinations.Add(pc);
            }
        }
        catch { socket.Dispose(); throw; }
    }

    internal static void Remember(string ip)
    {
        if (!IPAddress.TryParse(ip, out var a) || IPAddress.IsLoopback(a) || !RoomWire.Private(a)) return;
        var cfg = new ConfigFile();
        cfg.SetValue("lan","pc",ip);
        cfg.Save("user://salle.cfg");
    }

    void Send(byte[] packet, EndPoint destination)
    {
        try { socket.SendTo(packet, destination); }
        catch (SocketException) { } // Réseau changé, interface indisponible ou diffusion bloquée.
    }

    internal void Poll(Action<Guid,string>? onRoom = null)
    {
        ulong now = Time.GetTicksMsec();
        if (!host && attempts < 5 && now >= next)
        {
            attempts++;
            next = now + 730;
            foreach (var ip in destinations) Send(query, new IPEndPoint(ip, RoomWire.Port));
        }
        for (int i = 0; i < 8; i++)
        {
            try
            {
                if (!socket.Poll(0, SelectMode.SelectRead)) break;
                EndPoint src = new IPEndPoint(IPAddress.Any, 0);
                int n = socket.ReceiveFrom(data, ref src);
                var from = (IPEndPoint)src;
                if (n != (host ? query.Length : reply.Length) || !RoomWire.Private(from.Address) || IPAddress.IsLoopback(from.Address)) continue;
                if (host)
                {
                    if (!data.AsSpan(0,13).SequenceEqual(query.AsSpan(0,13))) continue;
                    data.AsSpan(13,n-13).CopyTo(reply.AsSpan(13));
                    Send(reply, src);
                }
                else if (from.Port == RoomWire.Port && data.AsSpan(0,query.Length).SequenceEqual(reply.AsSpan(0,query.Length)) && found.Count < 8 && found.Add(from.Address))
                    onRoom?.Invoke(new Guid(data.AsSpan(query.Length,16)), from.Address.ToString());
            }
            catch (SocketException) { break; }
        }
    }

    public void Dispose() => socket.Dispose();
}

/// <summary>Une seule destination par salle, même si le PC a aussi un adaptateur virtuel.</summary>
internal sealed class RoomList
{
    readonly List<(Guid Id, string Ip)> entries = new();
    public int Count => entries.Count;
    public string this[int i] => entries[i].Ip;
    public void Add(Guid id, string ip)
    {
        int i = entries.FindIndex(e => e.Id == id);
        if (i < 0) entries.Add((id,ip));
        else if (ip.StartsWith("192.168.", StringComparison.Ordinal)) entries[i] = (id,ip);
    }
    public string? Single => Count == 1 ? this[0] : null;
    public void Clear() => entries.Clear();
}
