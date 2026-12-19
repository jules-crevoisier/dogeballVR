using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Effet éphémère : vit <see cref="Duration"/> secondes de temps de jeu (GameClock, déterministe en --fixed-fps), appelle
/// <see cref="Tick"/> avec la progression 0..1 puis se libère. Sert aux bandeaux, éclats, étoiles, anneaux d'impact.
/// </summary>
public partial class FxNode : Node3D
{
    public float Duration = 1f;
    public Action<FxNode, float>? Tick;
    public Action<FxNode>? Finished;
    double born;

    public override void _EnterTree() => born = GameClock.Now;

    public override void _Process(double delta)
    {
        float k = Duration <= 0f ? 1f : (float)((GameClock.Now - born) / Duration);
        Tick?.Invoke(this, Mathf.Clamp(k, 0f, 1f));
        if (k >= 1f) { Finished?.Invoke(this); QueueFree(); }
    }
}
