using Godot;
using System.Collections.Generic;

namespace EvaArene;

/// <summary>48 images récentes et 48 réservées à la meilleure action. Les
/// séquences consécutives peuvent partager leurs images sans recopier la vidéo.</summary>
internal sealed class ReplayTimeline
{
    internal const int Length=48, Hz=36;
    internal const double Rate=.5, Intro=.5;
    readonly double[] times=new double[2*Length];
    readonly byte[] references=new byte[2*Length];
    readonly Queue<int> recent=new(Length);
    readonly int[] clip=new int[Length];
    int cursor, saved;
    double clock, due, holdUntil, elapsed;
    bool interval;
    internal readonly record struct Action(int Rank,Team Team,string Actor,string Label);
    Action pending;
    internal Action Best { get; private set; }
    internal bool Showing { get; private set; }
    internal float Progress { get; private set; }
    internal double Remaining { get; private set; }
    internal int Picture { get; private set; }

    internal void Mark(Action action,double tail)
    {
        if(interval || action.Rank<=pending.Rank || action.Rank<=Best.Rank) return;
        pending=action;
        holdUntil=clock+tail;
    }

    void Save()
    {
        if(pending.Rank==0 || recent.Count<9)return;
        for(int i=0;i<saved;i++)references[clip[i]]--;
        saved=0;
        foreach(int slot in recent)
        {
            clip[saved++]=slot;
            references[slot]++;
        }
        Best=pending;
        pending=default;
    }

    int Capture(double delta)
    {
        clock+=delta;
        if(clock+1e-6<due)return -1;
        due=System.Math.Max(clock,due+1d/Hz);
        // Il y a au plus 48 images réservées et 47 dans le tampon après retrait.
        if(recent.Count==Length)references[recent.Dequeue()]--;
        while(references[cursor]!=0)cursor=(cursor+1)%references.Length;
        int slot=cursor;
        recent.Enqueue(slot);
        references[slot]++;
        times[slot]=clock;
        if(pending.Rank>0 && clock>=holdUntil)Save();
        return slot;
    }

    void Reset()
    {
        pending=Best=default;
        saved=cursor=0;
        recent.Clear();
        System.Array.Clear(references);
        clock=due=elapsed=0;
        Showing=interval=false;
        Progress=0;
    }

    // Le temps de lecture est local à cette sortie. Les événements et la
    // physique du match restent entièrement sous l'autorité du direct.
    internal int Tick(MatchPhase phase,double delta)
    {
        Showing=false;
        if(phase is MatchPhase.Playing or MatchPhase.Overtime)
        {
            if(interval) Reset();
            return Capture(delta);
        }
        if(phase is not (MatchPhase.RoundEnd or MatchPhase.Pause or MatchPhase.MatchEnd))
        {
            Reset();
            return -1;
        }
        interval=true;
        elapsed+=delta;
        // Le K.O. décisif peut arrêter la manche dès le pas de physique du
        // contact. Laisser passer ses premières images avant de fermer la prise.
        if(pending.Rank>0)
        {
            if(elapsed<.24)return Capture(delta);
            Save();
        }
        if(saved==0 || elapsed<Intro)return -1;
        double end=times[clip[saved-1]];
        double start=System.Math.Max(times[clip[0]],end-(Length-1d)/Hz);
        double play=start+(elapsed-Intro)*Rate;
        if(play>end+1d/Hz || end<=start)return -1;
        int n=0;
        while(n+1<saved && times[clip[n+1]]<=play)n++;
        Picture=clip[n];
        Progress=Mathf.Clamp((float)((play-start)/(end-start)),0,1);
        Remaining=(end+1d/Hz-play)/Rate;
        Showing=true;
        return -1;
    }
}

/// <summary>Régie PC exclusivement. Le sous-viewport lit la texture du rendu
/// précédent et remplit une case de 672 × 252, sans nouvelle caméra 3D.
/// Surface RGBA8 de 4032 × 4032, soit 62 Mio. Rien n'est écrit sur disque.</summary>
internal sealed class BroadcastReplay
{
    const int Width=672, Height=252, Columns=6;
    readonly Control panel;
    readonly SubViewport atlas;
    readonly Sprite2D source;
    readonly Dictionary<ulong,(double time,string kind,int bonus)> flights=new();
    readonly ReplayTimeline time=new();
    internal bool Showing=>time.Showing;
    internal ReplayTimeline.Action Best=>time.Best;
    internal float Progress=>time.Progress;
    internal double Remaining=>time.Remaining;

    internal BroadcastReplay(Control owner)
    {
        panel=owner;
        atlas=new SubViewport {
            Name="Ralenti", Disable3D=true, Size=new(Width*Columns,Height*(2*ReplayTimeline.Length/Columns)),
            RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled,
            RenderTargetClearMode=SubViewport.ClearMode.Never,
            GuiDisableInput=true
        };
        owner.AddChild(atlas);
        source=new Sprite2D {
            Centered=false, Texture=owner.GetViewport().GetTexture(),
            RegionEnabled=true, RegionFilterClipEnabled=true, TextureFilter=CanvasItem.TextureFilterEnum.Linear
        };
        atlas.AddChild(source);
    }

    internal static Rect2 Crop(Vector2 size)
    {
        float fit=Mathf.Min(size.X/1280,size.Y/720);
        return new Rect2((size-new Vector2(1280,720)*fit)*.5f+new Vector2(96,181)*fit,
            new Vector2(1088,408)*fit);
    }

    // Utiliser la caméra réellement sélectionnée par la régie, y compris
    // le plan large manuel et le suivi Intercepteur. Aucun changement de plan.
    bool Framed(Vector3 point)
    {
        if(panel.GetViewport().GetCamera3D() is not { } camera ||
            camera.IsPositionBehind(point) || !camera.IsPositionInFrustum(point))return false;
        var area=Crop(panel.Size);
        return area.Grow(-area.Size.Y*.06f).HasPoint(camera.UnprojectPosition(point)) &&
            Sight.Clear(camera,camera.GlobalPosition,point);
    }

    static ReplayTimeline.Action Action(Player actor,string label,int points)
    {
        bool human=actor.IsHuman || actor.RemoteHuman;
        return new(points+(human?12:0),actor.Team,(human?"Joueur ":"Bot ")+actor.SeatNumber,label);
    }

    internal void Shot(Ball b,Player p,int tier,bool pass,bool counter)
    {
        if(pass)return;
        // EndThreat efface la courbe au moment du contact.
        string style=counter?"Contre":b.IsLob?"Lob":b.Bend<0?"Courbe gauche":b.Bend>0?"Courbe droite":
            tier>=2?"Tir chargé":"Tir";
        int bonus=(counter?7:b.IsLob || b.Bend!=0?5:0)+Mathf.Clamp(tier,0,3);
        flights[b.GetInstanceId()]=(b.ThrownAt,style,bonus);
        if(Framed(b.GlobalPosition) || Framed(p.Torso))time.Mark(Action(p,style,1+bonus),.78);
    }

    internal void Hit(Player victim,Player by,Ball b,Vector3 at)
    {
        // Si seul le lancer était à l'image, il reste candidat comme tel.
        // Un résultat invisible ne doit jamais évincer un impact réellement filmé.
        if(victim.Team==by.Team || !(Framed(at) || Framed(victim.Torso)))return;
        bool ko=victim.Hearts<=0;
        string label=ko?"K.O.":"Touché";
        int rank=ko?100:45;
        if(flights.Remove(b.GetInstanceId(),out var shot) && shot.time==b.ThrownAt)
        {
            if(shot.kind!="Tir")label+="   ·   "+shot.kind;
            rank+=shot.bonus;
        }
        if(b.ThrowOrigin.DistanceSquaredTo(at)>64)rank+=3;
        time.Mark(Action(by,label,rank),.21);
    }

    internal void Knockout(Player victim,Player? by)
    {
        if(by!=null && by.Team!=victim.Team && Framed(victim.Torso))time.Mark(Action(by,"K.O.",99),.21);
    }

    internal void Update(MatchPhase phase,double delta,Vector2 size)
    {
        int frame=time.Tick(phase,delta);
        if(phase is not (MatchPhase.Playing or MatchPhase.Overtime))flights.Clear();
        if(frame<0)return;
        // Le chronomètre et le bandeau des équipes filmés restent hors du
        // recadrage. Le score de la pause affiché au-dessus reste en direct.
        source.RegionRect=Crop(size);
        source.Scale=Vector2.One*(Width/source.RegionRect.Size.X);
        source.Position=Origin(frame);
        atlas.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    static Vector2 Origin(int slot)=>new(slot%Columns*Width,slot/Columns*Height);

    internal void Draw(Control screen,Rect2 target)
    {
        screen.DrawTextureRectRegion(atlas.GetTexture(),target,new Rect2(Origin(time.Picture),new Vector2(Width,Height)));
    }
}
