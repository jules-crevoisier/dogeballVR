using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace EvaArene;

/// <summary>Le PC arbitre tout le jeu. Les clients n'envoient que la pose et les commandes.</summary>
public partial class RoomHost : Node
{
    internal Main Game = null!;
    TcpListener? server;
    RoomDiscovery? discovery;
    readonly List<Seat> peers = new();
    readonly int[] order = { 0, 2, 1, 3 };
    readonly List<(byte type, Player who, Player? from, ulong ball)> events = new();
    void Catch(Player p, Player? from, Ball b, bool perfect, bool pass) =>
        events.Add(((byte)(pass ? 2 : perfect ? 1 : 0), p, from, b.GetInstanceId()));
    void Parry(Player p, Ball b) => events.Add((3, p, null, b.GetInstanceId()));
    void Hit(Player p, Player? by, Ball b, Vector3 at) => events.Add((4, p, by, b.GetInstanceId()));
    void Pick(Ball b, Player p) => events.Add((5, p, null, b.GetInstanceId()));
    int pin;
    string address = "";
    BroadcastPanel info = null!;
    Camera3D wide = null!;
    bool space;
    ulong beginAt, restartAt;
    bool started;
    int previousCount = -1;
    public static bool Wanted => Main.Flags.Contains("host") && !Main.VrActive;

    // Plusieurs positions peuvent arriver dans le même pas de physique. Le lâcher doit
    // être jugé avec la position et les boutons de SA trame, même si la suivante est déjà là.
    internal readonly record struct PoseFrame(Transform3D Head, Transform3D Left, Transform3D Right, byte Buttons)
    {
        internal static PoseFrame Read(BinaryReader r)
        {
            var head = RoomWire.Pose(r);
            var left = RoomWire.Pose(r);
            var right = RoomWire.Pose(r);
            byte buttons = r.ReadByte();
            if (Mathf.Abs(head.Origin.X) > 10 || Mathf.Abs(head.Origin.Z) > 7 ||
                head.Origin.Y is < -.4f or > 3.8f) throw new InvalidDataException();
            return new(head, left, right, buttons);
        }
        internal bool Tracked(int hand) => (Buttons & (16 << hand)) != 0 &&
            (hand == 0 ? Left : Right).Origin.DistanceTo(Head.Origin) < 1.65f;
    }

    sealed class Seat : IPlayerDriver
    {
        internal readonly RoomWire Wire;
        internal Player? Player;
        internal bool Ready;
        readonly RoomHost host;
        internal Seat(RoomHost owner, RoomWire wire) { host = owner; Wire = wire; }
        PoseFrame latest, atRelease;
        bool pass;
        int release = -1;
        float curve;
        Vector3 velocity, spin;

        internal void Input(BinaryReader r)
        {
            latest = PoseFrame.Read(r);
            pass |= r.ReadBoolean();
            int h = r.ReadSByte();
            if (h != -1)
            {
                if (h != 0 && h != 1) throw new InvalidDataException();
                atRelease = latest;
                release = h;
                velocity = RoomWire.Vector(r, 41);
                spin = RoomWire.Vector(r, 400);
                curve = r.ReadSByte() / 100f;
            }
            Ready = true;
        }

        public void Drive(Player p, double delta)
        {
            if (!Ready) return;
            var input = release >= 0 ? atRelease : latest;
            var (head, left, right, buttons) = input;
            if (p.HeadPos.DistanceSquaredTo(head.Origin) > .49f) p.Teleport(head.Origin);
            p.SetPose(head, left, right, delta);
            p.HandTracked[0] = input.Tracked(0);
            p.HandTracked[1] = input.Tracked(1);
            var phase = MatchDirector.Current?.Phase;
            bool active = (phase is MatchPhase.Playing or MatchPhase.Overtime) && p.HandsActive &&
                Time.GetTicksMsec() - Wire.LastRx < 350;
            p.SetButtons(active && p.HandTracked[0] && (buttons & 1) != 0, active && p.HandTracked[1] && (buttons & 2) != 0,
                active && (buttons & 4) != 0, active && (buttons & 8) != 0);
            if (active && pass && !p.PassToMate()) host.events.Add((6,p,null,0));
            if (release >= 0 && p.HeldBall != null && (!active || !p.HandTracked[release] || (int)p.HeldHand != release))
                host.events.Add((7,p,null,0));
            if (active && release >= 0 && p.HandTracked[release] && p.HeldBall is { } ball &&
                (int)p.HeldHand == release && !p.TryHandOff((HandSide)(1 - release)))
            {
                p.Release((HandSide)release, velocity, spin);
                if (ball.State == BallState.Flying)
                {
                    ball.Curve(curve);
                    if (Main.Flags.Contains("room-test")) GD.Print("[Salle] Tir joueur ", p.Id);
                }
            }
            pass = false;
            release = -1;
        }
    }

    public override void _Ready()
    {
        GameEvents.Caught += Catch;
        GameEvents.Parried += Parry;
        GameEvents.Hit += Hit;
        GameEvents.BallPicked += Pick;
        bool lan = Main.Flags.Contains("lan");
        ProcessPhysicsPriority = -10;
        var layer = new CanvasLayer { Layer = 9 };
        AddChild(layer);
        info = new BroadcastPanel { Game = Game };
        layer.AddChild(info);
        wide = new Camera3D { Name = "PlanLarge", Fov = 77, Position = new(-1.35f, 5.2f, 6.89f) };
        AddChild(wide);
        wide.LookAt(new(0, .68f, 0));
        wide.MakeCurrent();
        info.Wide = true;
        try
        {
            pin = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1000, 10000);
            address = lan ? $"CODE   {pin}     /     " + string.Join("   ", Dns.GetHostAddresses(Dns.GetHostName()).Where(a =>
                RoomWire.Private(a) && !IPAddress.IsLoopback(a)).OrderByDescending(a => a.GetAddressBytes()[0] == 192)) : "USB";
            server = new TcpListener(lan ? IPAddress.Any : IPAddress.Loopback, RoomWire.Port);
            server.Start(8);
            if (lan)
            {
                try { discovery = new RoomDiscovery(true); }
                catch (Exception e) { GD.PushWarning("[Salle] Découverte indisponible : " + e.Message); }
            }
            GD.Print("[Salle] PC en attente sur le port ", RoomWire.Port);
        }
        catch (SocketException e)
        {
            info.Connection = "SALLE INDISPONIBLE";
            GD.PrintErr("[Salle] ", e.Message);
            server = null;
        }
    }

    void Read(Seat peer, BinaryReader r)
    {
        if (peer.Player != null) { peer.Input(r); return; }
        if (r.ReadInt32() != RoomWire.Protocol) throw new InvalidDataException();
        int entered = r.ReadInt32();
        if (!peer.Wire.Local && entered != pin) throw new InvalidDataException();
        int id = order.FirstOrDefault(i => !peers.Any(c => c.Player?.Id == i), -1);
        if (id < 0) throw new IOException("Salle complète");
        var p = Game.Players[id];
        peer.Player = p;
        p.Driver = peer;
        p.IsHuman = true;
        p.Compact = true;
        p.Arcade = false;
        p.SetButtons(false, false, false, false);
        peer.Wire.Send(w => { w.Write(RoomWire.Protocol); w.Write((byte)id); });
        GD.Print($"[Salle] joueur {id} connecté");
    }

    void Disconnect(Seat peer)
    {
        peer.Wire.Dispose();
        peers.Remove(peer);
        if (peer.Player is not { } p || !IsInstanceValid(p)) return;
        p.IsHuman = p.Compact = false;
        p.SetButtons(false, false, false, false);
        p.HandTracked[0] = p.HandTracked[1] = true;
        p.Driver = new BotDriver(p);
        GD.Print($"[Salle] joueur {p.Id} déconnecté, relais par un bot");
    }

    public override void _ExitTree()
    {
        GameEvents.Caught -= Catch;
        GameEvents.Parried -= Parry;
        GameEvents.Hit -= Hit;
        GameEvents.BallPicked -= Pick;
        discovery?.Dispose();
        server?.Stop();
        foreach (var peer in peers) peer.Wire.Dispose();
        peers.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (server == null || Game.Match == null) return;
        discovery?.Poll();
        if (server.Pending())
        {
            var tcp = server.AcceptTcpClient();
            if (peers.Count < 8 && tcp.Client.RemoteEndPoint is IPEndPoint ep && RoomWire.Private(ep.Address))
                peers.Add(new Seat(this, new RoomWire(tcp)));
            else tcp.Dispose();
        }
        for (int i = peers.Count - 1; i >= 0; i--)
        {
            var peer = peers[i];
            try
            {
                peer.Wire.Poll(reader => Read(peer, reader));
                if (peer.Ready) peer.Wire.Send(WriteState);
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
            {
                Disconnect(peer);
            }
        }
        events.Clear();
        int count = peers.Count(p => p.Ready);
        ulong now = Time.GetTicksMsec();
        if (count != previousCount)
        {
            info.Count = count;
            info.Connection = address;
            previousCount = count;
        }
        bool pressed = Input.IsKeyPressed(Key.Space);
        if (pressed && !space && started)
        {
            info.Wide = !info.Wide;
            if (info.Wide) wide.MakeCurrent();
            else ShowcaseDirector.Instance!.Tv!.Camera.MakeCurrent();
        }
        space = pressed;
        info.ShowAddress = Input.IsKeyPressed(Key.I);
        if (!started)
        {
            if (count == 0) { beginAt = 0; return; }
            if (beginAt == 0) beginAt = now + 3500;
            if (now < beginAt && count < 4) return;
            ShowcaseDirector.Instance!.BeginSpectacle();
            Tuning.C.Match.ItemsFromRound = 99;
            started = true;
            info.Wide = false;
            ShowcaseDirector.Instance!.Tv!.Camera.MakeCurrent();
            GD.Print("[Salle] match démarré");
        }
        if (count == 0)
        {
            // Les bots gardent la partie en cours pour une reconnexion.
            info.ShowAddress = true;
        }
        if (Game.Match.Phase == MatchPhase.MatchEnd)
        {
            if (restartAt == 0) restartAt = now + 7000;
            if (now > restartAt && count > 0) { restartAt = 0; Game.Match.StartMatch(); }
        }
    }

    void WriteState(BinaryWriter w)
    {
        var match = Game.Match!;
        w.Write((byte)match.Phase); w.Write((byte)match.Round); w.Write(match.RoundTime); w.Write(match.PhaseTime);
        for (int i = 0; i < 2; i++) { w.Write((byte)match.RoundsWon[i]); w.Write((byte)match.RoundKo[i]); }
        foreach (var p in Game.Players)
        {
            RoomWire.Pose(w, p.Head); RoomWire.Pose(w, p.Hands[0]); RoomWire.Pose(w, p.Hands[1]);
            w.Write((byte)p.Hearts); w.Write((byte)p.Position); w.Write((byte)p.HandsState);
            w.Write(p.Armed); w.Write((byte)p.ChargeTier); w.Write((sbyte)(p.LockTarget?.Id ?? -1)); w.Write(p.LockBlocked);
            w.Write(p.CatchReady01);
            w.Write((byte)Mathf.RoundToInt(p.Charge01 * 255));
            w.Write(p.IsHuman);
            w.Write((sbyte)(p.CounterTarget?.Id ?? -1));
        }
        int n = 0;
        foreach (var b in Ball.All) if (!b.IsQueuedForDeletion()) n++;
        w.Write((byte)n);
        foreach (var b in Ball.All)
        {
            if (b.IsQueuedForDeletion()) continue;
            w.Write(b.GetInstanceId()); w.Write((byte)b.Kind); w.Write((byte)b.State);
            RoomWire.Vector(w, b.GlobalPosition); RoomWire.Vector(w, b.Velocity);
            w.Write((sbyte)(b.Holder?.Id ?? -1)); w.Write((byte)b.HolderHand);
            w.Write((sbyte)(b.LastThrower?.Id ?? -1)); w.Write((sbyte)(b.Target?.Id ?? -1));
            w.Write((byte)b.Tier); w.Write(b.IsPass); w.Write(b.IsCounter);
        }
        w.Write((byte)events.Count);
        foreach (var ev in events)
        {
            w.Write(ev.type); w.Write((sbyte)ev.who.Id); w.Write((sbyte)(ev.from?.Id ?? -1)); w.Write(ev.ball);
        }
    }
}
