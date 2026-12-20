using Godot;

namespace EvaArene;

/// <summary>Horloge de jeu en secondes, dérivée des pas de physique : identique d'un run à l'autre avec --fixed-fps (tests).</summary>
public static class GameClock
{
    static ulong skipped;
    static ulong? paused;
    public static void Pause(bool value)
    {
        if (value) paused ??= Engine.GetPhysicsFrames();
        else if (paused.HasValue)
        {
            skipped += Engine.GetPhysicsFrames() - paused.Value;
            paused = null;
        }
    }
    public static double Now => ((paused ?? Engine.GetPhysicsFrames()) - skipped) / (double)Engine.PhysicsTicksPerSecond;
    public static float Dt => 1f / Engine.PhysicsTicksPerSecond;
}
