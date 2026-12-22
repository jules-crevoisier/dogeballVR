using System;
using Godot;

namespace EvaArene;

/// <summary>Ce que le bot fait d'une balle qui arrive.</summary>
public enum DefKind { None, Catch, Dodge }

/// <summary>Plan de défense contre UNE balle : décidé une fois, à l'instant où le bot « voit » le lancer.</summary>
public sealed class DefPlan
{
    public DefKind Kind = DefKind.None;
    public Ball? B;
    public double LaunchAt, SeenAt, ImpactAt, CloseAt, StartAt, EndAt;
    public bool TwoHands;
    public HandSide Hand;
    public Vector3 DodgeDir;
    public bool Active(double now) => Kind != DefKind.None && now < EndAt;
}

public sealed partial class BotDriver
{
    DefPlan def = new();
    Ball? recvBall;

    /// <summary>Plan de défense courant (lecture, tests).</summary>
    public DefPlan Defense => def;

    /// <summary>La balle va-t-elle toucher ma capsule ? <paramref name="eta"/> = secondes avant l'impact.</summary>
    bool Threat(Ball b, out float eta)
    {
        eta = 999f;
        var rel = P.Torso - b.GlobalPosition;
        float speed = b.Velocity.Length();
        if (speed < 2f) return false;
        var dir = b.Velocity / speed;
        float along = rel.Dot(dir);
        if (along < 0f) return false;
        var perp = rel - dir * along;
        float lateral = new Vector2(perp.X, perp.Z).Length();
        bool targeted = b.Target == P;
        float hitR = Tuning.C.Defense.BodyRadius + b.Radius;
        if (!targeted && (lateral > hitR + 0.3f || Mathf.Abs(perp.Y) > 1.0f)) return false;
        if (Map.SegmentBlocked(b.GlobalPosition, P.Torso)) return false;     // un décor la protège : se cacher marche
        eta = Mathf.Max(0f, (along - 0.3f) / speed);
        return true;
    }

    void SenseDefense(double now)
    {
        // Une seule réaction par lancer, même si la balle est réutilisée immédiatement.
        if (def.B != null && (!GodotObject.IsInstanceValid(def.B) || def.B.State != BallState.Flying ||
            def.B.ThrownAt != def.LaunchAt)) def = new DefPlan();
        if (now >= def.EndAt) def.Kind = DefKind.None;
        recvBall = null;
        if (P.IsGhost || Phase is not (MatchPhase.Playing or MatchPhase.Overtime)) return;

        Ball? worst = null; float bestEta = 999f;
        foreach (var b in Ball.All)
        {
            if (b.State != BallState.Flying || b.LastThrower == null || b.LastThrower.GetParent() != P.GetParent()) continue;
            if (b.LastThrower.Team == P.Team)
            {
                // passe d'un coéquipier : on tend la main libre
                if (b.LastThrower != P && b.IsPass && (b.Target == P || (b.GlobalPosition - P.Head.Origin).Length() < 5f && b.Target == null) && P.HeldBall == null && P.HandsActive)
                    recvBall = b;
                continue;
            }
            if (Threat(b, out float eta) && eta < bestEta) { bestEta = eta; worst = b; }
        }
        if (worst == null || def.B == worst) return;
        Plan(worst, bestEta, now);
    }

    void Plan(Ball b, float eta, double now)
    {
        var plan = new DefPlan { B = b, LaunchAt = b.ThrownAt };
        double impactAt = now + eta;
        float react = Tuning.C.Bots.ReactionScale * Mathf.Lerp(Tuning.C.Bots.ReactionMax, Tuning.C.Bots.ReactionMin, Skill) * (0.85f + 0.3f * (float)rng.NextDouble());
        // Le regard doit rattraper une attaque sur le flanc avant de fermer la main.
        float offAxis = Mathf.RadToDeg(P.Gaze.AngleTo(b.GlobalPosition - P.HeadPos));
        float turn = Mathf.Max(0, offAxis - 55f) / Tuning.C.Bots.GazeTurnRate;
        double seenAt = Math.Max(now, b.ThrownAt + react + turn);
        plan.SeenAt = seenAt; plan.ImpactAt = impactAt; plan.EndAt = impactAt + 0.45;
        def = plan;
        if (seenAt > impactAt - 0.08) return;              // trop tard : le coup est pris

        bool canCatch = P.HandsActive && P.HeldBall == null && b.Kind == BallKind.Normal;
        // La compétence reste perceptible au-dessus de 50 %, même face au ballon.
        double pCatch = Mathf.Clamp(Mathf.Lerp(Tuning.C.Bots.CatchBonus, Tuning.C.Bots.CatchSuccessAtSkill1, Skill), 0f, 1f);
        double roll = rng.NextDouble();
        bool wantCatch = false, wantDodge = false, badCatch = false;
        if (canCatch && roll < pCatch) wantCatch = true;
        else if (impactAt - seenAt >= 0.3 && rng.NextDouble() < 0.7) wantDodge = true;
        else if (canCatch && rng.NextDouble() < 0.5) { wantCatch = true; badCatch = true; }
        if (!wantCatch && !wantDodge && P.HeldBall != null && impactAt - seenAt >= 0.3) wantDodge = true;

        if (wantCatch)
        {
            plan.Kind = DefKind.Catch;
            plan.TwoHands = b.Tier >= 2 && !(Skill < 1f && rng.NextDouble() < (1f - Skill) * 0.35f);
            plan.Hand = prefHand;
            float w;
            if (!badCatch)
            {
                float mu = Mathf.Lerp(0.30f, 0.12f, Skill), sigma = Mathf.Lerp(0.10f, 0.03f, Skill);
                w = Mathf.Clamp(mu + sigma * Gauss(), 0.03f, Tuning.C.Defense.Window - 0.02f);
            }
            else
                w = rng.NextDouble() < 0.5 ? Tuning.C.Defense.Window + 0.05f + 0.2f * (float)rng.NextDouble() : -0.04f - 0.1f * (float)rng.NextDouble();
            plan.CloseAt = Math.Max(seenAt + 0.05, impactAt - w);
            LastCatchCloseAt = plan.CloseAt; LastCatchImpactAt = impactAt;
        }
        else if (wantDodge)
        {
            var h = new Vector3(b.Velocity.X, 0, b.Velocity.Z);
            if (h.LengthSquared() < 0.01f) return;
            var n = new Vector3(-h.Z, 0, h.X).Normalized();
            var rel = new Vector3(P.Torso.X - b.GlobalPosition.X, 0, P.Torso.Z - b.GlobalPosition.Z);
            float sign = rel.Dot(n) >= 0 ? 1f : -1f;                // s'écarte du côté où il est déjà décalé
            var pos = new Vector3(P.Head.Origin.X, 0, P.Head.Origin.Z);
            float reach = Tuning.C.Bots.DodgeSpeed * 0.4f;
            bool a = Nav.IsWalkable(pos + n * sign * reach), c = Nav.IsWalkable(pos - n * sign * reach);
            if (!a && !c) return;
            if (!a) sign = -sign;
            plan.Kind = DefKind.Dodge; plan.DodgeDir = n * sign; plan.StartAt = seenAt; plan.EndAt = Math.Min(impactAt + 0.1, seenAt + 0.5);
        }
    }
}
