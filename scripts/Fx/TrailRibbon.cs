using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Traînée en ruban maillé reconstruit sur le CPU à chaque image (au plus <see cref="MaxPoints"/> points, une seule surface) :
/// plus longue et plus large selon le palier, cœur chaud blanc dès le palier 2. Le ruban est tourné vers la caméra.
/// Posé en « TopLevel » : il vit dans le repère du monde, la balle ne le traîne pas avec elle.
/// </summary>
public partial class TrailRibbon : MeshInstance3D
{
    public const int MaxPoints = 28;
    struct Pt { public Vector3 P; public double T; }

    readonly List<Pt> pts = new();
    readonly ImmediateMesh mesh = new();
    StandardMaterial3D mat = null!;

    /// <summary>Durée de vie d'un point (s) : c'est la longueur de la traînée.</summary>
    public float Lifetime = 0.2f;
    public float Width = 0.07f;
    public Color Color = Colors.White;
    /// <summary>0..1 : part de cœur blanc au centre du ruban.</summary>
    public float Heat;
    /// <summary>Gelé (arrêt sur image) : plus de nouveau point, plus de vieillissement.</summary>
    public bool Frozen;
    double frozenAt;

    public int PointCount => pts.Count;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        Mesh = mesh;
        CastShadow = ShadowCastingSetting.Off;
        mat = FxKit.Additive(Colors.White);
        ExtraCullMargin = 50f;
    }

    /// <summary>Ajoute la position courante de la tête de traînée (ignorée si trop proche du dernier point).</summary>
    public void Push(Vector3 p)
    {
        if (Frozen) return;
        if (pts.Count > 0 && pts[^1].P.DistanceSquaredTo(p) < 0.0009f) return;
        pts.Add(new Pt { P = p, T = GameClock.Now });
        if (pts.Count > MaxPoints) pts.RemoveAt(0);
    }

    public void Clear() { pts.Clear(); mesh.ClearSurfaces(); }

    public void Freeze(bool f)
    {
        if (f == Frozen) return;
        Frozen = f;
        if (f) frozenAt = GameClock.Now;
        else
        {
            double shift = GameClock.Now - frozenAt;   // les points ne vieillissent pas pendant l'arrêt
            for (int i = 0; i < pts.Count; i++) pts[i] = new Pt { P = pts[i].P, T = pts[i].T + shift };
        }
    }

    public override void _Process(double delta)
    {
        mesh.ClearSurfaces();
        double now = Frozen ? frozenAt : GameClock.Now;
        while (pts.Count > 0 && now - pts[0].T > Lifetime) pts.RemoveAt(0);
        if (pts.Count < 2) return;
        var cam = GetViewport().GetCamera3D();
        Vector3 eye = cam != null ? cam.GlobalPosition : new Vector3(0, 1.7f, 0);

        int n = pts.Count;
        var side = new Vector3[n];
        var k = new float[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = pts[Mathf.Min(i + 1, n - 1)].P - pts[Mathf.Max(i - 1, 0)].P;
            Vector3 toEye = eye - pts[i].P;
            Vector3 s = dir.Cross(toEye);
            side[i] = s.LengthSquared() < 1e-8f ? Vector3.Up : s.Normalized();
            k[i] = Mathf.Clamp(1f - (float)((now - pts[i].T) / Lifetime), 0f, 1f);
        }

        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, mat);
        Color edge = new Color(Color.R, Color.G, Color.B, 0f);
        for (int i = 0; i < n - 1; i++)
        {
            float w0 = Width * 0.5f * (0.25f + 0.75f * k[i]), w1 = Width * 0.5f * (0.25f + 0.75f * k[i + 1]);
            Color c0 = Colors.White.Lerp(Color, 1f - Heat * k[i]); c0.A = k[i] * k[i] * 0.95f;
            Color c1 = Colors.White.Lerp(Color, 1f - Heat * k[i + 1]); c1.A = k[i + 1] * k[i + 1] * 0.95f;
            Color e0 = new Color(Color.R, Color.G, Color.B, 0f), e1 = e0;
            Vector3 a = pts[i].P, b = pts[i + 1].P;
            Quad(a - side[i] * w0, e0, a, c0, b, c1, b - side[i + 1] * w1, e1);
            Quad(a, c0, a + side[i] * w0, e0, b + side[i + 1] * w1, e1, b, c1);
        }
        mesh.SurfaceEnd();
    }

    void Quad(Vector3 p0, Color c0, Vector3 p1, Color c1, Vector3 p2, Color c2, Vector3 p3, Color c3)
    {
        V(p0, c0); V(p1, c1); V(p2, c2);
        V(p0, c0); V(p2, c2); V(p3, c3);
    }

    void V(Vector3 p, Color c) { mesh.SurfaceSetColor(c); mesh.SurfaceAddVertex(p); }
}
