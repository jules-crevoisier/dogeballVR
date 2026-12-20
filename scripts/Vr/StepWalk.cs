using Godot;

namespace EvaArene;

/// <summary>Cadence du casque en repère physique. Deux oscillations requises, jamais de déplacement sur une seule flexion.</summary>
public sealed class StepWalk
{
    float baseline, peak, low, elapsed, speed;
    bool ready, rising, first;

    public void Reset()
    {
        ready = rising = first = false;
        speed = elapsed = 0;
    }

    public float Sample(float dt, float height, bool enabled)
    {
        if (!enabled || dt <= 0 || dt > .1f || !float.IsFinite(height))
        {
            Reset();
            return 0;
        }
        if (!ready || Mathf.Abs(height - baseline) > .105f)
        {
            Reset();
            ready = true;
            baseline = low = peak = height;
            return 0;
        }
        baseline = Mathf.Lerp(baseline, height, dt * 1.5f);
        elapsed += dt;
        low = Mathf.Min(low, height);
        if (!rising && height - low > .017f)
        {
            rising = true;
            peak = height;
        }
        if (rising)
        {
            peak = Mathf.Max(height, peak);
            if (peak - height > .013f)
            {
                if (first && elapsed >= .27f && elapsed <= .86f)
                    speed = Mathf.Clamp(.34f / elapsed, .38f, .85f);
                else speed = 0;
                first = true;
                elapsed = 0;
                rising = false;
                low = height;
            }
        }
        return speed * Mathf.Clamp((.68f - elapsed) / .2f, 0, 1);
    }
}
