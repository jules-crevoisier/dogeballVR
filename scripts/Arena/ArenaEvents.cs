using System;

namespace EvaArene;

/// <summary>
/// Événements propres au lot « arène/sécurité » (ajout : GameEvents.cs appartient au squelette). La présentation (HUD, Fx, son) s'y abonne
/// comme aux GameEvents ; <see cref="Clear"/> les débranche (tests).
/// </summary>
public static class ArenaEvents
{
    /// <summary>Garde-corps qui s'allume (vrai) ou s'éteint (faux) : 1 s d'avertissement avant le fondu (GDD § 6).</summary>
    public static event Action<Player, bool>? RailWarning;
    /// <summary>Le recalage vient d'aboutir pour ce joueur.</summary>
    public static event Action<Player>? Calibrated;
    /// <summary>Un monte-charge change de verrou : id, verrouillé (tour occupée) ?</summary>
    public static event Action<string, bool>? LiftLocked;
    /// <summary>Une balle entre (vrai) ou ressort (faux) d'une bouche à balle : id de la bouche, balle.</summary>
    public static event Action<string, Ball, bool>? BallMouth;

    public static void RaiseRailWarning(Player p, bool on) => RailWarning?.Invoke(p, on);
    public static void RaiseCalibrated(Player p) => Calibrated?.Invoke(p);
    public static void RaiseLiftLocked(string id, bool locked) => LiftLocked?.Invoke(id, locked);
    public static void RaiseBallMouth(string id, Ball b, bool entered) => BallMouth?.Invoke(id, b, entered);

    public static void Clear() { RailWarning = null; Calibrated = null; LiftLocked = null; BallMouth = null; }
}
