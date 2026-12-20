using Godot;

namespace EvaArene;

/// <summary>Horloge de jeu en secondes, dérivée des pas de physique : identique d'un run à l'autre avec --fixed-fps (tests).</summary>
public static class GameClock
{
    public static double Now => Engine.GetPhysicsFrames() / (double)Engine.PhysicsTicksPerSecond;
    public static float Dt => 1f / Engine.PhysicsTicksPerSecond;
}
