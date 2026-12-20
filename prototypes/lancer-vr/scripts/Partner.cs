using System;
using Godot;

namespace LancerVR;

/// <summary>
/// Partenaire de passes : attrape les balles lancées vers lui (ou ramasse celles qui s'arrêtent près de lui),
/// puis les renvoie vers le joueur : droites, variées (gauche, droite, haut, bas) ou en cloche selon le réglage.
/// </summary>
public partial class Partner : Node3D
{
    public event Action<Ball>? PassReceived; // passe du joueur réussie
    public event Action<Ball, string>? PassSent;

    enum Phase { Ready, Holding, WindUp, Cooldown }
    Phase phase = Phase.Ready;
    double phaseAt;
    Ball? ball;
    int variety;
    Node3D handL = null!, handR = null!, body = null!;
    Vector3 handLRest = new(-0.28f, 1.25f, 0.32f), handRRest = new(0.28f, 1.25f, 0.32f);
    readonly System.Collections.Generic.Dictionary<Ball, double> restingSince = new();

    public Vector3 ChestPoint => ToGlobal(new Vector3(0, 1.25f, 0.25f));

    public override void _Ready()
    {
        body = new Node3D { Name = "Corps" };
        AddChild(body);
        var suit = Lancer.SuitMaterial;
        body.AddChild(Part(new CapsuleMesh { Radius = 0.2f, Height = 0.95f }, suit, new Vector3(0, 1.22f, 0)));
        body.AddChild(Part(new CapsuleMesh { Radius = 0.09f, Height = 0.85f }, suit, new Vector3(-0.11f, 0.45f, 0)));
        body.AddChild(Part(new CapsuleMesh { Radius = 0.09f, Height = 0.85f }, suit, new Vector3(0.11f, 0.45f, 0)));
        body.AddChild(Part(new SphereMesh { Radius = 0.13f, Height = 0.27f }, suit, new Vector3(0, 1.8f, 0)));
        // Visière et bandes lumineuses, comme les combinaisons EVA.
        body.AddChild(Part(new BoxMesh { Size = new Vector3(0.2f, 0.07f, 0.06f) }, Lancer.VisorMaterial, new Vector3(0, 1.82f, 0.1f)));
        body.AddChild(Part(new TorusMesh { InnerRadius = 0.19f, OuterRadius = 0.215f, Rings = 24, RingSegments = 8 }, Lancer.BandMaterial, new Vector3(0, 1.38f, 0)));
        body.AddChild(Part(new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.19f, Rings = 24, RingSegments = 8 }, Lancer.BandMaterial, new Vector3(0, 0.98f, 0)));
        handL = Hand(handLRest);
        handR = Hand(handRRest);
        // Ombre au sol douce (lisibilité de la distance).
        var shadow = Part(new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.004f }, Lancer.ShadowMaterial, new Vector3(0, 0.003f, 0));
        AddChild(shadow);
    }

    Node3D Hand(Vector3 rest)
    {
        var h = new Node3D { Position = rest };
        AddChild(h);
        h.AddChild(Part(new SphereMesh { Radius = 0.07f, Height = 0.14f }, Lancer.SuitMaterial, Vector3.Zero));
        h.AddChild(Part(new TorusMesh { InnerRadius = 0.055f, OuterRadius = 0.07f, Rings = 16, RingSegments = 6 }, Lancer.BandMaterial, new Vector3(0, 0, -0.05f), new Vector3(90, 0, 0)));
        return h;
    }

    static MeshInstance3D Part(Mesh mesh, Material mat, Vector3 pos, Vector3? rot = null) => new()
    {
        Mesh = mesh, MaterialOverride = mat, Position = pos, RotationDegrees = rot ?? Vector3.Zero,
    };

    public override void _PhysicsProcess(double delta)
    {
        double now = Lancer.Now;
        if (phase == Phase.Ready) TryCatch(now);
        Animate(now, (float)delta);

        switch (phase)
        {
            case Phase.Holding when now - phaseAt > Tuning.PartnerDelay:
                phase = Phase.WindUp; phaseAt = now; break;
            case Phase.WindUp when now - phaseAt > 0.32:
                Throw(now); break;
            case Phase.Cooldown when now - phaseAt > 0.5:
                phase = Phase.Ready; break;
        }
        if (ball != null && ball.Mode != Ball.State.Partner) ball = null; // remise en place (A/X) entre-temps
        if (ball != null && phase is Phase.Holding or Phase.WindUp)
        {
            ball.GlobalPosition = handR.GlobalPosition + GlobalBasis * new Vector3(0, 0.02f, Tuning.BallRadius + 0.03f);
        }
        foreach (var b in Ball.All) seen[b] = b.GlobalPosition;
    }

    // Position de chaque balle au passage précédent : le segment couvre tout le pas de physique (Ball.PreviousPosition
    // dépend de l'ordre des nœuds et ne couvre parfois que le saut du balayage).
    readonly System.Collections.Generic.Dictionary<Ball, Vector3> seen = new();

    void TryCatch(double now)
    {
        var chest = ChestPoint;
        foreach (var b in Ball.All)
        {
            var from = seen.TryGetValue(b, out var p0) ? p0 : b.GlobalPosition;
            if (b.Mode != Ball.State.Free) continue;
            // Passe en vol : la balle du joueur passe assez près du partenaire.
            if (b.LastThrower == Ball.By.Player && b.LinearVelocity.Length() > 1f
                && VrHand.SegmentDistance(from, b.GlobalPosition, chest) <= Tuning.PartnerCatchRadius)
            {
                Take(b, now);
                PassReceived?.Invoke(b);
                return;
            }
            // Balle arrêtée près de lui : il la ramasse et la renvoie aussi.
            var flat = new Vector2(b.GlobalPosition.X - GlobalPosition.X, b.GlobalPosition.Z - GlobalPosition.Z);
            if (flat.Length() < 2.2f && b.LinearVelocity.Length() < 0.4f)
            {
                if (!restingSince.TryGetValue(b, out var since)) restingSince[b] = now;
                else if (now - since > 1.0) { restingSince.Remove(b); Take(b, now); return; }
            }
            else restingSince.Remove(b);
        }
    }

    void Take(Ball b, double now)
    {
        ball = b;
        b.TakeByPartner();
        phase = Phase.Holding;
        phaseAt = now;
    }

    /// <summary>Le joueur demande une passe (bouton B/Y) : le partenaire prend une balle libre s'il n'en a pas.</summary>
    public bool RequestPass(double now)
    {
        if (phase != Phase.Ready) return false;
        // De préférence une balle loin du joueur : celle qui est à ses pieds ne disparaît pas sous ses yeux
        // (sauf si c'est la seule libre).
        Ball? best = null;
        float bestD = float.MaxValue;
        var player = Lancer.Instance?.Eye.GlobalPosition ?? Vector3.Zero;
        foreach (var b in Ball.All)
        {
            if (b.Mode != Ball.State.Free || b.LinearVelocity.Length() > 1.5f) continue; // pas une balle en plein vol
            var flat = b.GlobalPosition - player; flat.Y = 0;
            float d = b.GlobalPosition.DistanceTo(GlobalPosition) + (flat.Length() < 1.5f ? 100f : 0f);
            if (d < bestD) { bestD = d; best = b; }
        }
        if (best == null) return false;
        Take(best, now);
        phaseAt = now - Tuning.PartnerDelay + 0.25; // part vite
        return true;
    }

    void Throw(double now)
    {
        if (ball == null || !IsInstanceValid(ball) || ball.Mode != Ball.State.Partner) { ball = null; phase = Phase.Cooldown; phaseAt = now; return; }
        var player = Lancer.Instance!.PlayerChest;
        var right = Lancer.Instance.PlayerRight;
        string kind = "droite";
        float flight = 1f;
        var target = player;
        int mode = Tuning.PartnerPasses;
        if (mode == 1)
        {
            switch (variety++ % 4)
            {
                case 0: target += right * 0.45f; kind = "à droite"; break;
                case 1: target -= right * 0.45f; kind = "à gauche"; break;
                case 2: target += Vector3.Up * 0.35f; kind = "haute"; break;
                default: target += Vector3.Down * 0.4f; kind = "basse"; break;
            }
        }
        else if (mode == 2) { flight = 1.9f; kind = "en cloche"; }

        var from = ball.GlobalPosition;
        float dist = from.DistanceTo(target);
        float t = Mathf.Max(0.35f, dist / Mathf.Max(1f, Tuning.PartnerSpeed) * flight);
        // Un peu de rétro (rotation vers l'arrière, comme une passe de hand), et la visée tient compte de l'air et de l'effet.
        var dir = new Vector3(target.X - from.X, 0, target.Z - from.Z).Normalized();
        var spin = dir.Cross(Vector3.Up) * 8f;
        var v = BallFlight.SolveTime(from, target, t, spin);
        var b = ball;
        ball = null;
        b.Launch(v, spin, Ball.By.Partner, now);
        phase = Phase.Cooldown;
        phaseAt = now;
        PassSent?.Invoke(b, kind);
    }

    void Animate(double now, float dt)
    {
        // Toujours face au joueur.
        var p = Lancer.Instance?.PlayerChest ?? Vector3.Zero;
        var flat = new Vector3(p.X, GlobalPosition.Y, p.Z);
        if (flat.DistanceTo(GlobalPosition) > 0.1f)
        {
            var want = Basis.LookingAt(-(flat - GlobalPosition).Normalized(), Vector3.Up);
            GlobalBasis = GlobalBasis.Slerp(want, Mathf.Clamp(dt * 4f, 0f, 1f));
        }
        float bob = Mathf.Sin((float)now * 2.2f) * 0.015f;
        body.Position = new Vector3(0, bob, 0);
        Vector3 l = handLRest, r = handRRest;
        double t = now - phaseAt;
        switch (phase)
        {
            case Phase.Ready: // mains ouvertes devant la poitrine, prêtes à recevoir
                l += new Vector3(0, bob, 0); r += new Vector3(0, bob, 0); break;
            case Phase.Holding:
                r = new Vector3(0.24f, 1.15f, 0.3f); l = new Vector3(-0.22f, 1.1f, 0.22f); break;
            case Phase.WindUp: // armé : la main recule et monte, puis part vers l'avant
                float k = Mathf.Clamp((float)(t / 0.32), 0f, 1f);
                var back = new Vector3(0.34f, 1.55f, -0.25f);
                var front = new Vector3(0.22f, 1.35f, 0.5f);
                r = k < 0.7f ? handRRest.Lerp(back, k / 0.7f) : back.Lerp(front, (k - 0.7f) / 0.3f);
                break;
            case Phase.Cooldown:
                r = new Vector3(0.2f, 1.25f, 0.5f).Lerp(handRRest, Mathf.Clamp((float)(t / 0.5), 0f, 1f)); break;
        }
        handL.Position = handL.Position.Lerp(l, Mathf.Clamp(dt * 14f, 0f, 1f));
        handR.Position = phase == Phase.WindUp ? r : handR.Position.Lerp(r, Mathf.Clamp(dt * 14f, 0f, 1f));
    }
}
