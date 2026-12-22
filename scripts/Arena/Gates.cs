using Godot;
namespace EvaArene;

public partial class Arena
{
    internal MapLayout.BalconyT? BalconyAt(Vector3 point,float margin=0f)
    {
        foreach (var b in Layout.Balconies)
            if (b.ContainsXZ(point,-margin)) return b;
        return null;
    }

    internal MapLayout.BalconyT? NearestBalcony(Vector3 point)
    {
        MapLayout.BalconyT? answer=null;
        float best=float.MaxValue;
        foreach (var b in Layout.Balconies)
        {
            float d=point.DistanceSquaredTo(b.Center());
            if (d>=best) continue;
            best=d; answer=b;
        }
        return answer;
    }

    internal bool WalkableOnDeck(Vector3 at,float radius)
    {
        var b=BalconyAt(at,radius);
        return b!=null && InPlayZone(at) && !ColumnInSolid(at,b.Height,radius);
    }
}

public partial class Player
{
    internal float GateCharge;
    internal bool GateLatched,GateBusy,OffDeck;
    internal bool CanUseGate=true;

    // Un changement de plan translate les trois points mesurés ensemble,
    // sans injecter de vitesse verticale dans le geste ni d'angle dans le casque.
    internal void ChangeDeck(int level,float y)
    {
        if (Level==level && Mathf.IsEqualApprox(FloorY,y)) return;
        var offset=Vector3.Up*(y-FloorY);
        Level=level; FloorY=y; ArrivedViaLift=null;
        if (Position is PositionState.InPlay or PositionState.Terrace or PositionState.Perched)
            Position=VerticalSystem.BasePosition(this);
        Teleport(HeadPos+offset);
        HeadVelocity=HandVelocity[0]=HandVelocity[1]=Vector3.Zero;
        Turn.Cancel();
        if (HeldBall is { } ball) ball.GlobalPosition=ball.HoldPosition(this,HeldHand);
        if (Driver is VrDriver local)
        {
            local.Rig.PlaceOrigin(y);
            local.ResetAfterGate();
        }
        GameEvents.RaiseLevelChanged(this,level);
    }

    internal void ApplyGateNet(float progress,bool latched,bool busy,bool outside)
    {
        if (GateCharge<VerticalSystem.FadeAtGate && progress>=VerticalSystem.FadeAtGate && IsHuman)
            GameEvents.RaiseFadeRequested(this,VerticalSystem.Blink);
        GateCharge=progress; GateLatched=latched; GateBusy=busy; OffDeck=outside;
    }
}

public partial class VerticalSystem
{
    internal const float GateTime=.49f, FadeAtGate=.76f, Blink=.24f;
    const float Entry=.526f, Leave=.755f;

    // Les deux disques d'une même cabine partagent la même empreinte physique.
    // Les tester en XZ, sur les deux étages, évite de diriger deux personnes
    // vers le même poste. Un croisement rapide n'active pas le téléporteur.
    internal static bool FreeGate(Player p,MapLayout.BalconyT deck)
    {
        foreach(var other in Player.All)
        {
            if (other==p || !IsInstanceValid(other) || other.GetParent()!=p.GetParent()) continue;
            if (deck.PadDistance(other.HeadPos)<.74f) return false;
        }
        return true;
    }

    void TickGates(float dt)
    {
        if (arena.Training || RoomClient.Current!=null) return;
        var phase=MatchDirector.Current?.Phase;
        bool playing=phase==null || phase is MatchPhase.Playing or MatchPhase.Overtime;
        foreach (var p in Player.All)
        {
            var st=S(p);
            var deck=arena.BalconyAt(p.HeadPos);
            bool high=p.Level>0;
            st.Blocked=p.OffDeck=high && deck==null;
            float radius=deck?.PadDistance(p.HeadPos) ?? float.MaxValue;
            if (radius>Leave) p.GateLatched=false;
            p.GateBusy=false;
            if (p.GateLatched || deck==null || radius>Entry || !p.CanUseGate ||
                p.Position==PositionState.TrackingLost || !high && (!playing || p.IsGhost) ||
                p.HandsState==HandsState.Stunned || (!high && p.HeadPos.Y>2.18f))
            {
                p.GateCharge=0; continue;
            }
            if (!FreeGate(p,deck))
            {
                p.GateBusy=true; p.GateCharge=0; continue;
            }
            // Ne pas faire monter un bot qui traverse le cercle en courant.
            if (p.Driver is BotDriver bot && bot.Mode!=BotMode.Lift)
            {
                p.GateCharge=0; continue;
            }
            float old=p.GateCharge;
            p.GateCharge=Mathf.Min(1,old+dt/GateTime);
            if (old<FadeAtGate && p.GateCharge>=FadeAtGate && p.IsHuman && !RoomHost.Wanted)
                GameEvents.RaiseFadeRequested(p,Blink);
            if (p.GateCharge<1) continue;
            p.GateCharge=0;
            p.GateLatched=true;
            p.ChangeDeck(high?0:1,high?0f:deck.Height);
        }
    }
}
