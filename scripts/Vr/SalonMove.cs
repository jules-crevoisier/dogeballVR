using Godot;

namespace EvaArene;

/// <summary>
/// Mode salon (Main.Salon) : joystick gauche = déplacement lissé relatif au regard (PlayArea.Translate), borné au quart de carte ;
/// joystick droit = rotation continue ou par crans autour de la tête (PlayArea.LocalToMap tourne, la tête reste au même point carte).
/// Expose l'intensité de la vignette de confort (0..1). L'appelant fournit les vecteurs de joystick et la pose de la tête.
/// </summary>
public sealed class SalonMove
{
    Vector3 _vel;
    bool _snapArmed = true;
    float _pulse;

    /// <summary>Vitesse lissée courante (carte, m/s).</summary>
    public Vector3 Velocity => _vel;
    /// <summary>Vignette de confort 0..1 : monte avec la vitesse, pulse à chaque cran.</summary>
    public float Vignette { get; private set; }

    /// <summary>
    /// Un pas. <paramref name="move"/> : X droite, Y avant (−1..1) ; <paramref name="turn"/> : joystick droit X (+ = droite) ;
    /// <paramref name="headMap"/> et <paramref name="gazeMap"/> : tête et regard du joueur en repère carte.
    /// </summary>
    public void Step(double delta, Vector2 move, float turn, Vector3 headMap, Vector3 gazeMap, float degreesPerSecond = 0)
    {
        var c = Tuning.C.Salon;
        float dt = (float)delta;

        // Crans : déclenchés au franchissement du seuil, ré-armés au retour vers le centre.
        if (degreesPerSecond > 0)
        {
            float axis = Mathf.Clamp((Mathf.Abs(turn) - c.StickDead) / (1 - c.StickDead), 0, 1);
            if (axis > 0)
            {
                SnapTurn(-Mathf.Sign(turn) * axis * degreesPerSecond * dt, headMap);
                _pulse = axis * 0.55f;
            }
        }
        else if (_snapArmed && Mathf.Abs(turn) >= c.SnapThreshold)
        {
            SnapTurn(turn > 0 ? -c.SnapDegrees : c.SnapDegrees, headMap);
            _snapArmed = false; _pulse = 1f;
        }
        else if (!_snapArmed && Mathf.Abs(turn) <= c.SnapRelease) _snapArmed = true;

        // Déplacement lissé, relatif au regard horizontal (regard rotatif : recalculé après le cran).
        if (move.Length() < c.StickDead) move = Vector2.Zero;
        else if (move.LengthSquared() > 1f) move = move.Normalized();
        var fwd = new Vector3(gazeMap.X, 0, gazeMap.Z);
        fwd = fwd.LengthSquared() < 1e-6f ? Vector3.Forward : fwd.Normalized();
        var right = new Vector3(-fwd.Z, 0, fwd.X);
        var target = (fwd * move.Y + right * move.X) * c.MaxSpeed;
        _vel = _vel.Lerp(target, 1f - Mathf.Exp(-c.Smoothing * dt));
        if (_vel.Length() > c.MaxSpeed) _vel = _vel.Normalized() * c.MaxSpeed;

        // Bornes : on borne la position résultante de la tête, pas le déplacement brut.
        var d = _vel * dt;
        float nx = Mathf.Clamp(headMap.X + d.X, -c.BoundX, c.BoundX);
        float nz = Mathf.Clamp(headMap.Z + d.Z, -c.BoundZ, c.BoundZ);
        var applied = new Vector3(nx - headMap.X, 0, nz - headMap.Z);
        if (applied.LengthSquared() > 0) PlayArea.Translate(applied);

        _pulse = Mathf.Max(0f, _pulse - dt / Mathf.Max(c.SnapPulse, 1e-3f));
        Vignette = Mathf.Clamp(_vel.Length() / c.MaxSpeed * c.VignetteMove + _pulse * c.VignetteSnap, 0f, 1f);
    }

    public void Stop()
    {
        _vel = Vector3.Zero;
        _pulse = Vignette = 0;
        _snapArmed = true;
    }

    /// <summary>Tourne la carte de <paramref name="degrees"/> autour de la tête (position carte conservée).</summary>
    public static void SnapTurn(float degrees, Vector3 headMap)
    {
        var p = new Vector3(headMap.X, 0, headMap.Z);
        var rot = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(degrees)), Vector3.Zero);
        var toOrigin = new Transform3D(Basis.Identity, -p);
        var back = new Transform3D(Basis.Identity, p);
        var pose = back * rot * toOrigin * PlayArea.LocalToMap;
        pose.Basis = pose.Basis.Orthonormalized();
        PlayArea.LocalToMap = pose;
    }
}
