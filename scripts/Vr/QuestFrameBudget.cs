using Godot;

namespace EvaArene;

/// <summary>Le casque choisit la géométrie à distance. Le PC garde tous les détails.
/// Aucun changement de taille du tampon stéréo, de fréquence physique ou de pose.</summary>
public partial class QuestFrameBudget : Node
{
    internal const float Standard = 3.25f, Busy = 5f;
    internal static QuestFrameBudget? Current { get; private set; }
    internal double CpuMs, GpuMs;
    internal int Draws, Primitives;
    internal float Detail { get; private set; } = Standard;
    int late, stable, frames;
    ulong start;
    Viewport view=null!;
    Rid rid;

    public override void _Ready()
    {
        view=GetViewport();
        rid=view.GetViewportRid();
        view.MeshLodThreshold=Standard;
        Current=this;
        // La mesure n'est demandée que pour le viewport du casque.
        RenderingServer.ViewportSetMeasureRenderTime(rid,true);
    }

    public override void _ExitTree()
    {
        if(Current!=this) return;
        RenderingServer.ViewportSetMeasureRenderTime(rid,false);
        Current=null;
    }

    internal static float Select(float current, double fps, ref int missed, ref int smooth)
    {
        // Deux secondes sous le budget. Huit bonnes secondes pour remonter,
        // sans changer de niveau à chaque pic de particules.
        missed=fps<67 ? missed+1 : 0;
        smooth=fps>=71 ? smooth+1 : 0;
        if(missed>=2) return Busy;
        if(smooth>=8) return Standard;
        return current;
    }

    public override void _Process(double delta)
    {
        ulong now=Time.GetTicksUsec();
        if (!XrBoot.Focused || start==0 || now-start>1500000 ||
            MatchDirector.Current?.Phase is not (MatchPhase.Playing or MatchPhase.Overtime))
        {
            start=now;
            frames=late=stable=0;
            return;
        }
        frames++;
        if(now-start<1000000) return;
        float next=Select(Detail,frames*1000000.0/(now-start),ref late,ref stable);
        start=now;
        frames=0;
        if(next!=Detail) view.MeshLodThreshold=Detail=next;
        CpuMs=RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        GpuMs=RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        Draws=(int)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        Primitives=(int)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
    }
}
