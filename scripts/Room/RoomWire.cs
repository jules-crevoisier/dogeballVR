using Godot;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace EvaArene;

/// <summary>Une connexion TCP locale par joueur, transport ordonné, sans désérialisation d'objets.</summary>
internal sealed class RoomWire : IDisposable
{
    // Le banc local et la salle de jeu peuvent tourner sur le même PC.
    internal static int Port => Main.Flags.Contains("room-test") ? 39714 : 39710;
    internal const int Protocol = 0x4442560D;
    readonly TcpClient client;
    readonly byte[] received = new byte[8192];
    readonly MemoryStream output = new(2048);
    readonly BinaryWriter writer;
    int count, sent;
    internal ulong LastRx { get; private set; } = Time.GetTicksMsec();
    internal static bool Private(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var a = ip.GetAddressBytes();
        return IPAddress.IsLoopback(ip) || a[0] == 10 || (a[0] == 192 && a[1] == 168) ||
            (a[0] == 172 && a[1] >= 16 && a[1] <= 31);
    }

    internal RoomWire(TcpClient tcp)
    {
        client = tcp;
        client.NoDelay = true;
        client.Client.Blocking = false;
        writer = new BinaryWriter(output);
    }

    public void Dispose()
    {
        client.Dispose();
        writer.Dispose();
    }

    bool Flush()
    {
        if (sent == output.Length) return true;
        int n = client.Client.Send(output.GetBuffer(), sent, (int)output.Length - sent, SocketFlags.None, out var error);
        if (error == SocketError.WouldBlock) return false;
        if (error != SocketError.Success || n <= 0) throw new IOException("Connexion interrompue");
        sent += n;
        return sent == output.Length;
    }

    internal bool Send(Action<BinaryWriter> payload)
    {
        if (!Flush()) return false;
        output.SetLength(0);
        writer.Write((ushort)0);
        payload(writer);
        if (output.Length > received.Length) throw new InvalidDataException();
        output.Position = 0;
        writer.Write((ushort)(output.Length - 2));
        sent = 0;
        Flush();
        return true;
    }

    internal void Poll(Action<BinaryReader> read)
    {
        Flush();
        if (Time.GetTicksMsec() - LastRx > 8000) throw new IOException("Délai dépassé");
        var socket = client.Client;
        for (int batch = 0; batch < 4 && socket.Poll(0, SelectMode.SelectRead); batch++)
        {
            int n = socket.Receive(received, count, received.Length - count, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) break;
            if (error != SocketError.Success || n == 0) throw new IOException("Connexion fermée");
            count += n;
            int pos = 0;
            while (count - pos >= 2)
            {
                int length = received[pos] | (received[pos + 1] << 8);
                if (length == 0 || length > received.Length - 2) throw new InvalidDataException();
                if (count - pos < length + 2) break;
                using var input = new MemoryStream(received, pos + 2, length, false);
                using var reader = new BinaryReader(input);
                read(reader);
                if (input.Position != length) throw new InvalidDataException();
                LastRx = Time.GetTicksMsec();
                pos += length + 2;
            }
            if (pos > 0) { count -= pos; Buffer.BlockCopy(received, pos, received, 0, count); }
        }
    }

    internal static void Vector(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
    internal static Vector3 Vector(BinaryReader r, float limit = 100)
    {
        var v = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        if (!v.IsFinite() || v.LengthSquared() > limit * limit) throw new InvalidDataException();
        return v;
    }

    internal static void Pose(BinaryWriter w, Transform3D pose)
    {
        Vector(w, pose.Origin);
        var q = pose.Basis.Orthonormalized().GetRotationQuaternion();
        w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W);
    }
    internal static Transform3D Pose(BinaryReader r)
    {
        var pos = Vector(r, 30);
        var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        if (!q.IsFinite() || Mathf.Abs(q.LengthSquared() - 1) > .05f) throw new InvalidDataException();
        return new Transform3D(new Basis(q.Normalized()), pos);
    }
}
