using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Accumule des boîtes, disques et anneaux colorés (couleurs de sommets) dans UN seul maillage : les blocs de secours de la carte
/// tiennent ainsi en quelques appels de dessin (budget Quest 2 : 100 appels au plus pour toute la scène).
/// </summary>
public sealed class MeshBuilder
{
    readonly List<Vector3> verts = new();
    readonly List<Vector3> norms = new();
    readonly List<Color> cols = new();
    readonly List<int> idx = new();

    public int TriangleCount => idx.Count / 3;

    /// <summary>Boîte de taille <paramref name="size"/> centrée sur l'origine de <paramref name="xf"/>.</summary>
    public void Box(Transform3D xf, Vector3 size, Color c)
    {
        var h = size * 0.5f;
        // 6 faces : normale, axes u et v (dans le repère local de la boîte)
        Face(xf, Vector3.Right, Vector3.Back, Vector3.Up, h, c);
        Face(xf, Vector3.Left, Vector3.Forward, Vector3.Up, h, c);
        Face(xf, Vector3.Up, Vector3.Right, Vector3.Forward, h, c);
        Face(xf, Vector3.Down, Vector3.Right, Vector3.Back, h, c);
        Face(xf, Vector3.Back, Vector3.Left, Vector3.Up, h, c);
        Face(xf, Vector3.Forward, Vector3.Right, Vector3.Up, h, c);
    }

    /// <summary>Boîte alignée sur les axes, par son centre.</summary>
    public void Box(Vector3 center, Vector3 size, Color c) => Box(new Transform3D(Basis.Identity, center), size, c);

    /// <summary>Boîte alignée sur les axes, par ses coins min et max.</summary>
    public void BoxMinMax(Vector3 min, Vector3 max, Color c) => Box((min + max) * 0.5f, max - min, c);

    /// <summary>Boîte tournée de <paramref name="rotY"/> radians autour de Y.</summary>
    public void BoxY(Vector3 center, Vector3 size, float rotY, Color c) => Box(new Transform3D(new Basis(Vector3.Up, rotY), center), size, c);

    void Face(Transform3D xf, Vector3 n, Vector3 u, Vector3 v, Vector3 h, Color c)
    {
        var center = n * (Mathf.Abs(n.X) * h.X + Mathf.Abs(n.Y) * h.Y + Mathf.Abs(n.Z) * h.Z);
        var du = u * (Mathf.Abs(u.X) * h.X + Mathf.Abs(u.Y) * h.Y + Mathf.Abs(u.Z) * h.Z);
        var dv = v * (Mathf.Abs(v.X) * h.X + Mathf.Abs(v.Y) * h.Y + Mathf.Abs(v.Z) * h.Z);
        var wn = (xf.Basis * n).Normalized();
        int b = verts.Count;
        verts.Add(xf * (center - du - dv)); verts.Add(xf * (center + du - dv));
        verts.Add(xf * (center + du + dv)); verts.Add(xf * (center - du + dv));
        for (int i = 0; i < 4; i++) { norms.Add(wn); cols.Add(c); }
        // Sens trigonométrique vu de l'extérieur : le produit u×v doit pointer vers la normale.
        bool flip = u.Cross(v).Dot(n) < 0f;
        // Godot : face avant = sens horaire (le produit vectoriel pointe à l'opposé du spectateur).
        if (!flip) { idx.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
        else { idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 }); }
    }

    /// <summary>Anneau plat horizontal (rayon intérieur 0 = disque), à la hauteur <paramref name="y"/>, face vers le haut.</summary>
    public void Ring(Vector3 center, float rIn, float rOut, float y, Color c, int segments = 28)
    {
        int b = verts.Count;
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Tau * i / segments;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            verts.Add(new Vector3(center.X, y, center.Z) + d * rIn); norms.Add(Vector3.Up); cols.Add(c);
            verts.Add(new Vector3(center.X, y, center.Z) + d * rOut); norms.Add(Vector3.Up); cols.Add(c);
        }
        for (int i = 0; i < segments; i++)
        {
            int k = b + i * 2;
            // vu de dessus : sens horaire pour Godot
            idx.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 });
        }
    }

    /// <summary>Quadrilatère plat horizontal (4 coins dans l'ordre du contour), face vers le haut.</summary>
    public void FlatQuad(Vector3 a, Vector3 b2, Vector3 c2, Vector3 d, Color col)
    {
        int b = verts.Count;
        foreach (var v in new[] { a, b2, c2, d }) { verts.Add(v); norms.Add(Vector3.Up); cols.Add(col); }
        // On oriente automatiquement vers le haut.
        var n = (b2 - a).Cross(c2 - a);
        if (n.Y >= 0f) idx.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        else idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
    }

    /// <summary>Cylindre vertical plein (flancs + dessus), base à <paramref name="y0"/>.</summary>
    public void Cylinder(Vector3 center, float radius, float y0, float height, Color side, Color top, int segments = 16)
    {
        for (int i = 0; i < segments; i++)
        {
            float a0 = Mathf.Tau * i / segments, a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            var p0 = new Vector3(center.X, y0, center.Z) + d0 * radius; var p1 = new Vector3(center.X, y0, center.Z) + d1 * radius;
            var up = new Vector3(0, height, 0);
            Quad3(p0, p1, p1 + up, p0 + up, side, (d0 + d1) * 0.5f);
            Tri3(new Vector3(center.X, y0 + height, center.Z), p0 + up, p1 + up, top, Vector3.Up);
        }
    }

    /// <summary>Prisme triangulaire (toit à deux pans) : base rectangulaire, faîte le long de X (<paramref name="alongX"/>) ou de Z.</summary>
    public void Gable(Vector3 baseCenter, float lenAlong, float widthAcross, float rise, bool alongX, Color roof, Color gableCol)
    {
        float hl = lenAlong * 0.5f, hw = widthAcross * 0.5f;
        Vector3 Pt(float along, float across, float up) => alongX ? baseCenter + new Vector3(along, up, across) : baseCenter + new Vector3(across, up, along);
        Vector3 Dir(float along, float across, float up) => alongX ? new Vector3(along, up, across) : new Vector3(across, up, along);
        Quad3(Pt(-hl, -hw, 0), Pt(hl, -hw, 0), Pt(hl, 0, rise), Pt(-hl, 0, rise), roof, Dir(0, -rise, hw));
        Quad3(Pt(hl, hw, 0), Pt(-hl, hw, 0), Pt(-hl, 0, rise), Pt(hl, 0, rise), roof, Dir(0, rise, hw));
        Tri3(Pt(-hl, hw, 0), Pt(-hl, -hw, 0), Pt(-hl, 0, rise), gableCol, Dir(-1, 0, 0));
        Tri3(Pt(hl, -hw, 0), Pt(hl, hw, 0), Pt(hl, 0, rise), gableCol, Dir(1, 0, 0));
    }

    /// <summary>Quadrilatère plan quelconque dont la face avant regarde du côté de <paramref name="outward"/> (l'ordre des sommets est corrigé).</summary>
    public void Quad3(Vector3 a, Vector3 b2, Vector3 c2, Vector3 d, Color col, Vector3 outward)
    {
        var n = (b2 - a).Cross(d - a).Normalized();
        bool ccw = n.Dot(outward) > 0f;   // sommets vus CCW depuis l'extérieur
        if (!ccw) n = -n;
        int b = verts.Count;
        foreach (var v in new[] { a, b2, c2, d }) { verts.Add(v); norms.Add(n); cols.Add(col); }
        if (ccw) idx.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        else idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
    }

    public void Tri3(Vector3 a, Vector3 b2, Vector3 c2, Color col, Vector3 outward)
    {
        var n = (b2 - a).Cross(c2 - a).Normalized();
        bool ccw = n.Dot(outward) > 0f;
        if (!ccw) n = -n;
        int b = verts.Count;
        foreach (var v in new[] { a, b2, c2 }) { verts.Add(v); norms.Add(n); cols.Add(col); }
        if (ccw) idx.AddRange(new[] { b, b + 2, b + 1 }); else idx.AddRange(new[] { b, b + 1, b + 2 });
    }

    /// <summary>Construit le maillage (null si vide).</summary>
    public ArrayMesh? Build()
    {
        if (verts.Count == 0) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Matériau opaque à couleurs de sommets (éclairé, mat).</summary>
    public static StandardMaterial3D VertexColorMaterial(float roughness = 0.85f) => new()
    {
        VertexColorUseAsAlbedo = true,
        Roughness = roughness,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
    };
}
