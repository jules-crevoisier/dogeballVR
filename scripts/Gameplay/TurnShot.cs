using Godot;

namespace EvaArene;

/// <summary>Sur Quest, les index gèrent la prise. Les deux poignées
/// sélectionnent la trajectoire indépendamment de la main porteuse.</summary>
internal sealed class TurnShot
{
    Ball? ball;
    HandSide hand;
    float peak;
    double releasedAt=-1,splitAt=-1;
    bool down;
    internal const float Threshold = 15f; // exercice au clavier
    internal const float Lob = 2f, Side = .78f;
    internal const double GripGrace = .22, SplitGrace = .115;
    internal bool IsLob => Amount==Lob;
    internal bool Aiming => ball != null;
    internal float Progress { get; private set; }
    internal float Amount { get; private set; }
    internal Vector3 Forward { get; private set; }
    internal Player? Focus { get; private set; }

    internal void Cancel()
    {
        ball=null; down=false; Focus=null;
        Forward=Vector3.Zero; peak=Amount=Progress=0; releasedAt=splitAt=-1;
    }

    internal bool UpdateGrip(Player p,double now) =>
        SampleGrips(p,p.HandTracked[0] && p.Modifier[0],p.HandTracked[1] && p.Modifier[1],now,p.Gaze);

    internal bool SampleGrips(Player p,bool left,bool right,double now,Vector3 gaze)
    {
        if (!Valid(p)) return false;
        if (!left && !right) { Open(now); return false; }
        float old=Amount;
        if (!down && Aiming && now-releasedAt>GripGrace) { Cancel(); old=0; }
        down=true;
        var flat=new Vector3(gaze.X,0,gaze.Z);
        if (flat.LengthSquared()<.12f) flat=Aiming ? Forward : Vector3.Up.Cross(p.Head.Basis.X);
        if (flat.LengthSquared()<.001f) flat=Vector3.Forward;
        Forward=flat.Normalized();
        hand=p.HeldHand; ball=p.HeldBall;
        // Pendant un lob, les deux majeurs s'ouvrent rarement à la même image.
        // Confirmer une transition vers un seul bouton avant de changer de tir.
        if (IsLob && left!=right)
        {
            if (splitAt<0) splitAt=now;
            if (now-splitAt<SplitGrace) return false;
        }
        splitAt=-1;
        Amount=left && right ? Lob : right ? Side : -Side;
        Progress=IsLob ? 0 : Mathf.Sign(Amount);
        if (Focus==null || !GodotObject.IsInstanceValid(Focus) || !Focus.Touchable ||
            !p.Sees(Focus) || Forward.Dot((Focus.Torso-p.HeadPos).Normalized())<.64f)
            Focus=p.VisibleTurnTarget();
        return Amount!=old;
    }

    bool Valid(Player p)
    {
        if (p.HeldBall != ball || hand != p.HeldHand) Cancel();
        if (p.HeldBall?.Kind==BallKind.Normal && p.HandsActive && !p.IsGhost && p.HandTracked[(int)p.HeldHand])
            return true;
        Cancel();
        return false;
    }

    void Open(double now)
    {
        if (down) releasedAt=now;
        down=false;
        if (now-releasedAt>GripGrace || Amount==0) Cancel();
    }

    // Conserver l'exercice clavier historique, sans l'appliquer à la VR.
    internal bool Sample(Player p,bool held,double now)
    {
        if (!Valid(p)) return false;
        if (!held) { Open(now); return false; }
        Vector3 flat=new(p.Gaze.X,0,p.Gaze.Z);
        if (flat.LengthSquared()<.12f) return false;
        flat=flat.Normalized();
        if (!down)
        {
            peak=Amount=0; hand=p.HeldHand; ball=p.HeldBall;
            down=true; Forward=flat; Focus=null;
        }
        float degrees=-Mathf.RadToDeg(Forward.SignedAngleTo(flat,Vector3.Up));
        if (Mathf.Abs(degrees)>74) { Cancel(); return false; }
        Progress=Mathf.Clamp(degrees/Threshold,-1f,1f);
        if (Focus==null && Mathf.Abs(degrees)<9) Focus=p.VisibleTurnTarget();
        if (Focus!=null && (!GodotObject.IsInstanceValid(Focus) || !Focus.Touchable || !p.Sees(Focus)))
            Focus=null;
        float old=Amount;
        if (Mathf.Abs(degrees)>Mathf.Abs(peak) || degrees*peak<0 && Mathf.Abs(degrees)>=Threshold)
            peak=degrees;
        if (Mathf.Abs(peak)>=Threshold)
            Amount=Mathf.Sign(peak)*Mathf.Lerp(.46f,1f,Mathf.SmoothStep(Threshold,35,Mathf.Abs(peak)));
        if (Amount!=0) Progress=Mathf.Sign(Amount);
        return Amount!=0 && Mathf.Sign(Amount)!=Mathf.Sign(old);
    }
}

/// <summary>Arc de cercle à vitesse constante. Les deux composantes de la
/// flèche déterminent le plan du cercle, même entre deux étages.</summary>
internal readonly struct ShotArc
{
    internal readonly Vector3 Start, End;
    internal readonly float Bend, Lift, Length;
    internal readonly bool IsLob;
    readonly float radius, halfAngle, halfChord, baseline;
    readonly Vector3 forward, outside;

    internal ShotArc(Vector3 a,Vector3 b,float bend,float lift,bool lob)
    {
        Start=a; End=b; IsLob=lob;
        forward=(b-a).Normalized();
        var right=forward.Cross(Vector3.Up).Normalized();
        var offset=right*bend+right.Cross(forward)*lift;
        halfChord=a.DistanceTo(b)*.5f;
        // Une flèche inférieure à la demi-corde évite le demi-tour à la sortie.
        float scale=Mathf.Min(1f,halfChord*.92f/offset.Length());
        Bend=bend*scale;
        Lift=lift*scale;
        outside=offset.Normalized();
        float sag=offset.Length()*scale;
        radius=(halfChord*halfChord+sag*sag)/(2*sag);
        baseline=radius-sag;
        halfAngle=2*Mathf.Atan(sag/halfChord);
        Length=2*halfAngle*radius;
    }

    internal static bool TryMake(Vector3 from,Vector3 to,float value,out ShotArc arc)
    {
        arc=default;
        if (!float.IsFinite(value) || !from.IsFinite() || !to.IsFinite() || Mathf.Abs(value)<.42f) return false;
        var line=to-from;
        float d=line.Length();
        var axis=line.Cross(Vector3.Up);
        // Près du joueur l'arc raccourcit avec la corde. Ne pas faire
        // disparaître l'effet dès que l'adversaire passe sous 2,10 m.
        if (d<.85f || d>22f || axis.LengthSquared()<.49f) return false;
        bool lob=value==TurnShot.Lob;
        float offset=Mathf.Min(2.42f,d*.237f)*Mathf.Clamp(value,-1f,1f);
        arc=new ShotArc(from,to,lob ? 0f : offset,lob ? Mathf.Min(2.75f,d*.32f) : 0f,lob);
        return true;
    }

    internal Vector3 Point(float fraction)
    {
        if (fraction<=0) return Start;
        if (fraction>=1) return End + Tangent(1)*((fraction-1)*Length);
        float a=(2*fraction-1)*halfAngle;
        return Start + forward*(halfChord+radius*Mathf.Sin(a)) + outside*(radius*Mathf.Cos(a)-baseline);
    }

    internal Vector3 Tangent(float fraction)
    {
        float a=(2*Mathf.Clamp(fraction,0,1)-1)*halfAngle;
        return forward*Mathf.Cos(a)-outside*Mathf.Sin(a);
    }
}
