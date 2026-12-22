using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Requêtes géométriques sur la carte en données (maps/pans_de_bois.json), sans physique : les bots n'attendent donc
/// ni l'arène ni un monde de physique (déterministe, testable). Boîtes alignées sur les axes (hauteur au sol).
/// </summary>
public sealed class MapQuery
{
    /// <summary>Un volume plein : rectangle [x,z] et hauteur (m).</summary>
    public struct Box
    {
        public float MinX, MinZ, MaxX, MaxZ, Height, Bottom;
        public string Id;
        public bool Contains(float x, float z, float grow) => x >= MinX - grow && x <= MaxX + grow && z >= MinZ - grow && z <= MaxZ + grow;
    }

    public readonly MapLayout Layout;
    readonly RespawnTable[] tables;
    /// <summary>Volumes qui bloquent la vue et la marche au sol (pans, étals, tours, terrasses).</summary>
    public readonly List<Box> Solids = new();
    /// <summary>Hauteur du plus bas obstacle comptant comme « abri » en s'accroupissant : un étal (1,2 m).</summary>
    public float MinCoverHeight = 1.0f;

    public MapQuery(MapLayout layout)
    {
        Layout = layout;
        tables = RespawnTable.From(layout);
        foreach (var b in layout.Blocks) Add(b, b.Height);
        foreach (var t in layout.Terraces) Add(t, t.Height);
        foreach (var t in layout.Towers) Add(t, t.Height);
        // Le lanceur central est un petit pilier : on le contourne (rayon 0,3 m).
        if (layout.Launcher.Height > 0) Solids.Add(new Box { MinX = layout.Launcher.Pos[0] - 0.3f, MaxX = layout.Launcher.Pos[0] + 0.3f, MinZ = layout.Launcher.Pos[1] - 0.3f, MaxZ = layout.Launcher.Pos[1] + 0.3f, Height = layout.Launcher.Height, Id = layout.Launcher.Id });
    }

    void Add(MapLayout.BoxT b, float height) =>
        Solids.Add(new Box { MinX = b.Min[0], MinZ = b.Min[1], MaxX = b.Max[0], MaxZ = b.Max[1], Height = height, Bottom=b is MapLayout.BlockT box ? box.Bottom : 0f, Id = b.Id });

    /// <summary>Zone jouable (marge de jeu déduite) : x ∈ [−7 ; 7], z ∈ [−3,5 ; 3,5].</summary>
    public bool InBounds(float x, float z, float grow = 0f) =>
        x >= -Layout.HalfX + Layout.PlayMargin + grow && x <= Layout.HalfX - Layout.PlayMargin - grow &&
        z >= -Layout.HalfZ + Layout.PlayMargin + grow && z <= Layout.HalfZ - Layout.PlayMargin - grow;

    /// <summary>Vrai si le point (x,z) est dans un volume plein élargi de <paramref name="grow"/>.</summary>
    public bool Blocked(float x, float z, float grow)
    {
        foreach (var s in Solids) if (s.Bottom<1.95f && s.Contains(x, z, grow)) return true;
        return false;
    }

    /// <summary>Vrai si le segment 3D a→b traverse un volume (test de dalles). Ligne de vue = !SegmentBlocked.</summary>
    public bool SegmentBlocked(Vector3 a, Vector3 b)
    {
        foreach (var s in Solids)
        {
            float t0 = 0f, t1 = 1f;
            if (!Slab(a.X, b.X, s.MinX, s.MaxX, ref t0, ref t1)) continue;
            if (!Slab(a.Z, b.Z, s.MinZ, s.MaxZ, ref t0, ref t1)) continue;
            if (!Slab(a.Y, b.Y, s.Bottom, s.Height, ref t0, ref t1)) continue;
            return true;
        }
        foreach (var table in tables) if (table.Blocks(a,b)) return true;
        return false;
    }

    static bool Slab(float a, float b, float lo, float hi, ref float t0, ref float t1)
    {
        float d = b - a;
        if (Mathf.Abs(d) < 1e-6f) return a >= lo && a <= hi;
        float u = (lo - a) / d, v = (hi - a) / d;
        if (u > v) (u, v) = (v, u);
        t0 = Mathf.Max(t0, u); t1 = Mathf.Min(t1, v);
        return t0 <= t1;
    }

    /// <summary>Le volume plein qui contient (x,z), ou null.</summary>
    public Box? SolidAt(float x, float z, float grow = 0f)
    {
        foreach (var s in Solids) if (s.Bottom<1.95f && s.Contains(x, z, grow)) return s;
        return null;
    }
}

/// <summary>
/// Grille de navigation (0,25 m) construite depuis la carte, A* à 8 voisins, tirage de chemin lissé.
/// Les avatars se traversent entre eux : seuls les décors comptent. Déterministe (départages par index).
/// </summary>
public sealed class NavGrid
{
    public readonly MapQuery Map;
    public readonly float Cell;
    public readonly int W, H;
    readonly float x0, z0;
    readonly bool[] blocked;

    // Tampons A* réutilisés (zéro allocation par recherche, hors liste de sortie).
    readonly float[] g;
    readonly int[] came;
    readonly int[] stamp;
    int searchId;
    readonly PriorityQueue<int, float> open = new();

    public NavGrid(MapQuery map, float cell, float agentRadius)
    {
        Map = map; Cell = cell;
        x0 = -map.Layout.HalfX; z0 = -map.Layout.HalfZ;
        W = Mathf.CeilToInt(map.Layout.Size[0] / cell);
        H = Mathf.CeilToInt(map.Layout.Size[1] / cell);
        blocked = new bool[W * H];
        g = new float[W * H]; came = new int[W * H]; stamp = new int[W * H];
        for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
            {
                var c = CellCenter(x, z);
                blocked[z * W + x] = !map.InBounds(c.X, c.Z, agentRadius * 0.5f) || map.Blocked(c.X, c.Z, agentRadius);
            }
    }

    public Vector3 CellCenter(int x, int z) => new(x0 + (x + 0.5f) * Cell, 0f, z0 + (z + 0.5f) * Cell);
    public (int x, int z) CellOf(Vector3 p) =>
        (Mathf.Clamp(Mathf.FloorToInt((p.X - x0) / Cell), 0, W - 1), Mathf.Clamp(Mathf.FloorToInt((p.Z - z0) / Cell), 0, H - 1));
    public bool IsBlocked(int x, int z) => x < 0 || z < 0 || x >= W || z >= H || blocked[z * W + x];
    public bool IsWalkable(Vector3 p) { var (x, z) = CellOf(p); return !blocked[z * W + x]; }

    /// <summary>Cellule libre la plus proche de p (spirale), pour sortir d'un décor ou ancrer un objectif posé sur un bloc.</summary>
    public (int x, int z) NearestFree(Vector3 p)
    {
        var (cx, cz) = CellOf(p);
        if (!blocked[cz * W + cx]) return (cx, cz);
        for (int r = 1; r < Math.Max(W, H); r++)
        {
            float best = float.MaxValue; int bx = -1, bz = -1;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    int x = cx + dx, z = cz + dz;
                    if (IsBlocked(x, z)) continue;
                    float d = dx * dx + dz * dz;
                    if (d < best) { best = d; bx = x; bz = z; }
                }
            if (bx >= 0) return (bx, bz);
        }
        return (cx, cz);
    }

    /// <summary>Segment horizontal libre (échantillonné tous les quarts de cellule).</summary>
    public bool SegmentFree(Vector3 a, Vector3 b)
    {
        float d = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        int n = Math.Max(1, Mathf.CeilToInt(d / (Cell * 0.25f)));
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            var (x, z) = CellOf(new Vector3(Mathf.Lerp(a.X, b.X, t), 0, Mathf.Lerp(a.Z, b.Z, t)));
            if (blocked[z * W + x]) return false;
        }
        return true;
    }

    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>
    /// Chemin de <paramref name="from"/> à <paramref name="to"/> (points de passage en repère carte, y = 0), départ exclu.
    /// Liste vide si rien n'est atteignable. Le chemin est lissé (raccourcis en ligne droite libre).
    /// </summary>
    public List<Vector3> FindPath(Vector3 from, Vector3 to)
    {
        var res = new List<Vector3>();
        var (sx, sz) = NearestFree(from);
        var (tx, tz) = NearestFree(to);
        int start = sz * W + sx, goal = tz * W + tx;
        if (start == goal) { res.Add(new Vector3(to.X, 0, to.Z)); return res; }

        searchId++;
        open.Clear();
        g[start] = 0; stamp[start] = searchId; came[start] = -1;
        open.Enqueue(start, 0f);
        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (cur == goal) break;
            int cx = cur % W, cz = cur / W;
            for (int k = 0; k < 8; k++)
            {
                int nx = cx + Dx[k], nz = cz + Dz[k];
                if (IsBlocked(nx, nz)) continue;
                // pas de coupe de coin en diagonale
                if (k >= 4 && (IsBlocked(cx + Dx[k], cz) || IsBlocked(cx, cz + Dz[k]))) continue;
                int ni = nz * W + nx;
                float ng = g[cur] + (k >= 4 ? 1.4142f : 1f);
                if (stamp[ni] == searchId && ng >= g[ni]) continue;
                stamp[ni] = searchId; g[ni] = ng; came[ni] = cur;
                float hx = Math.Abs(nx - tx), hz = Math.Abs(nz - tz);
                float h = Math.Max(hx, hz) + 0.4142f * Math.Min(hx, hz);
                open.Enqueue(ni, ng + h);
            }
        }
        if (stamp[goal] != searchId) return res;

        var cells = new List<int>();
        for (int c = goal; c != -1; c = came[c]) cells.Add(c);
        cells.Reverse();
        var pts = new List<Vector3>(cells.Count);
        foreach (var c in cells) pts.Add(CellCenter(c % W, c / W));
        // Lissage : à partir du point courant, saute jusqu'au plus lointain point visible en ligne droite.
        var cur2 = new Vector3(from.X, 0, from.Z);
        int i = 1;
        while (i < pts.Count)
        {
            int far = i;
            for (int j = pts.Count - 1; j > i; j--)
                if (SegmentFree(cur2, pts[j])) { far = j; break; }
            res.Add(pts[far]);
            cur2 = pts[far];
            i = far + 1;
        }
        // Le dernier point est l'objectif exact s'il est libre.
        if (res.Count > 0 && IsWalkable(to)) res[res.Count - 1] = new Vector3(to.X, 0, to.Z);
        return res;
    }
}
