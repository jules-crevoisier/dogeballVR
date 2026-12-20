using Godot;

namespace EvaArene;

/// <summary>
/// Passage du repère local du casque (espace Stage OpenXR, celui du quart réel) au repère CARTE (F1).
/// Free-roam EVA : le joueur se tient sur sa marque de départ scotchée au sol, face au mur « nord » indiqué, et tient
/// les 2 gâchettes 2 s : <see cref="Calibrate"/> aligne sa position sur la marque de la carte. Les 4 quarts ont la même orientation.
/// Mode salon : <see cref="Translate"/> déplace la carte sous le joueur (joystick).
/// Le lot VR place son XROrigin3D à LocalToMap (+ hauteur du sol virtuel FloorY) ; le lot arène/sécurité peut enrichir ce fichier.
/// </summary>
public static class PlayArea
{
    /// <summary>Local (Stage) → carte. Par défaut : le centre du Stage sur la marque orange A1, regard vers l'est (+X carte).</summary>
    public static Transform3D LocalToMap = Default();

    /// <summary>Lacet du « nord » réel dans le repère local au calibrage (pour le dessin du quart et l'alerte de bord).</summary>
    public static float CalibratedYaw;

    /// <summary>Vrai une fois qu'un recalage a eu lieu (ajout du lot arène).</summary>
    public static bool Calibrated;

    /// <summary>Remet le remap par défaut (tests, nouvelle partie). Ajout du lot arène.</summary>
    public static void Reset() { LocalToMap = Default(); CalibratedYaw = 0f; Calibrated = false; }

    public static Transform3D Default(Vector3? mark = null)
    {
        // local −Z (devant au démarrage) → +X carte : rotation de −90° autour de Y.
        var basis = new Basis(Vector3.Up, -Mathf.Pi / 2f);
        return new Transform3D(basis, mark ?? new Vector3(-5.9f, 0f, -2.2f));
    }

    /// <summary>
    /// Recalage : <paramref name="headLocal"/> (position locale du casque, y ignoré) doit tomber sur <paramref name="markMap"/>,
    /// et la direction locale <paramref name="facingLocal"/> (regard horizontal) sur <paramref name="facingMap"/>.
    /// </summary>
    public static void Calibrate(Vector3 headLocal, Vector3 facingLocal, Vector3 markMap, Vector3 facingMap)
    {
        float yLocal = Mathf.Atan2(-facingLocal.X, -facingLocal.Z);
        float yMap = Mathf.Atan2(-facingMap.X, -facingMap.Z);
        var basis = new Basis(Vector3.Up, yMap - yLocal);
        var flat = new Vector3(headLocal.X, 0, headLocal.Z);
        LocalToMap = new Transform3D(basis, new Vector3(markMap.X, 0, markMap.Z) - basis * flat);
        CalibratedYaw = yLocal;
        Calibrated = true;
    }

    /// <summary>Mode salon : déplace le joueur de <paramref name="mapDelta"/> sur la carte (horizontal).</summary>
    public static void Translate(Vector3 mapDelta) => LocalToMap.Origin += new Vector3(mapDelta.X, 0, mapDelta.Z);

    public static Vector3 ToMap(Vector3 local) => LocalToMap * local;
    public static Vector3 ToLocal(Vector3 map) => LocalToMap.AffineInverse() * map;
}
