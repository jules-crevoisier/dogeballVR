using Godot;

namespace EvaArene;

/// <summary>
/// Difficulté adaptative de la vitrine : les bots adverses règlent leur compétence (réaction, précision, attrape : jamais de triche
/// visible) pour que le joueur humain gagne de justesse. Écart = KO des bots − KO du joueur dans la manche, plus 2 par manche d'avance.
/// </summary>
public static class AdaptiveDifficulty
{
    /// <summary>Compétence visée selon l'avance <paramref name="lead"/> des bots (positive = bots devant → ils baissent).</summary>
    public static float TargetSkill(int lead)
    {
        var v = Tuning.C.Vitrine;
        return Mathf.Clamp(v.StartSkill - v.SkillPerKo * lead, v.SkillMin, v.SkillMax);
    }

    /// <summary>Avance des bots (équipe <paramref name="bots"/>) sur l'autre équipe dans le match en cours.</summary>
    public static int Lead(MatchDirector m, Team bots)
    {
        int b = (int)bots, h = 1 - b;
        return (m.RoundKo[b] - m.RoundKo[h]) + 2 * (m.RoundsWon[b] - m.RoundsWon[h]);
    }

    /// <summary>Glisse <paramref name="current"/> vers la cible sans saut visible (par seconde : Vitrine.SkillSlew).</summary>
    public static float Step(float current, float target, float dt) => Mathf.MoveToward(current, target, Tuning.C.Vitrine.SkillSlew * dt);
}
