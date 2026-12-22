using Godot;

namespace EvaArene;

/// <summary>La retransmission du mode spectateur utilise la même régie que le PC de salle.</summary>
public partial class TvScoreOverlay : CanvasLayer
{
    public override void _Ready()
    {
        Layer=5;
        if (Main.Instance != null)
            AddChild(new BroadcastPanel { Game=Main.Instance, Local=true });
    }
}
