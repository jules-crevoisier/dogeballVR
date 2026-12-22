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
    internal static (RoomWire wire, int seat, CourtId court, bool compact, float eyeLevel)? Pending;
    internal Main Game = null!;
    internal RoomWire Wire = null!;
    readonly Dictionary<ulong, Ball> balls = new();
    readonly HashSet<ulong> present = new();
    readonly List<ulong> removed = new();
    bool calibrated, closing, pass;
    int release = -1;
    RoomHost.PoseFrame releasePose;
    double releaseTime;
    readonly RoomHost.GripFrames waiting=new();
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
        if (release>=0) return;
        releasePose = RoomHost.PoseFrame.Capture(Game.Human!);
        releaseTime=GameClock.Now;
        release = (int)hand;
        velocity = v; spin = s.LimitLength(350); curve = bend;
    }
    internal void Pass() => pass = true;

    void WriteInput(BinaryWriter w)
    {
        bool active = !GetTree().Paused;
        // Si un paquet précédent attend la socket, la tentative suivante doit
        // garder la pose du lâcher et non celle de la fin du geste.
        var frame=release>=0 ? releasePose : RoomHost.PoseFrame.Capture(Game.Human!);
        waiting.Write(w,frame,release>=0 ? releaseTime : GameClock.Now,active);
        w.Write(active && pass);
        w.Write((sbyte)(active ? release : -1));
        if (active && release >= 0)
        {
            RoomWire.Vector(w, velocity); RoomWire.Vector(w, spin); w.Write((short)Mathf.RoundToInt(curve*100));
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
        bool hoops=false;
        foreach (var p in Game.Players)
        {
            var head = RoomWire.Pose(r);
            var left = RoomWire.Pose(r);
            var right = RoomWire.Pose(r);
            byte gates=r.ReadByte();
            hoops |= (gates&RoomHost.HoopsVisible)!=0;
            int level=gates&1;
            p.Invulnerable=(gates&16)!=0;
            if (level!=0 && Game.Arena?.Gallery!=true) throw new InvalidDataException();
            p.ApplyGateNet(r.ReadByte()/255f,(gates&2)!=0,(gates&4)!=0,(gates&8)!=0);
            p.ChangeDeck(level,Game.Arena!.LevelHeight(level));
            if (p != Game.Human)
            {
                if (p.HeadPos.DistanceSquaredTo(head.Origin)>.49f) p.Teleport(head.Origin);
                p.SetPose(head,left,right,GameClock.Dt);
                p.GlobalPosition=new(head.Origin.X,p.FloorY,head.Origin.Z);
            }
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
            int state = r.ReadByte();
            var measures=BodyMeasurements.Read(r);
            if (p!=Game.Human)
            {
                p.SetButtons((state&1)!=0,(state&2)!=0,(state&4)!=0,(state&8)!=0);
                measures.Apply(p);
                p.HandTracked[0]=(state&16)!=0; p.HandTracked[1]=(state&32)!=0;
            }
            p.CounterTarget = ReadPlayer(r);
            p.ReplicaRespawn=r.ReadUInt16()*.001f;
            p.ReplicaStun(r.ReadUInt16()*.001f);
            bool absent = r.ReadBoolean();
            if (absent) m.AbsentPlayers.Add(p); else m.AbsentPlayers.Remove(p);
            if (p != Game.Human) p.Visible = !(m.Practice && absent && p.IsGhost);
            p.HeldBall = null;
        }
        m.Binome = m.Practice && m.AbsentPlayers.Count >= 2;
        m.SyncHoops(hoops);
        int count = r.ReadByte();
        if (count > 32) throw new InvalidDataException();
        present.Clear();
        for (int i = 0; i < count; i++)
        {
            ulong id = r.ReadUInt64();
            present.Add(id);
            var kind = (BallKind)r.ReadByte();
            byte studioIndex=r.ReadByte();
            if (studioIndex>2) throw new InvalidDataException();
            var state = (BallState)r.ReadByte();
            var pos = RoomWire.Vector(r, 1000);
            if (!balls.TryGetValue(id, out var b))
            {
                b = Ball.Spawn(Game, pos, kind, studioIndex);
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
            b.Bend = r.ReadInt16()*.001f;
            b.IsLob=r.ReadBoolean();
            b.ReservedFor=ReadPlayer(r);
            b.ReservedUntil=b.ReservedFor==null ? 0 : GameClock.Now+r.ReadUInt16()*.001;
            if (b.Holder is { } holder)
            {
                b.HeldSince=GameClock.Now-r.ReadUInt16()*.001;
                holder.HeldBall = b; holder.HeldHand = b.HolderHand;
                if (holder == Game.Human) pos = b.HoldPosition(holder, b.HolderHand);
            }
            b.GlobalPosition = pos;
            b.RefreshReplica();
            if (old != state && state == BallState.Flying && b.LastThrower != null)
            {
                b.ThrownAt = GameClock.Now; b.ThrowOrigin = pos;
                GameEvents.RaiseBallThrown(b, b.LastThrower, b.Target, b.Tier, b.IsPass, b.IsCounter);
                if (b.LastThrower == Game.Human && b.IsPass) MatchOverlay.Message("PASSE  ››", ArenaUi.Gold);
            }
        }
        // Les dernières collisions sont jouées avant de recycler les anciennes
        // instances. Les K.O. et retours en jeu restent indépendants des balles.
        int cues=r.ReadByte();
        if (cues>96) throw new InvalidDataException();
        for (int i=0;i<cues;i++) Deliver(RoomCue.Read(r,Game));
        removed.Clear();
        foreach (var pair in balls) if (!present.Contains(pair.Key)) removed.Add(pair.Key);
        foreach (var id in removed) { balls[id].Despawn(); balls.Remove(id); }
        if (++received == 1 || received % 720 == 0) GD.Print($"[Salle] {received} états reçus, {m.Phase}, {count} balles");
    }

    void Deliver(RoomCue cue)
    {
        var who=cue.Who;
        var from=cue.From;
        var signal=cue.Kind;
        if (Main.Flags.Contains("room-test") && signal==RoomSignal.Knockout)
            GD.Print("[Salle] K.O. ",who.Id," en manche ",Game.Match!.Round);
        switch (signal)
        {
            case RoomSignal.Basket:
            case RoomSignal.BasketTotal:
                Game.Match!.Hoops?.Apply(who,cue.At,(int)cue.Id,signal==RoomSignal.Basket);
                return;
            case RoomSignal.Knockout: GameEvents.RaiseKnockedOut(who,from); return;
            case RoomSignal.Respawn: GameEvents.RaiseRespawned(who); return;
            case RoomSignal.Regen: GameEvents.RaiseHeartRegen(who); return;
            case RoomSignal.Counter when from!=null: GameEvents.RaiseCounterHit(who,from); return;
            case RoomSignal.Threat when from!=null: GameEvents.RaiseThreatStarted(who,from); return;
            case RoomSignal.ThreatEnd when from!=null: GameEvents.RaiseThreatEnded(who,from); return;
            case RoomSignal.ShotBlocked when who==Game.Human:
                MatchOverlay.Message("TIR BLOQUÉ",ArenaUi.Orange);
                PlayTrace.Intent(who,"refus-pc");
                return;
            case RoomSignal.PassBlocked when who==Game.Human:
                MatchOverlay.Message("PASSE IMPOSSIBLE",ArenaUi.Orange);
                return;
        }
        if (!balls.TryGetValue(cue.Id,out var b)) return;
        switch(signal)
        {
            case RoomSignal.Catch:
            case RoomSignal.Perfect:
            case RoomSignal.Pass:
                bool pass=signal==RoomSignal.Pass;
                who.AssistUntil=pass ? GameClock.Now+Tuning.C.Throw.AssistWindow : -1;
                GameEvents.RaiseCaught(who,from,b,signal==RoomSignal.Perfect,pass);
                break;
            case RoomSignal.Parry: GameEvents.RaiseParried(who,b); break;
            case RoomSignal.Hit: GameEvents.RaiseHit(who,from,b,cue.At); break;
            case RoomSignal.Pick: who.AssistUntil=-1; GameEvents.RaiseBallPicked(b,who); break;
            case RoomSignal.Bounce: GameEvents.RaiseBallBounced(b,cue.At,cue.Normal,cue.Speed); break;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (closing) return;
        var p = Game.Human!;
        if (!calibrated && VrRig.Current is { } rig)
        {
            var local = rig.HeadLocal;
            if (local.Origin.Y < .3f) return;
            PlayArea.Calibrate(local.Origin, -local.Basis.Z, Calibration.MarkOf(p), Main.Salon ? (p.Team == Team.Orange ? Vector3.Right : Vector3.Left) : Calibration.FacingMap);
            rig.PlaceOrigin(0);
            foreach (var hand in rig.Hands) hand.ResetMotion();
            calibrated = true;
            return;
        }
        try
        {
            if (Wire.Send(WriteInput)) { waiting.Clear(); pass = false; release = -1; }
            else if (GetTree().Paused) waiting.Clear();
            else if (release<0)
            {
                // Le socket n'a pas encore accepté le paquet précédent.
                // Garder les transitions, en particulier le bref appui simultané.
                waiting.Add(RoomHost.PoseFrame.Capture(p),GameClock.Now);
            }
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
        bool wasPractice=Practice;
        Practice=r.ReadBoolean();
        bool changed=Practice!=wasPractice;
        float oldTime = PhaseTime;
        Phase = (MatchPhase)r.ReadByte(); Round = r.ReadByte();
        RoundTime = r.ReadSingle(); PhaseTime = r.ReadSingle();
        if (Round!=oldRound || changed) ResetPoint();
        for (int i = 0; i < 2; i++)
        {
            RoundsWon[i] = r.ReadByte();
            int score=Practice ? r.ReadInt32() : r.ReadByte();
            RoundCatches[i]=Practice ? r.ReadInt32() : 0;
            if(score<0 || RoundCatches[i]<0) throw new InvalidDataException();
            if (!changed && score>RoundKo[i] && oldRound==Round && before==Phase) RememberPoint((Team)i);
            RoundKo[i]=score;
        }
        int last=r.ReadSByte(), winner=r.ReadSByte();
        if (last is < -1 or > 1 || winner is < -1 or > 1) throw new InvalidDataException();
        LastRoundWinner=last<0?null:(Team)last;
        MatchWinner=winner<0?null:(Team)winner;
        if (!Practice && (changed || oldRound != Round) && Round>0) GameEvents.RaiseRoundStarted(Round);
        if (changed) GD.Print("[Salle] mode ",Practice ? "libre" : "match", " sur ",Arena.Current?.Layout.Name);
        if (before != Phase) GameEvents.RaisePhaseChanged(Phase);
        if (Phase == MatchPhase.Countdown && (before != Phase || Mathf.FloorToInt(oldTime) != Mathf.FloorToInt(PhaseTime)))
            GameEvents.RaiseCountdownTick(Mathf.CeilToInt(Tuning.C.Match.CountdownSeconds - PhaseTime));
        if (before == MatchPhase.Countdown && Phase == MatchPhase.Playing) GameEvents.RaiseCountdownTick(0);
        if (before!=Phase && Phase==MatchPhase.RoundEnd) GameEvents.RaiseRoundEnded(Round,LastRoundWinner);
        if (before!=Phase && Phase==MatchPhase.MatchEnd && MatchWinner is Team w) GameEvents.RaiseMatchEnded(w);
    }
}
