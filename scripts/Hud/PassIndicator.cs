using Godot;

namespace EvaArene;

/// <summary>Un seul repère de passe. Il remplace l'étiquette de l'allié dans
/// la scène et revient au bord du champ quand il faut tourner la tête.</summary>
internal sealed class PassIndicator
{
    readonly Node3D badge=new() { Name="Passe",Visible=false };
    readonly Sprite3D arrow;
    readonly MeshInstance3D pane;
    int lastSide=1;
    bool peripheral;

    public PassIndicator(Node3D owner)
    {
        owner.AddChild(badge);
        pane=ArenaUi.Plate(badge,new(.321f,.108f),new(0,0,-.002f),ArenaUi.Milk,12,100);
        ArenaUi.Icon(badge,Main.HeadsetView?"passe-a":"passe-f",new(-.104f,0,0),.081f,Colors.White,101);
        ArenaUi.Caption(badge,"Passe",.034f,0,.052f,ArenaUi.DeepTeal,true,order:102);
        arrow=ArenaUi.Icon(badge,"fleche",Vector3.Zero,.079f,ArenaUi.DeepTeal,103);
        arrow.Name="Direction";
    }

    public void Hide()
    {
        badge.Visible=false;
        peripheral=false;
    }

    Arena? lastCourt;
    Vector3 lastStart,lastEnd;
    bool valid;
    double until;

    internal bool Available(Player p,Player mate)
    {
        if (p.HeldBall is not { } ball || !mate.HandsActive || !mate.IsVisibleInTree() ||
            (Main.HeadsetView && !p.HandTracked[1]) || MatchOverlay.BlockShortcuts ||
            MatchDirector.Current?.Phase is not (null or MatchPhase.Playing or MatchPhase.Overtime) ||
            !p.PassPossible(mate)) return false;
        var start=ball.HoldPosition(p,p.HeldHand);
        if (start.DistanceSquaredTo(mate.Torso)<.0001f) return false;
        // Même destination que Ball.BeginFlight pour une passe guidée.
        int h=start.DistanceSquaredTo(mate.Hands[0].Origin)<=start.DistanceSquaredTo(mate.Hands[1].Origin) ? 0 : 1;
        if (MatchDirector.Current?.Binome==true && !mate.CanReceiveWith(h)) h=1-h;
        if (!mate.HandTracked[h] || h==0 && mate.ActiveItem==ItemKind.Shield) return false;
        if (Arena.Current is not { } court) return true;
        var end=mate.Hands[h].Origin;
        double now=GameClock.Now;
        // L'état des mains et la ligne de vue restent contrôlés chaque image.
        // Réutiliser seulement la géométrie statique tant que les deux paumes bougent peu.
        if (court!=lastCourt || now>=until || start.DistanceSquaredTo(lastStart)>.0004f ||
            end.DistanceSquaredTo(lastEnd)>.0004f)
        {
            lastCourt=court; lastStart=start; lastEnd=end;
            until=now+.14;
            valid=ClearPass(court,start,end,ball.Radius);
        }
        return valid;
    }

    // Au-dessus d'une table ou sous le balcon la ligne main-torse ne suffit
    // pas. Suivre la parabole de la passe sans nouveau lancer de rayon physique.
    internal static bool ClearPass(Arena court,Vector3 start,Vector3 end,float radius)
    {
        float rise=4*Tuning.C.Throw.PassApex;
        float bound=start.DistanceTo(end)+rise;
        float u=0;
        for (int i=0;i<48;i++)
        {
            var point=start.Lerp(end,u)+Vector3.Up*(rise*u*(1-u));
            float margin=court.DistanceToShotObstacle(point)-radius;
            if (margin<=.025f) return false;
            if (u>=1) return true;
            u=Mathf.Min(1,u+(margin-.015f)/bound);
        }
        return false;
    }

    internal void Show(Camera3D camera,Vector3 aboveHead)
    {
        var eye=camera.GlobalTransform;
        var local=eye.Basis.Transposed()*(aboveHead-eye.Origin);
        float range=local.Length();
        bool vr=Main.HeadsetView;
        float xLimit=vr ? .77f : 1.14f;
        float inset=peripheral ? .91f : 1f;
        peripheral=local.Z>-.6f || Mathf.Abs(local.X)>-local.Z*xLimit*inset ||
            Mathf.Abs(local.Y)>-local.Z*.62f*inset;
        badge.Visible=true;
        arrow.Visible=peripheral;
        if (!peripheral)
        {
            float size=Mathf.Clamp(range*.55f,.48f,6.4f);
            pane.Scale=Vector3.One;
            pane.Position=new(0,0,-.002f);
            badge.GlobalTransform=new Transform3D(eye.Basis.Scaled(Vector3.One*size),aboveHead);
            return;
        }

        // Mémoriser le côté dans une petite zone morte exactement derrière le joueur.
        if (Mathf.Abs(local.X)>.075f*range) lastSide=local.X<0 ? -1 : 1;
        float turn=local.Z>0 ? -.2f : Mathf.Clamp(local.Y/Mathf.Max(.1f,Mathf.Abs(local.X)),-1.7f,1.7f);
        float sign=lastSide;
        // Au-dessus des avant-bras. En bas à droite, le ballon tenu à bout
        // de bras pouvait disparaître derrière l'invite dans l'œil droit.
        var edge=new Vector3(sign*(vr ? 1.055f : 1.336f),.375f,-1.55f);
        badge.GlobalTransform=new Transform3D(eye.Basis,eye*edge);
        pane.Scale=new(1.22f,1,1);
        pane.Position=new(.035f*sign,0,-.002f);
        arrow.Position=new(.178f*sign,0,.003f);
        arrow.Rotation=new(0,0,Mathf.Atan2(turn,sign));
    }
}
