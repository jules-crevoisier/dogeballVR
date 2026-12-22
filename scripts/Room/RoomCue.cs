using Godot;
using System.IO;

namespace EvaArene;

internal enum RoomSignal : byte
{
    Catch, Perfect, Pass, Parry, Hit, Pick, PassBlocked, ShotBlocked,
    Bounce, Knockout, Respawn, Regen, Counter, Threat, ThreatEnd,
    Basket, BasketTotal
}

/// <summary>Conserve le point de contact au moment de la décision, avant
/// un rebond, le déplacement de la balle ou son retrait en fin de manche.</summary>
internal readonly record struct RoomCue(RoomSignal Kind, Player Who, Player? From=null,
    ulong Id=0, Vector3 At=default, Vector3 Normal=default, float Speed=0)
{
    internal void Write(BinaryWriter w)
    {
        w.Write((byte)Kind);
        w.Write((byte)Who.Id); w.Write((sbyte)(From?.Id??-1)); w.Write(Id);
        if(Kind is RoomSignal.Hit or RoomSignal.Bounce or RoomSignal.Basket) RoomWire.Vector(w,At);
        if(Kind==RoomSignal.Bounce) { RoomWire.Vector(w,Normal); w.Write(Speed); }
    }

    internal static RoomCue Read(BinaryReader r, Main game)
    {
        var signal=(RoomSignal)r.ReadByte();
        int who=r.ReadByte(), from=r.ReadSByte();
        if (signal>RoomSignal.BasketTotal || who>=game.Players.Count || from< -1 || from>=game.Players.Count)
            throw new InvalidDataException();
        ulong id=r.ReadUInt64();
        if (signal is RoomSignal.Basket or RoomSignal.BasketTotal && id>int.MaxValue)
            throw new InvalidDataException();
        Vector3 at=signal is RoomSignal.Hit or RoomSignal.Bounce or RoomSignal.Basket ? RoomWire.Vector(r) : Vector3.Zero;
        Vector3 normal=Vector3.Zero;
        float speed=0;
        if(signal==RoomSignal.Bounce)
        {
            normal=RoomWire.Vector(r,1.1f);
            speed=r.ReadSingle();
            if(!float.IsFinite(speed) || speed is <0 or >120) throw new InvalidDataException();
        }
        return new(signal,game.Players[who],from<0?null:game.Players[from],id,at,normal,speed);
    }
}
