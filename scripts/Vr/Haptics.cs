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
    static readonly double[] impactUntil=new double[2];
    static double quietUntil, nextTier;
    static SceneTree? echoTree;
    static Ball? perfectBall;
    static int echoHand;
    static double echoAt;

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
        GameEvents.Parried += OnParry;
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
        GameEvents.Parried -= OnParry;
        GameEvents.Disarmed -= OnDisarmed;
        GameEvents.Stunned -= OnStunned;
        GameEvents.Hit -= OnHit;
        GameEvents.BoundaryWarning -= OnBoundary;
        GameEvents.DecorHandNear -= OnDecor;
        GameEvents.LiftMoved -= OnLift;
        ClearEcho();
        impactUntil[0]=impactUntil[1]=quietUntil=nextTier=0;
        if (Sink==PulseController) Sink=null;
        local = null; rig = null;
    }

    static void Pulse(int hand, float amp, float sec) => Sink?.Invoke(hand, Mathf.Clamp(amp * Tuning.C.Vr.HapticScale, 0f, 1f), sec);

    static void PulseController(int hand, float amp, float sec)
    {
        if (rig == null) return;
        for (int i = 0; i < 2; i++)
            if (hand < 0 || hand == i) rig.Controllers[i].TriggerHapticPulse("haptic", 0f, amp, sec, 0f);
    }

    static void OnLock(Player p, Player? t) { if (p == local && t != null && GameClock.Now>=quietUntil) Pulse(-1, 0.25f, 0.04f); }
    static void OnBlocked(Player p, bool b) { if (p == local && b && GameClock.Now>=quietUntil) Pulse(-1, 0.15f, 0.05f); }

    // Impulsions brèves et croissantes sur la seule main qui charge.
    // Les événements de RoomClient passent par les mêmes filtres qu'en autonome.
    static void OnTier(Player p,int tier)
    {
        if (p!=local || tier<=0 || p.HeldBall==null || !p.HandTracked[(int)p.HeldHand]) return;
        double now=GameClock.Now;
        if (now<quietUntil || now<nextTier) return;
        nextTier=now+.16;
        quietUntil=now+.045;
        Pulse((int)p.HeldHand,tier==1 ? .24f : .44f,tier==1 ? .023f : .038f);
    }

    static void OnOverheat(Player p)
    {
        if (p!=local) return;
        quietUntil=GameClock.Now+.25;
        Pulse(-1,.9f,.25f);
    }

    static bool Contact(Player p,int hand,float span)
    {
        double now=GameClock.Now;
        if (!p.HandTracked[hand] || now<impactUntil[hand]) return false;
        impactUntil[hand]=now+span;
        quietUntil=Math.Max(quietUntil,impactUntil[hand]);
        if (echoHand==hand) ClearEcho();
        return true;
    }

    static void OnParry(Player p,Ball b)
    {
        if (p!=local) return;
        // Le signal de parade réseau ne contient pas la main. Prendre la main
        // libre suivie la plus proche de la déviation, jamais la main porteuse.
        bool Free(int h)=>p.HandTracked[h] && (p.HeldBall==null || (int)p.HeldHand!=h)
            && (h!=0 || p.ActiveItem!=ItemKind.Shield);
        bool left=Free(0), right=Free(1);
        if (!left && !right) return;
        int hand=left && (!right || b.GlobalPosition.DistanceSquaredTo(p.Hands[0].Origin) <
            b.GlobalPosition.DistanceSquaredTo(p.Hands[1].Origin)) ? 0 : 1;
        if (Contact(p,hand,.125f)) Pulse(hand,.85f,.112f);
    }

    static void OnCaught(Player p,Player? from,Ball b,bool perfect,bool pass)
    {
        if (p!=local) return;
        int hand=(int)b.HolderHand;
        if (!Contact(p,hand,perfect && !pass ? .16f : .085f)) return;
        if (pass) { Pulse(hand,.31f,.038f); return; }
        if (!perfect) { Pulse(hand,.5f,.055f); return; }
        Pulse(hand,.8f,.046f);
        // Une seule seconde frappe, sans créer de minuteur ni de tâche.
        // Hors de ces quelques images aucun traitement n'est abonné.
        ClearEcho();
        echoAt=GameClock.Now+.105;
        echoHand=hand;
        perfectBall=b;
        echoTree=p.GetTree();
        echoTree.PhysicsFrame+=Echo;
    }

    static void Echo()
    {
        double now=GameClock.Now;
        if (echoTree==null || echoTree.Paused || local==null || !GodotObject.IsInstanceValid(local) ||
            local.HeldBall!=perfectBall || (int)local.HeldHand!=echoHand || !local.HandTracked[echoHand])
        { ClearEcho(); return; }
        if (now<echoAt) return;
        ClearEcho();
        if (now-echoAt<.07) Pulse(echoHand,.49f,.042f);
    }

    static void ClearEcho()
    {
        if (echoTree!=null && GodotObject.IsInstanceValid(echoTree)) echoTree.PhysicsFrame-=Echo;
        echoTree=null;
        perfectBall=null;
    }

    static void OnDisarmed(Player p) { if (p == local) Pulse(-1, 0.7f, 0.2f); }
    static void OnStunned(Player p, float s) { if (p == local) Pulse(-1, 0.8f, Mathf.Clamp(s * 0.2f, 0.2f, 0.6f)); }
    static void OnHit(Player v, Player? by, Ball b, Vector3 at)
    {
        if (v==local) { Pulse(-1,1f,.3f); return; }
        if (local==null || by!=local || v.Team==local.Team || GameClock.Now<quietUntil) return;
        // HolderHand reste sur la balle après le lâcher, même sur les répliques réseau.
        // Ne pas interrompre une réception ou la charge d'une autre balle.
        int hand=(int)b.HolderHand;
        if (hand is <0 or >1 || !local.HandTracked[hand] || GameClock.Now<impactUntil[hand] ||
            local.HeldBall!=null && (int)local.HeldHand==hand) return;
        bool ko=v.Hearts<=0;
        Pulse(hand,ko ? .61f : .34f,ko ? .071f : .035f);
    }
    static void OnBoundary(Player p, int level)
    {
        if (p != local || level <= 0) return;
        if (level >= 2) Pulse(-1, 0.9f, 0.25f); else Pulse(-1, 0.3f, 0.1f);
    }
    static void OnDecor(Player p, int hand) { if (p == local) Pulse(hand, 0.35f, 0.05f); }
    static void OnLift(string id, bool up) { if (local != null && local.ArrivedViaLift == id) Pulse(-1, 0.25f, 0.4f); }
}
