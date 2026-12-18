using Godot;

namespace LancerVR;

/// <summary>
/// Positions de la balle tenue, image par image : la droite de régression sur les dernières ms dit si la main va vers
/// l'avant au moment où la poignée se relâche (lâcher en plein geste, <see cref="VrHand"/>). La vitesse du tir, elle,
/// vient du pic du geste (<see cref="VrHand.FindPeak"/>).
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
}
