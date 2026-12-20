using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;

namespace EvaArene;

/// <summary>La simulation et les points viennent du PC. La vue et les mains restent locales.</summary>
public partial class RoomClient : Node
{
    internal static RoomClient? Current;
    internal static (RoomWire wire, int seat)? Pending;
    internal Main Game = null!;
    internal RoomWire Wire = null!;
    readonly Dictionary<ulong, Ball> balls = new();
    readonly HashSet<ulong> present = new();
    readonly List<ulong> removed = new();
    bool calibrated, closing, pass;
    int release = -1;
    Vector3 velocity, spin;
    float curve;
    ulong received;
    public override void _Ready()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
        ProcessPhysicsPriority = 5;
        Game.Match!.SetPhysicsProcess(false);
        foreach (var p in Game.Players)
            if (p != Game.Human) { p.Driver = null; p.SetPhysicsProcess(false); }
        ShowcaseDirector.ApplyExpressFormat();
        Tuning.C.Match.ItemsFromRound = 99;
        GD.Print("[Salle] siège ", Game.Human!.Id);
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
        Wire.Dispose();
    }

    internal void Release(HandSide hand, Vector3 v, Vector3 s, float bend)
    {
        release = (int)hand;
        velocity = v; spin = s.LimitLength(350); curve = bend;
    }
    internal void Pass() => pass = true;

    void WriteInput(BinaryWriter w)
    {
        var p = Game.Human!;
        RoomWire.Pose(w, p.Head); RoomWire.Pose(w, p.Hands[0]); RoomWire.Pose(w, p.Hands[1]);
        bool active = !GetTree().Paused;
        int buttons = (p.Grip[0] ? 1 : 0) | (p.Grip[1] ? 2 : 0) | (p.Trigger[0] ? 4 : 0) |
            (p.Trigger[1] ? 8 : 0) | (p.HandTracked[0] ? 16 : 0) | (p.HandTracked[1] ? 32 : 0);
        w.Write((byte)(active ? buttons : 0));
        w.Write(active && pass);
        w.Write((sbyte)(active ? release : -1));
        if (active && release >= 0)
        {
            RoomWire.Vector(w, velocity); RoomWire.Vector(w, spin); w.Write((sbyte)(curve * 100));
        }
    }

    Player? ReadPlayer(BinaryReader r)
    {
        int id = r.ReadSByte();
        if (id < -1 || id > 3) throw new InvalidDataException();
        return id < 0 ? null : Game.Players[id];
    }

    void ReadState(BinaryReader r)
    {
        var m = Game.Match!;
        m.ReadRoomClock(r);
        foreach (var p in Game.Players)
        {
            var head = RoomWire.Pose(r);
            var left = RoomWire.Pose(r);
            var right = RoomWire.Pose(r);
            if (p != Game.Human) p.SetPose(head, left, right, GameClock.Dt);
            p.Hearts = r.ReadByte(); p.Position = (PositionState)r.ReadByte(); p.HandsState = (HandsState)r.ReadByte();
            p.Armed = r.ReadBoolean();
            int tier = r.ReadByte();
            if (tier != p.ChargeTier) { p.ChargeTier = tier; GameEvents.RaiseChargeTier(p, tier); }
            var target = ReadPlayer(r);
            if (target != p.LockTarget) { p.LockTarget = target; GameEvents.RaiseLockChanged(p, target); }
            bool blocked = r.ReadBoolean();
            if (blocked != p.LockBlocked) { p.LockBlocked = blocked; GameEvents.RaiseLockBlocked(p, blocked); }
            p.CatchReady01 = r.ReadSingle();
            p.RemoteCharge = r.ReadByte() / 255f;
            p.RemoteHuman = r.ReadBoolean();
            p.CounterTarget = ReadPlayer(r);
            p.HeldBall = null;
        }
        int count = r.ReadByte();
        if (count > 32) throw new InvalidDataException();
        present.Clear();
        for (int i = 0; i < count; i++)
        {
            ulong id = r.ReadUInt64();
            present.Add(id);
            var kind = (BallKind)r.ReadByte();
            var state = (BallState)r.ReadByte();
            var pos = RoomWire.Vector(r, 1000);
            if (!balls.TryGetValue(id, out var b))
            {
                b = Ball.Spawn(Game, pos, kind);
                b.SetPhysicsProcess(false);
                balls[id] = b;
            }
            var old = b.State;
            b.State = state;
            b.Velocity = RoomWire.Vector(r);
            b.Holder = ReadPlayer(r); b.HolderHand = (HandSide)r.ReadByte();
            if ((int)b.HolderHand > 1) throw new InvalidDataException();
            b.LastThrower = ReadPlayer(r); b.Target = ReadPlayer(r);
            b.Tier = r.ReadByte(); b.IsPass = r.ReadBoolean(); b.IsCounter = r.ReadBoolean();
            if (b.Holder is { } holder)
            {
                holder.HeldBall = b; holder.HeldHand = b.HolderHand;
                if (holder == Game.Human) pos = b.HoldPosition(holder, b.HolderHand);
            }
            b.GlobalPosition = pos;
            b.RefreshReplica();
            if (old != state && state == BallState.Flying && b.LastThrower != null)
            {
                b.ThrownAt = GameClock.Now; b.ThrowOrigin = pos;
                GameEvents.RaiseBallThrown(b, b.LastThrower, b.Target, b.Tier, b.IsPass, b.IsCounter);
                if (b.LastThrower == Game.Human && b.IsPass) MatchOverlay.Message("PASSE  ››", ArenaUi.Lime);
            }
        }
        removed.Clear();
        foreach (var pair in balls) if (!present.Contains(pair.Key)) removed.Add(pair.Key);
        foreach (var id in removed) { balls[id].Despawn(); balls.Remove(id); }
        int events = r.ReadByte();
        for (int i = 0; i < events; i++)
        {
            byte type = r.ReadByte();
            var who = ReadPlayer(r); var from = ReadPlayer(r);
            ulong id = r.ReadUInt64();
            if (type == 7 && who != null && who == Game.Human)
            {
                MatchOverlay.Message("TIR BLOQUÉ", ArenaUi.Orange);
                PlayTrace.Intent(who, "refus-pc");
            }
            if (type == 6 && who == Game.Human) MatchOverlay.Message("PASSE IMPOSSIBLE", ArenaUi.Orange);
            if (who == null || !balls.TryGetValue(id, out var b)) continue;
            if (type <= 2) GameEvents.RaiseCaught(who, from, b, type == 1, type == 2);
            else if (type == 3) GameEvents.RaiseParried(who, b);
            else if (type == 4) GameEvents.RaiseHit(who, from, b, b.GlobalPosition);
            else if (type == 5) GameEvents.RaiseBallPicked(b, who);
        }
        if (++received == 1 || received % 720 == 0) GD.Print($"[Salle] {received} états reçus, {m.Phase}, {count} balles");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (closing) return;
        var p = Game.Human!;
        if (!calibrated && VrRig.Current is { } rig)
        {
            var local = rig.HeadLocal;
            if (local.Origin.Y < .3f) return;
            PlayArea.Calibrate(local.Origin, -local.Basis.Z, Calibration.MarkOf(p), p.Team == Team.Orange ? Vector3.Right : Vector3.Left);
            rig.PlaceOrigin(0);
            foreach (var hand in rig.Hands) hand.ResetMotion();
            calibrated = true;
            return;
        }
        try
        {
            if (Wire.Send(WriteInput)) { pass = false; release = -1; }
            Wire.Poll(ReadState);
            if (p.HeldBall is { } b) b.GlobalPosition = b.HoldPosition(p, p.HeldHand);
        }
        catch (Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
        {
            GD.Print("[Salle] retour au lobby, ", e.Message);
            closing = true;
            var pause = Game.GetNode<MatchOverlay>("Pause");
            if (!GetTree().Paused) pause.Toggle();
            pause.Lobby();
        }
    }
}

public partial class Ball
{
    internal void RefreshReplica() => UpdateVisual();
}

public partial class MatchDirector
{
    internal void ReadRoomClock(BinaryReader r)
    {
        var before = Phase;
        int oldRound = Round;
        float oldTime = PhaseTime;
        Phase = (MatchPhase)r.ReadByte(); Round = r.ReadByte();
        RoundTime = r.ReadSingle(); PhaseTime = r.ReadSingle();
        for (int i = 0; i < 2; i++) { RoundsWon[i] = r.ReadByte(); RoundKo[i] = r.ReadByte(); }
        if (oldRound != Round) GameEvents.RaiseRoundStarted(Round);
        if (before != Phase) GameEvents.RaisePhaseChanged(Phase);
        if (Phase == MatchPhase.Countdown && (before != Phase || Mathf.FloorToInt(oldTime) != Mathf.FloorToInt(PhaseTime)))
            GameEvents.RaiseCountdownTick(Mathf.CeilToInt(Tuning.C.Match.CountdownSeconds - PhaseTime));
        if (before == MatchPhase.Countdown && Phase == MatchPhase.Playing) GameEvents.RaiseCountdownTick(0);
        if (Phase == MatchPhase.MatchEnd && before != Phase)
            FxDirector.Current?.Banner(RoundsWon[0] > RoundsWon[1] ? "VICTOIRE ORANGE" : "VICTOIRE BLEUE", ArenaUi.Lime, 3f);
    }
}
