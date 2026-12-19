using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Recalage free-roam (GDD § 1) : au démarrage et pendant les pauses, l'humain se tient sur sa marque scotchée au sol, face au mur indiqué,
/// et tient les 2 gâchettes 2 s : <see cref="PlayArea.Calibrate"/> aligne alors sa position et son orientation sur la carte.
/// Le lot VR appelle <see cref="TryCalibrate"/> à chaque image avec le casque en repère LOCAL (Stage) ; la méthode tient le décompte.
/// Pas de borne de distance au premier recalage (la marque scotchée n'a pas de position connue dans le repère local) ;
/// la dérive entre manches (0,5 m / 5°) est donc corrigée sans limite : le joueur est de toute façon sur sa marque.
/// </summary>
public static class Calibration
{
    sealed class Hold { public double Since = -1; public Vector3 StartHead; public bool Latched; }
    static readonly Dictionary<Player, Hold> holds = new();

    /// <summary>Phases où l'on peut se recaler : avant le match, entre les manches (pauses), fin de match. Jamais en plein jeu.</summary>
    public static bool Allowed
    {
        get
        {
            if (Main.Salon) return false;                                // mode salon : la carte bouge au joystick, pas de recalage
            var md = MatchDirector.Current;
            if (md == null) return true;
            return md.Phase is MatchPhase.Boot or MatchPhase.Tutorial or MatchPhase.WaitingMarks or MatchPhase.RoundEnd or MatchPhase.Pause or MatchPhase.MatchEnd;
        }
    }

    /// <summary>Mur « de face » dans le repère carte (défaut +X, comme <see cref="PlayArea.Default"/>).</summary>
    public static Vector3 FacingMap => new Vector3(Tuning.C.Map.CalibFacingX, 0, Tuning.C.Map.CalibFacingZ).Normalized();

    /// <summary>La marque de départ du joueur (repère carte).</summary>
    public static Vector3 MarkOf(Player p)
    {
        var a = Arena.Current;
        if (a != null) { var m = a.StartMark(p.Team, p.Slot); if (m != Vector3.Zero) return m; }
        return p.Team == Team.Orange ? new Vector3(-5.9f, 0, p.Slot == 0 ? -2.2f : 2.2f) : new Vector3(5.9f, 0, p.Slot == 0 ? 2.2f : -2.2f);
    }

    /// <summary>Progression 0..1 du maintien des deux gâchettes.</summary>
    public static float Progress(Player p)
    {
        if (!holds.TryGetValue(p, out var h) || h.Since < 0) return 0f;
        return Mathf.Clamp((float)((GameClock.Now - h.Since) / Tuning.C.Map.CalibHold), 0f, 1f);
    }

    /// <summary>
    /// À appeler chaque image. <paramref name="headLocal"/> : casque en repère local ; <paramref name="facingLocal"/> : direction du regard (horizontale ou non).
    /// Vrai à l'image où le recalage aboutit. Le décompte repart de zéro si une gâchette est lâchée, si la tête bouge de plus de 0,3 m ou si le regard est vertical.
    /// </summary>
    public static bool TryCalibrate(Player p, bool bothTriggers, Vector3 headLocal, Vector3 facingLocal)
    {
        if (!holds.TryGetValue(p, out var h)) holds[p] = h = new Hold();
        var flatFace = new Vector3(facingLocal.X, 0, facingLocal.Z);
        if (!bothTriggers) { h.Since = -1; h.Latched = false; return false; }
        if (!Allowed || h.Latched || flatFace.LengthSquared() < 1e-4f) { h.Since = -1; return false; }

        double now = GameClock.Now;
        if (h.Since < 0 || (new Vector3(headLocal.X, 0, headLocal.Z) - new Vector3(h.StartHead.X, 0, h.StartHead.Z)).Length() > Tuning.C.Map.CalibHeadMove)
        {
            h.Since = now; h.StartHead = headLocal;
            return false;
        }
        if (now - h.Since + 1e-6 < Tuning.C.Map.CalibHold) return false;

        PlayArea.Calibrate(headLocal, flatFace.Normalized(), MarkOf(p), FacingMap);
        h.Since = -1; h.Latched = true;      // il faut relâcher les gâchettes avant un nouveau recalage
        ArenaEvents.RaiseCalibrated(p);
        return true;
    }

    /// <summary>Oublie les décomptes (tests, nouvelle partie).</summary>
    public static void Reset() => holds.Clear();
}
