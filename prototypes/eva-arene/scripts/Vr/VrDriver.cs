using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Pilote du joueur humain au casque : écrit la pose (tête, points de prise) et les boutons (hystérésis du prototype) dans le
/// <see cref="Player"/>, et lui transmet le lâcher détecté par <see cref="VrHand"/>. Ne décide d'aucune règle.
/// </summary>
public sealed class VrDriver : IPlayerDriver
{
    /// <summary>Recalage (lot Sécurité) : joueur, les deux gâchettes enfoncées, tête locale, regard local (repère tracking).</summary>
    public static Action<Player, bool, Vector3, Vector3>? CalibrationHook;
    /// <summary>Visée de la main droite pour le pointeur (lot 5b).</summary>
    public static Node3D? RightAim;
    public static bool RightTrigger;

    public readonly VrRig Rig;
    readonly bool[] trig = new bool[2];
    readonly (bool pending, Vector3 v, Vector3 spin)[] release = new (bool, Vector3, Vector3)[2];
    bool wired;

    public VrDriver(VrRig rig) { Rig = rig; }

    public void Drive(Player p, double delta)
    {
        if (!wired)
        {
            wired = true;
            for (int i = 0; i < 2; i++)
            {
                int h = i;
                Rig.Hands[i].Released += (side, v, spin) => release[h] = (true, v, spin);
                Rig.Hands[i].SetTeamColor(TeamColors.Of(p.Team));
            }
            RightAim = Rig.Controllers[1];
            GameEvents.DecorHandNear += OnDecorNear;
            localPlayer = p;
        }
        Rig.PlaceOrigin(p.FloorY);
        var t = Rig.Origin.Transform;
        var head = t * Rig.Camera.Transform;
        var hands = new Transform3D[2];
        double now = GameClock.Now;
        float dt = (float)delta;
        bool active = p.HandsActive;
        for (int i = 0; i < 2; i++)
        {
            var hand = Rig.Hands[i];
            hand.Gaze = p.Gaze;
            hand.Holding = p.HeldBall != null && (int)p.HeldHand == i;
            hand.SetGreyed(!active);
            hand.Tick(now, dt);
            var gt = hand.GlobalTransform;
            hands[i] = new Transform3D(gt.Basis, hand.HoldPoint);
            float tv = hand.TriggerValue;
            trig[i] = trig[i] ? tv > Tuning.C.Vr.GrabOff : tv >= Tuning.C.Vr.GrabOn;
            p.HandTracked[i] = hand.Tracked;
        }
        p.SetPose(head, hands[0], hands[1], delta);
        p.SetButtons(active && Rig.Hands[0].Closed, active && Rig.Hands[1].Closed, active && trig[0], active && trig[1]);
        RightTrigger = trig[1];
        for (int i = 0; i < 2; i++)
        {
            if (!release[i].pending) continue;
            var r = release[i];
            release[i].pending = false;
            if (active) p.Release((HandSide)i, r.v, r.spin);
        }
        var hl = Rig.Camera.Transform;
        CalibrationHook?.Invoke(p, trig[0] && trig[1], hl.Origin, -hl.Basis.Z);
    }

    Player? localPlayer;

    void OnDecorNear(Player p, int hand)
    {
        if (p == localPlayer && hand >= 0 && hand < 2) Rig.Hands[hand].GlowNear(0.3f);
    }

    /// <summary>Débranche les événements (fin de partie).</summary>
    public void Dispose() => GameEvents.DecorHandNear -= OnDecorNear;
}
