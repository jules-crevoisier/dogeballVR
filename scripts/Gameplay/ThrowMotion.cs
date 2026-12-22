using Godot;

namespace EvaArene;

/// <summary>
/// Lancer des pilotes sans suivi physique. La VR fournit directement ses deux poses.
/// Les deux mains parcourent la même chronologie. La paume passe au-dessus de
/// l'épaule, le bras opposé rentre, le poignet se rabat et traverse le buste.
/// </summary>
internal static class ThrowMotion
{
    internal const float DrawTime = .214f;
    internal const float FollowTime = .345f;
    internal const float ReleasePart = .7f;

    internal readonly record struct Pose(Transform3D Throwing, Transform3D Balance);

    // Les points sont exprimés relativement aux yeux, en mètres, pour une main droite.
    // On réfléchit la pose entière (y compris pronation et direction du pouce).
    static Vector3 Arc(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float k)
    {
        float t = 1 - k;
        return t*t*t*a + 3*t*t*k*b + 3*t*k*k*c + k*k*k*d;
    }

    internal static Pose Sample(Vector3 eyes, Basis yaw, float pitch, HandSide side,
                                float draw, float stroke, float recovery, bool pass = false, float height = 1.7f)
    {
        float s = side == HandSide.Right ? 1f : -1f;
        float reach = Mathf.Clamp(height / 1.7f, .73f, 1.23f);
        float tilt = Mathf.Clamp(pitch,-.62f,.62f);
        Transform3D At(Vector3 v, float elevation, float lateral, float roll)
        {
            var b = yaw * new Basis(Vector3.Up,s*lateral) * new Basis(Vector3.Right,elevation) *
                new Basis(Vector3.Back,s*roll);
            return new Transform3D(b,eyes + yaw * new Vector3(s*v.X,v.Y,v.Z)*reach);
        }
        float w = Mathf.SmoothStep(0,1,draw);
        float k = Mathf.Clamp(stroke,0,1);
        float t = k*(.46f+.54f*k);
        float f = Mathf.Clamp(recovery,0,1);
        float through = Mathf.Min(1, f/.52f);
        through = 1 - (1-through)*(1-through);
        float back = Mathf.SmoothStep(.49f,1,f);
        float plant = Mathf.SmoothStep(.03f,1,k);
        // Les passes restent à hauteur d'épaule avec une ouverture plus courte.
        var rest = new Vector3(.261f,-.245f,-.414f);
        var drawn = pass ? new Vector3(.327f,-.175f,.175f) : new Vector3(.363f,-.044f,.325f);
        var cock = Arc(rest,new Vector3(.38f,-.34f,-.21f),new Vector3(.465f,-.18f,.18f),drawn,w);
        var contact = new Basis(Vector3.Right,tilt) * new Vector3(pass?.153f:.213f,pass?-.186f:-.055f,-.522f);
        var lead = cock + new Vector3(.028f,pass?.09f:.252f,-.10f)*w;
        var crest = contact.Lerp(new Vector3(.33f,pass?-.123f:.232f,-.245f),w);
        crest.Y += tilt * .215f;
        var toss = Arc(cock,lead,crest,contact,t);
        var low = pass ? new Vector3(.024f,-.386f,-.403f) : new Vector3(-.157f,-.492f,-.316f);
        var carry = Arc(contact,new Vector3(.152f,contact.Y-.14f,-.594f),
                        new Vector3(-.043f,-.435f,-.473f),low,through);
        if (f > 0) toss = Arc(carry,low+Vector3.Down*.068f,new Vector3(.105f,-.565f,-.252f),
                              new Vector3(.25f,-.55f,-.30f),back);
        var guard = new Vector3(-.25f,-.55f,-.30f);
        var point = guard.Lerp(new Vector3(-.15f,-.198f,-.537f),w);
        var tuck = new Vector3(-.292f,-.365f,-.11f);
        var free = Arc(point,point+new Vector3(-.09f,0,.03f),tuck+Vector3.Forward*.04f,tuck,plant);
        free = free.Lerp(guard,Mathf.SmoothStep(.02f,.95f,f));

        // Le coude mène. Les doigts gardent l'orientation d'armé jusqu'à la
        // dernière partie du geste, puis accompagnent la trajectoire.
        float snap = Mathf.SmoothStep(.48f,1f,k);
        float theta = Mathf.Lerp(w*(pass?.43f:1.04f) + .25f*w*Mathf.Sin(k*Mathf.Pi),tilt-.086f,snap);
        theta = Mathf.Lerp(Mathf.Lerp(theta,-.88f,through),-.47f,back);
        float across = Mathf.Lerp(Mathf.Lerp(-.19f*w,.085f,snap),.64f,through)*(1-back);
        float roll = Mathf.Lerp(Mathf.Lerp(.48f*w,-.24f,snap),-.36f,through)*(1-back);
        return new Pose(At(toss,theta,across,roll),At(free,-.41f+.43f*w*(1-plant)*(1-f),-.35f*plant*(1-f),.25f));
    }
}
