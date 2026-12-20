using System;
using Godot;

namespace EvaArene;

/// <summary>Règles pures des objets (GDD § 7, F5) : tirage pondéré et geste de la montre. Testables sans scène.</summary>
public static class ItemRules
{
    /// <summary>Poids de la bombe selon l'écart de KO de l'équipe (0..2) : w = base × (1 + 0,5 × écart).</summary>
    public static float BombWeight(int deficit)
    {
        var it = Tuning.C.Items;
        return it.WeightBomb * (1f + it.CatchUpBonus * Mathf.Clamp(deficit, 0, 2));
    }

    /// <summary>Probabilité de la bombe (F5) : 67 % à 2 KO de retard, 50 % à égalité.</summary>
    public static float BombProbability(int deficit)
    {
        float wb = BombWeight(deficit), ws = Tuning.C.Items.WeightShield;
        return wb / (wb + ws);
    }

    /// <summary>Tire un objet, pondéré en faveur de l'équipe menée (F5).</summary>
    public static ItemKind Draw(int deficit, Random rng) => rng.NextDouble() < BombProbability(deficit) ? ItemKind.Bomb : ItemKind.Shield;

    /// <summary>Poignet gauche retourné : le dos de la manette (axe Y de la main) regarde la tête (cosinus ≥ WatchFlipDot).</summary>
    public static bool WatchFacingHead(Player p)
    {
        var hand = p.Hands[(int)HandSide.Left];
        var toHead = p.HeadPos - hand.Origin;
        if (toHead.LengthSquared() < 1e-6f) return false;
        return hand.Basis.Y.Normalized().Dot(toHead.Normalized()) >= Tuning.C.Items.WatchFlipDot;
    }
}

/// <summary>
/// Point d'entrée de la bombe pour le lot « cœur de jeu » : à brancher sur Ball.BombDetonate (contact joueur, collée au décor)
/// par l'intégration, car l'action n'existe pas dans ce lot.
/// </summary>
public static class BombRules
{
    /// <summary>Fait exploser la bombe en <paramref name="at"/> : 1 cœur aux adversaires du lanceur dans BombRadius m.</summary>
    public static void Detonate(Ball ball, Vector3 at) => MatchDirector.Current?.Items?.Detonate(ball, at, false);
}

/// <summary>Point d'entrée du bouclier pour le lot « cœur de jeu » : à brancher sur ShieldHit par l'intégration.</summary>
public static class ShieldRules
{
    /// <summary>Le bouclier de <paramref name="p"/> a pris un coup : il est consommé.</summary>
    public static void OnHit(Player p) => MatchDirector.Current?.Items?.ShieldHit(p, null);
    /// <summary>Idem avec la balle (ShieldBlocked ; une bombe s'y colle et explose sans blesser 0,5 s plus tard).</summary>
    public static void OnHit(Player p, Ball? ball) => MatchDirector.Current?.Items?.ShieldHit(p, ball);
    public static bool IsActive(Player p) => p.ActiveItem == ItemKind.Shield;
    /// <summary>Secondes restantes de bouclier (0 si aucun).</summary>
    public static float Remaining(Player p) => MatchDirector.Current?.Items?.ShieldRemaining(p) ?? 0f;
}
