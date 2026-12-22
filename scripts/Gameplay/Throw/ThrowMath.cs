using Godot;

namespace EvaArene;

/// <summary>
/// Formules pures du lancer et de la géométrie de touche (GDD F2, F3, § 4 Volumes), sans état ni nœud : testables seules.
/// Toutes les valeurs viennent de <see cref="Tuning"/>.
/// </summary>
public static class ThrowMath
{
    /// <summary>Angle entre deux vecteurs, en degrés (0 si l'un est nul).</summary>
    public static float AngleDeg(Vector3 a, Vector3 b)
    {
        if (a.LengthSquared() < 1e-10f || b.LengthSquared() < 1e-10f) return 0f;
        return Mathf.RadToDeg(a.AngleTo(b));
    }

    /// <summary>F2 : score d'un candidat de verrou (le plus petit gagne) = angle + 0,5°/m × distance.</summary>
    public static float LockScore(float angleDeg, float distance) => angleDeg + Tuning.C.Throw.LockDistanceWeight * distance;

    /// <summary>F3 : vitesse d'une balle verrouillée = min(clamp(geste, 8, 13) × (1 + 0,1 × palier), 17, d / t_min).</summary>
    public static float LockedSpeed(float gesture, int tier, float distance)
    {
        var t = Tuning.C.Throw;
        float v = Mathf.Clamp(gesture, t.VMinLocked, t.VClampMax) * (1f + t.TierBonus * tier);
        return Mathf.Min(Mathf.Min(v, t.VMax), distance / t.TMin);
    }

    /// <summary>2 m et salon : un geste court part franchement, même à bout portant.</summary>
    public static float HomeSpeed(float gesture, int tier)
    {
        var t = Tuning.C.Throw;
        return Mathf.Min(t.VMax, Mathf.Clamp(gesture, 9.5f, t.VClampMax) + 2f * Mathf.Clamp(tier, 0, 3));
    }

    /// <summary>Vitesse de vol d'une passe : clamp(|geste|, 6, 10).</summary>
    public static float PassSpeed(float gesture) => Mathf.Clamp(gesture, Tuning.C.Throw.PassVMin, Tuning.C.Throw.PassVMax);

    /// <summary>F3 : balle non verrouillée, v = min(geste, d_min / t_min) (d_min = infini : pas de ralentissement).</summary>
    public static float FreeSpeed(float gesture, float nearestDist)
    {
        var t = Tuning.C.Throw;
        return Mathf.Min(Mathf.Min(gesture, t.VMax), nearestDist / t.TMin);
    }

    /// <summary>Distance au carré entre deux segments, avec les paramètres des points les plus proches (Ericson).</summary>
    public static float SegmentSegmentDistSq(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
    {
        var d1 = q1 - p1; var d2 = q2 - p2; var r = p1 - p2;
        float a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r);
        const float eps = 1e-9f;
        if (a <= eps && e <= eps) { s = t = 0f; return r.LengthSquared(); }
        if (a <= eps) { s = 0f; t = Mathf.Clamp(f / e, 0f, 1f); }
        else
        {
            float c = d1.Dot(r);
            if (e <= eps) { t = 0f; s = Mathf.Clamp(-c / a, 0f, 1f); }
            else
            {
                float b = d1.Dot(d2), denom = a * e - b * b;
                s = denom > eps ? Mathf.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Mathf.Clamp(-c / a, 0f, 1f); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp((b - c) / a, 0f, 1f); }
            }
        }
        return ((p1 + d1 * s) - (p2 + d2 * t)).LengthSquared();
    }

    /// <summary>Distance du point <paramref name="p"/> au segment a→b ; <paramref name="s"/> = position (0..1) du point le plus proche.</summary>
    public static float SegmentPointDist(Vector3 a, Vector3 b, Vector3 p, out float s)
    {
        var ab = b - a;
        float l = ab.LengthSquared();
        s = l < 1e-10f ? 0f : Mathf.Clamp((p - a).Dot(ab) / l, 0f, 1f);
        return (a + ab * s).DistanceTo(p);
    }

    /// <summary>Tourne <paramref name="from"/> vers <paramref name="to"/> (unitaires) d'au plus <paramref name="maxRad"/>.</summary>
    public static Vector3 RotateToward(Vector3 from, Vector3 to, float maxRad)
    {
        float ang = from.AngleTo(to);
        if (ang <= maxRad || ang < 1e-5f) return to;
        var axis = from.Cross(to);
        if (axis.LengthSquared() < 1e-10f) axis = from.Cross(Vector3.Up).LengthSquared() > 1e-6f ? from.Cross(Vector3.Up) : Vector3.Right;
        return from.Rotated(axis.Normalized(), maxRad).Normalized();
    }
}

/// <summary>Ligne de vue : celle de l'arène (si elle existe) ET un rayon physique contre la couche Decor (indépendant du lot arène).</summary>
public static class Sight
{
    /// <summary>Vrai si rien de solide (couche Decor) ne coupe le segment a→b.</summary>
    public static bool Clear(Node3D from, Vector3 a, Vector3 b)
    {
        if (Arena.Current is { } arena && arena.IsInsideTree()) return arena.LineOfSight(a,b);
        if (!from.IsInsideTree()) return true;
        var space = from.GetWorld3D()?.DirectSpaceState;
        if (space == null) return true;
        var q = PhysicsRayQueryParameters3D.Create(a, b, Layers.Decor);
        return space.IntersectRay(q).Count == 0;
    }
}
