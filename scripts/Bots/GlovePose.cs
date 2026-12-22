using Godot;

namespace EvaArene;

/// <summary>
/// Les trajectoires restent sous le contrôle de Ball et de VrHand. Le gant s'adapte à
/// la sphère, y compris si la taille du squelette diffère de celle du joueur mesuré.
/// Toutes les positions de travail sont dans le repère du poignet, en mètres.
/// </summary>
internal sealed class GlovePose
{
    static readonly string[] Names = { "index", "middle", "ring", "pinky", "thumb" };
    static readonly float[] TipLengths = { .020f, .020f, .019f, .017f, .024f };
    static readonly float[] Widths = { .0107f, .0111f, .0106f, .00935f, .0131f };
    readonly Skeleton3D rig;
    readonly int sign;
    readonly int[] joint = new int[15];
    readonly Transform3D[] rest = new Transform3D[15];
    readonly Quaternion[] relaxed = new Quaternion[15], cup = new Quaternion[15], closed = new Quaternion[15];
    readonly float[] lengths = new float[15];
    float lastRadius, lastHold = -1, lastCurl = -1, lastTrigger = -1;

    public int Wrist { get; }
    public static Vector3 Centre(int side, float radius) => new(-side * (radius + .020f), .077f, .001f);
    public static Basis InHand(int sign) =>
        new Basis(Vector3.Back, -sign * .38f) * new Basis(Vector3.Up, sign * .44f);

    // La paume OpenXR a -Z vers l'index tendu, X en travers de la paume
    // et Y vers le pouce. Le gant Blender est en +Y vers les doigts, +Z
    // vers le pouce. InHand est réservé aux bots, sans manette physique.
    internal static readonly Basis PalmToBone = new(Vector3.Right,Vector3.Forward,Vector3.Up);

    internal static Transform3D TrackedWrist(Transform3D contact, int sign)
    {
        var basis = contact.Basis * PalmToBone;
        var centre = contact.Origin - contact.Basis.Z * Tuning.C.Throw.HoldForward;
        return new Transform3D(basis, centre - basis * Centre(sign,Tuning.C.Throw.BallRadius));
    }

    public GlovePose(Skeleton3D skeleton, int side)
    {
        rig = skeleton;
        sign = side;
        string suffix = side < 0 ? "_l" : "_r";
        Wrist = rig.FindBone("hand" + suffix);
        var inv = rig.GetBoneGlobalRest(Wrist).AffineInverse();
        for (int i = 0; i < 15; i++)
        {
            int id = rig.FindBone(Names[i / 3] + "_" + (i % 3 + 1) + suffix);
            joint[i] = id;
            rest[i] = inv * rig.GetBoneGlobalRest(id);
            relaxed[i] = rig.GetBoneRest(id).Basis.GetRotationQuaternion();
            if (i % 3 != 0) lengths[i-1] = rest[i].Origin.DistanceTo(rest[i-1].Origin);
            if (i % 3 == 2) lengths[i] = TipLengths[i / 3];
        }
        Solve(.09f, false, closed);
    }

    // Sur une section circulaire, l'angle entre deux points de contact
    // est fixé par la longueur de la phalange. Le pouce s'oppose dans le plan XZ.
    Vector3 Wrap(Vector3 p, int i, Vector3 centre, float radius)
    {
        bool thumb = i >= 12;
        float len = lengths[i];
        var dp = p - centre;
        float axial = thumb ? dp.Y : dp.Z;
        float delta = thumb ? (.040f + .007f * (i % 3) - p.Y) : (i / 3 - 1.4f) * len * .092f;
        float next = axial + delta;
        float tip = radius + Widths[i / 3] * (i % 3 == 2 ? .77f : .985f);
        float x = sign * dp.X, y = thumb ? dp.Z : dp.Y;
        float a = Mathf.Sqrt(x*x + y*y);
        float b = Mathf.Sqrt(Mathf.Max(.0001f, tip*tip - next*next));
        float cosine = (a*a + b*b - len*len + delta*delta) / (2*a*b);
        float angle = Mathf.Atan2(y, x) + Mathf.Acos(Mathf.Clamp(cosine, -1, 1));
        x = sign * b * Mathf.Cos(angle);
        y = b * Mathf.Sin(angle);
        var aim = centre + (thumb ? new Vector3(x,next,y) : new Vector3(x,y,next)) - p;
        return aim.LengthSquared() < 1e-10f ? rest[i].Basis.Y : aim.Normalized();
    }

    void Solve(float radius, bool holding, Quaternion[] result)
    {
        Vector3 centre = Centre(sign, radius);
        for (int digit = 0; digit < 5; digit++)
        {
            var parent = Basis.Identity;
            var point = rest[3 * digit].Origin;
            for (int link = 0; link < 3; link++)
            {
                int i = digit * 3 + link;
                var neutral = rest[i].Basis.Orthonormalized();
                Vector3 aim;
                if (holding) aim = Wrap(point, i, centre, radius);
                else if (digit == 4)
                {
                    aim = link switch
                    {
                        0 => new Vector3(-sign*.70f, .52f, .48f),
                        1 => new Vector3(-sign*.44f, .78f, -.44f),
                        _ => new Vector3(-sign*.1f, .59f, -.80f)
                    };
                    aim = aim.Normalized();
                }
                else
                {
                    float flex = (link == 0 ? .863f : link == 1 ? 2.19f : 3.14f) + .057f * digit;
                    aim = new Vector3(-sign*Mathf.Sin(flex), Mathf.Cos(flex), 0);
                }
                var rotation = new Basis(new Quaternion(neutral.Y, aim)) * neutral;
                result[i] = (parent.Inverse() * rotation).GetRotationQuaternion().Normalized();
                parent = rotation;
                point += aim * lengths[i];
            }
        }
    }

    // Aucun parcours de scène, allocation de tableau ou recherche par nom à chaque image.
    public void Apply(float hold, float radius, float curl = 0, float trigger = 0)
    {
        bool resized = Mathf.Abs(lastRadius - radius) > .00025f;
        if (!resized && Mathf.Abs(lastHold-hold)<.001f && Mathf.Abs(lastCurl-curl)<.001f &&
            Mathf.Abs(lastTrigger-trigger)<.001f) return;
        if (resized)
        {
            lastRadius = radius;
            Solve(radius, true, cup);
        }
        lastHold = hold;
        lastCurl = curl;
        lastTrigger = trigger;
        for (int i = 0; i < 15; i++)
        {
            float squeeze = i < 3 ? trigger : i > 11 ? .6f * curl + .4f * trigger : curl;
            var free = relaxed[i].Slerp(closed[i], Mathf.Clamp(squeeze,0,1));
            rig.SetBonePoseRotation(joint[i], free.Slerp(cup[i],Mathf.Clamp(hold,0,1)).Normalized());
        }
    }
}
