using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Vibrations du joueur local. <see cref="Sink"/> (main −1 = les deux, amplitude 0..1, secondes) est branché sur les manettes
/// par <see cref="Bind"/> ; les tests y branchent un enregistreur. Amplitudes et durées : réglage de ressenti (présentation),
/// multiplié par Tuning.C.Vr.HapticScale.
/// </summary>
public static class Haptics
{
    public static Action<int, float, float>? Sink;
    static Player? local;
    static VrRig? rig;

    public static void Bind(Player player, VrRig? vrRig)
    {
        Unbind();
        local = player; rig = vrRig;
        if (vrRig != null) Sink = PulseController;
        GameEvents.LockChanged += OnLock;
        GameEvents.LockBlocked += OnBlocked;
        GameEvents.ChargeTier += OnTier;
        GameEvents.Overheat += OnOverheat;
        GameEvents.Caught += OnCaught;
        GameEvents.Disarmed += OnDisarmed;
        GameEvents.Stunned += OnStunned;
        GameEvents.Hit += OnHit;
        GameEvents.BoundaryWarning += OnBoundary;
        GameEvents.DecorHandNear += OnDecor;
        GameEvents.LiftMoved += OnLift;
    }

    public static void Unbind()
    {
        GameEvents.LockChanged -= OnLock;
        GameEvents.LockBlocked -= OnBlocked;
        GameEvents.ChargeTier -= OnTier;
        GameEvents.Overheat -= OnOverheat;
        GameEvents.Caught -= OnCaught;
        GameEvents.Disarmed -= OnDisarmed;
        GameEvents.Stunned -= OnStunned;
        GameEvents.Hit -= OnHit;
        GameEvents.BoundaryWarning -= OnBoundary;
        GameEvents.DecorHandNear -= OnDecor;
        GameEvents.LiftMoved -= OnLift;
        local = null; rig = null;
    }

    static void Pulse(int hand, float amp, float sec) => Sink?.Invoke(hand, Mathf.Clamp(amp * Tuning.C.Vr.HapticScale, 0f, 1f), sec);

    static void PulseController(int hand, float amp, float sec)
    {
        if (rig == null) return;
        for (int i = 0; i < 2; i++)
            if (hand < 0 || hand == i) rig.Controllers[i].TriggerHapticPulse("haptic", 0f, amp, sec, 0f);
    }

    static void OnLock(Player p, Player? t) { if (p == local && t != null) Pulse(-1, 0.25f, 0.04f); }
    static void OnBlocked(Player p, bool b) { if (p == local && b) Pulse(-1, 0.15f, 0.05f); }
    static void OnTier(Player p, int tier) { if (p == local && tier > 0) Pulse((int)p.HeldHand, tier == 1 ? .35f : .76f, tier == 1 ? .045f : .095f); }
    static void OnOverheat(Player p) { if (p == local) Pulse(-1, 0.9f, 0.25f); }
    static void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { if (p == local) Pulse((int)b.HolderHand, perfect ? .74f : .5f, .045f); }
    static void OnDisarmed(Player p) { if (p == local) Pulse(-1, 0.7f, 0.2f); }
    static void OnStunned(Player p, float s) { if (p == local) Pulse(-1, 0.8f, Mathf.Clamp(s * 0.2f, 0.2f, 0.6f)); }
    static void OnHit(Player v, Player? by, Ball b, Vector3 at) { if (v == local) Pulse(-1, 1f, 0.3f); }
    static void OnBoundary(Player p, int level)
    {
        if (p != local || level <= 0) return;
        if (level >= 2) Pulse(-1, 0.9f, 0.25f); else Pulse(-1, 0.3f, 0.1f);
    }
    static void OnDecor(Player p, int hand) { if (p == local) Pulse(hand, 0.35f, 0.05f); }
    static void OnLift(string id, bool up) { if (local != null && local.ArrivedViaLift == id) Pulse(-1, 0.25f, 0.4f); }
}
