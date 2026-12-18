using Godot;

namespace LancerVR;

/// <summary>
/// Vol du ballon de hand : pesanteur, traînée de l'air (½ρ·Cd(v)·A·v²) et force de Magnus (effet, ½ρ·A·CL·v², perpendiculaire).
/// La même formule sert à la balle en jeu (<see cref="Ball"/>) et aux visées calculées (partenaire, tests),
/// pour que les passes calculées arrivent là où la vraie balle arrive.
/// </summary>
public static class BallFlight
{
    static Vector3 G => new(0f, -9.8f * Tuning.Gravity, 0f);

    /// <summary>Coefficient de traînée à la vitesse s (m/s) : sphère lente, puis crise de traînée entre 12 et 18 m/s.</summary>
    public static float DragCoefficient(float s)
    {
        float k = Mathf.Clamp((s - Tuning.DragFastFrom) / Mathf.Max(0.1f, Tuning.DragFastTo - Tuning.DragFastFrom), 0f, 1f);
        return Mathf.Lerp(Tuning.Drag, Mathf.Min(Tuning.Drag, Tuning.DragFast), k);
    }

    /// <summary>Coefficient de portance (Magnus) pour un paramètre de rotation S = rω/v : CL = 1,15·S^0,83, plafonné.</summary>
    public static float LiftCoefficient(float spinParam) =>
        spinParam <= 0f ? 0f : Mathf.Min(Tuning.LiftMax, 1.15f * Mathf.Pow(spinParam, 0.83f));

    /// <summary>Force de l'air sur le ballon (N) pour une vitesse v (m/s) et une rotation w (rad/s).</summary>
    public static Vector3 AirForce(Vector3 v, Vector3 w)
    {
        float s = v.Length();
        if (s < 0.5f) return Vector3.Zero;
        float k = 0.5f * Tuning.AirDensity * Tuning.BallArea;
        var drag = -k * DragCoefficient(s) * s * v;
        // Seule la rotation perpendiculaire à la vitesse fait dévier.
        var side = w.Cross(v);
        float sideLen = side.Length();
        if (sideLen < 1e-4f || Tuning.Magnus <= 0f) return drag;
        float wPerp = sideLen / s;
        float cl = LiftCoefficient(Tuning.BallRadius * wPerp / s);
        var magnus = Tuning.Magnus * k * cl * s * s * (side / sideLen);
        return drag + magnus;
    }

    /// <summary>Position après t secondes (Euler semi-implicite, comme le moteur physique, à 72 pas par seconde).</summary>
    public static Vector3 Simulate(Vector3 p, Vector3 v, Vector3 w, float t, float dt = 1f / 72f)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(t / dt));
        float h = t / n;
        for (int i = 0; i < n; i++)
        {
            v += (G + AirForce(v, w) / Tuning.BallMass) * h;
            p += v * h;
        }
        return p;
    }

    /// <summary>Vitesse de départ pour arriver en <paramref name="to"/> en <paramref name="t"/> secondes (tir du partenaire).</summary>
    public static Vector3 SolveTime(Vector3 from, Vector3 to, float t, Vector3 w)
    {
        var v = (to - from - 0.5f * G * t * t) / t; // dans le vide
        for (int i = 0; i < 6; i++) v += (to - Simulate(from, v, w, t)) / t;
        return v;
    }

    /// <summary>
    /// Vitesse de départ de norme <paramref name="speed"/> (trajectoire tendue) qui passe par <paramref name="to"/>, air compris.
    /// Nulle si la cible est hors de portée à cette vitesse.
    /// </summary>
    public static Vector3? SolveSpeed(Vector3 from, Vector3 to, float speed, Vector3 w)
    {
        var aim = to;
        Vector3? v = null;
        for (int i = 0; i < 8; i++)
        {
            v = Vacuum(from, aim, speed);
            if (v == null) return null;
            float y = HeightAtDistance(from, v.Value, w, to);
            if (float.IsNaN(y)) return null;
            float err = to.Y - y;
            if (Mathf.Abs(err) < 0.005f) break;
            aim.Y += err;
        }
        return v;
    }

    /// <summary>Hauteur de la balle quand elle a parcouru à plat la distance jusqu'à <paramref name="to"/> (NaN si elle n'y arrive pas).</summary>
    static float HeightAtDistance(Vector3 from, Vector3 v, Vector3 w, Vector3 to)
    {
        var flatTo = new Vector2(to.X - from.X, to.Z - from.Z);
        float dist = flatTo.Length();
        var p = from;
        const float h = 1f / 144f;
        for (int i = 0; i < 144 * 4; i++)
        {
            var prev = p;
            v += (G + AirForce(v, w) / Tuning.BallMass) * h;
            p += v * h;
            float d = new Vector2(p.X - from.X, p.Z - from.Z).Length();
            if (d >= dist)
            {
                float dPrev = new Vector2(prev.X - from.X, prev.Z - from.Z).Length();
                float k = d - dPrev > 1e-5f ? (dist - dPrev) / (d - dPrev) : 1f;
                return Mathf.Lerp(prev.Y, p.Y, k);
            }
        }
        return float.NaN;
    }

    /// <summary>Trajectoire tendue dans le vide à la vitesse donnée.</summary>
    public static Vector3? Vacuum(Vector3 from, Vector3 to, float speed)
    {
        float g = 9.8f * Tuning.Gravity;
        var d = to - from;
        var flat = new Vector3(d.X, 0, d.Z);
        float x = flat.Length(), y = d.Y;
        if (x < 0.1f) return null;
        float s2 = speed * speed;
        float root = s2 * s2 - g * (g * x * x + 2f * y * s2);
        if (root < 0f) return null;
        float angle = Mathf.Atan((s2 - Mathf.Sqrt(root)) / (g * x));
        return flat.Normalized() * Mathf.Cos(angle) * speed + Vector3.Up * Mathf.Sin(angle) * speed;
    }

    /// <summary>
    /// Vitesse de départ d'un lancer du joueur à <paramref name="speed"/> m/s pour arriver en <paramref name="to"/>,
    /// en tenant compte du rétro naturel qu'il recevra au lâcher (<see cref="VrHand.ThrowSpin"/>).
    /// </summary>
    public static Vector3? SolveThrow(Vector3 from, Vector3 to, float speed)
    {
        var v0 = SolveSpeed(from, to, speed, Vector3.Zero);
        if (v0 == null) return null;
        var spin = VrHand.ThrowSpin(v0.Value, Vector3.Zero, Vector3.Zero);
        return SolveSpeed(from, to, speed, spin) ?? v0;
    }
}
