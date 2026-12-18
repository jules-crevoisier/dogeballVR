using Godot;

namespace LancerVR;

/// <summary>
/// Vitesse de lâcher d'une balle tenue, à partir des positions de la balle (point de tenue dans la paume) image par image.
/// On lâche souvent la balle quand la main ralentit déjà : on prend donc le pic de vitesse des dernières
/// <see cref="Tuning.PeakWindowMs"/> ms, lissé sur <see cref="Tuning.SmoothMs"/> ms autour de ce pic, et pas la vitesse à
/// l'instant du lâcher. La rotation du poignet est comprise, puisque c'est le point de la balle qui est suivi.
/// </summary>
public sealed class ThrowEstimator
{
    const int Capacity = 48;
    readonly double[] times = new double[Capacity];
    readonly Vector3[] points = new Vector3[Capacity];
    int count, head;

    public void Clear() { count = 0; head = 0; }

    public int Count => count;

    public void Add(double time, Vector3 point)
    {
        if (count > 0 && time <= times[Index(count - 1)]) return; // même image : ignorée
        times[head] = time;
        points[head] = point;
        head = (head + 1) % Capacity;
        if (count < Capacity) count++;
    }

    int Index(int i) => (head - count + i + Capacity * 2) % Capacity; // i = 0 : le plus ancien

    /// <summary>Vitesse moyenne (m/s) sur les <paramref name="seconds"/> dernières secondes (main en mouvement ou non).</summary>
    public float RecentSpeed(double seconds)
    {
        if (count < 2) return 0f;
        int last = count - 1, first = last;
        double now = times[Index(last)];
        while (first > 0 && times[Index(first - 1)] >= now - seconds) first--;
        if (first == last) first = last - 1;
        double dt = now - times[Index(first)];
        return dt <= 1e-5 ? 0f : (points[Index(last)] - points[Index(first)]).Length() / (float)dt;
    }

    /// <summary>Vitesse estimée au lâcher (m/s), avant multiplicateur. Zéro sans assez d'échantillons.</summary>
    public Vector3 Estimate(float peakWindowMs, float smoothMs)
    {
        if (count < 2) return Vector3.Zero;
        double now = times[Index(count - 1)];
        double from = now - peakWindowMs / 1000.0;

        // Vitesses entre images successives dans la fenêtre.
        int best = -1;
        float bestSpeed = -1f;
        for (int i = 1; i < count; i++)
        {
            double t1 = times[Index(i)];
            if (t1 < from) continue;
            double dt = t1 - times[Index(i - 1)];
            if (dt <= 1e-5) continue;
            float s = (points[Index(i)] - points[Index(i - 1)]).Length() / (float)dt;
            if (s > bestSpeed) { bestSpeed = s; best = i; }
        }
        if (best < 0) return Vector3.Zero;

        // Moyenne autour du pic : déplacement entre deux instants qui encadrent le pic sur la durée de lissage.
        double center = (times[Index(best)] + times[Index(best - 1)]) * 0.5;
        double half = smoothMs / 2000.0;
        int a = best - 1, b = best;
        while (a > 0 && times[Index(a - 1)] >= center - half) a--;
        while (b < count - 1 && times[Index(b + 1)] <= center + half) b++;
        double span = times[Index(b)] - times[Index(a)];
        if (span <= 1e-5) return Vector3.Zero;
        return (points[Index(b)] - points[Index(a)]) / (float)span;
    }

    /// <summary>
    /// Vitesse par droite de régression (moindres carrés) sur les positions des <paramref name="windowMs"/> dernières ms
    /// (méthode conseillée par « Why throwing in VR sucks », Game Developer) : moins molle qu'une moyenne, moins bruitée
    /// qu'une différence entre deux images.
    /// </summary>
    public Vector3 Regression(float windowMs)
    {
        if (count < 2) return Vector3.Zero;
        double now = times[Index(count - 1)];
        double from = now - windowMs / 1000.0;
        int first = count - 1;
        while (first > 0 && times[Index(first - 1)] >= from) first--;
        if (first == count - 1) first = count - 2;
        int n = count - first;
        double mt = 0; var mp = Vector3.Zero;
        for (int i = first; i < count; i++) { mt += times[Index(i)] - now; mp += points[Index(i)]; }
        mt /= n; mp /= n;
        double stt = 0; var stp = Vector3.Zero;
        for (int i = first; i < count; i++)
        {
            double dt = times[Index(i)] - now - mt;
            stt += dt * dt;
            stp += (points[Index(i)] - mp) * (float)dt;
        }
        return stt <= 1e-9 ? Vector3.Zero : stp / (float)stt;
    }

    /// <summary>Vitesse finale de la balle : multiplicateur, plafond, et vitesse minimale d'un vrai geste.</summary>
    public static Vector3 Shape(Vector3 hand, float multiplier, float minSpeed, float maxSpeed)
    {
        var v = hand * multiplier;
        if (v.Length() < minSpeed) return hand; // simple lâcher : la balle tombe avec la main
        return v.LimitLength(maxSpeed);
    }
}
