using Godot;

namespace EvaArene;

/// <summary>Les deux équipes. Orange part à l'ouest (x &lt; 0), Bleu à l'est.</summary>
public enum Team { Orange = 0, Bleu = 1 }

public enum HandSide { Left = 0, Right = 1 }

/// <summary>Couche « Position » des états du joueur (GDD § States). Priorité : TrackingLost &gt; Ghost &gt; OutOfZone &gt; OutOfPlay &gt; le reste.</summary>
public enum PositionState { InPlay, OutOfPlay, OutOfZone, Terrace, Perched, Ghost, TrackingLost }

/// <summary>Couche « Mains » (GDD § States). Priorité : Stunned &gt; Disarmed &gt; le reste.</summary>
public enum HandsState { Free, Guard, Disarmed, Stunned, BombCarrier, Defusing }

/// <summary>Can : canette crachée par un distributeur (Le Quartier), à lancer ; elle étourdit sans ôter de cœur.</summary>
public enum BallKind { Normal, Bomb, Can }

/// <summary>OnPad : posée sur un plot ; Floating : remonte/flotte à 1 m ; Loose : libre (rebonds) ; Held : en main ; Flying : lancée ; InPipe : dans une bouche à balle.</summary>
public enum BallState { OnPad, Floating, Loose, Held, Flying, InPipe }

public enum ItemKind { None, Bomb, Shield }

public enum MatchPhase { Boot, Tutorial, WaitingMarks, Countdown, Playing, Overtime, RoundEnd, Pause, MatchEnd }

/// <summary>Modes de lancement (Main) : vitrine = 1 humain + 3 bots ; spectacle = 4 bots + caméra TV ; tuto = 30 s guidées puis vitrine.</summary>
public enum GameMode { Vitrine, Spectacle, Tuto, Test }

/// <summary>Couleurs d'équipe et utilitaires partagés.</summary>
public static class TeamColors
{
    /// <summary>Orange #FF6A1A et bleu #2E9BFF (sRGB), les mêmes que le jeu PC.</summary>
    public static Color Of(Team t) => t == Team.Orange ? new Color("ff6a1a") : new Color("2e9bff");
    public static Team Other(Team t) => t == Team.Orange ? Team.Bleu : Team.Orange;
    public static string Name(Team t) => t == Team.Orange ? "ORANGE" : "BLEU";
}

/// <summary>Couches de collision (bits). Les décors bloquent balles, regard et verrou ; jamais le corps (sol réel vide).</summary>
public static class Layers
{
    public const uint Decor = 1;        // pans de bois, étals, tours, terrasses, garde-corps : bloque balle et ligne de vue
    public const uint Floor = 2;        // sols virtuels (sol, dessus de terrasse, tour, passerelle) : la balle rebondit dessus
    public const uint Ball = 4;
    public const uint Body = 8;         // capsules des joueurs (zones de touche, Area3D)
    public const uint Hand = 16;        // volumes des mains
    public const uint Shield = 32;
}
