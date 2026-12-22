using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Lot « arène » : construction de la carte depuis <see cref="MapLayout"/> (GDD § 5) : collisions statiques,
/// requêtes de règles (ligne de vue, colonne du corps, distance aux décors) et branchement des mécaniques de verticalité et de sécurité.
/// Les visuels sont dans Arena.Visuals.cs.
/// </summary>
public partial class Arena
{
    /// <summary>Un volume solide du JSON : rectangle au sol (x,z) et hauteur depuis le sol réel. Sert au test de colonne et à la distance des mains.</summary>
    public readonly struct Solid
    {
        public readonly string Id; public readonly Vector2 Min, Max; public readonly float Height, Bottom;
        public Solid(string id, Vector2 min, Vector2 max, float height,float bottom=0) { Id=id; Min=min; Max=max; Height=height; Bottom=bottom; }
    }

    readonly List<Solid> solids = new();
    RespawnTable[] tables = Array.Empty<RespawnTable>();
    StaticBody3D? decorBody, floorBody;
    Vector2 launcherPos; float launcherRadius, launcherHeight;

    /// <summary>Mécaniques de verticalité (monte-charges, passerelle, tuyaux, terrasses, bouches à balle).</summary>
    public VerticalSystem? Vertical { get; private set; }
    /// <summary>Surveillance de sécurité de tous les joueurs (hors jeu, hors zone, course, mains).</summary>
    public SafetyMonitor? Safety { get; private set; }

    /// <summary>Volumes solides (lecture seule), repère carte.</summary>
    public IReadOnlyList<Solid> Solids => solids;

    /// <summary>Zone jouable (carte moins la marge de sécurité) : demi-largeur et demi-profondeur, mètres.</summary>
    public Vector2 PlayHalfExtents => new(Layout.HalfX - Layout.PlayMargin, Layout.HalfZ - Layout.PlayMargin);

    /// <summary>Vrai si (x,z) de <paramref name="p"/> est dans la zone jouable (14 × 7 m).</summary>
    public bool InPlayZone(Vector3 p) { var h = PlayHalfExtents; return Mathf.Abs(p.X) <= h.X && Mathf.Abs(p.Z) <= h.Y; }

    /// <summary>Distance horizontale du point au bord de la carte (= bord du quart réel), négative hors carte.</summary>
    public float DistanceToEdge(Vector3 p) => Mathf.Min(Layout.HalfX - Mathf.Abs(p.X), Layout.HalfZ - Mathf.Abs(p.Z));

    partial void OnBuild()
    {
        solids.Clear();
        BotDriver.ResetNav();
        decorBody = new StaticBody3D { Name = "Decor", CollisionLayer = Layers.Decor, CollisionMask = 0 };
        floorBody = new StaticBody3D { Name = "Sols", CollisionLayer = Layers.Floor, CollisionMask = 0 };
        AddChild(decorBody); AddChild(floorBody);
        float slab = 0.1f;

        // Sol : grande dalle bien au-delà de la carte (les balles qui sortent rebondissent encore).
        AddBox(floorBody, new Vector3(-30, -1f, -20), new Vector3(30, 0f, 20));

        foreach (var b in Layout.Blocks)
        {
            solids.Add(new Solid(b.Id, new Vector2(b.Min[0], b.Min[1]), new Vector2(b.Max[0], b.Max[1]), b.Height,b.Bottom));
            AddBox(decorBody, new Vector3(b.Min[0], b.Bottom, b.Min[1]), new Vector3(b.Max[0], b.Height, b.Max[1]));
        }

        // Les plots restent accessibles à la main. Leur profil arrête les
        // projectiles et masque les joueurs sans agrandir la zone hors jeu.
        tables = RespawnTable.From(Layout);
        foreach (var table in tables) table.AddCover(decorBody);

        foreach (var t in Layout.Terraces)
        {
            var hole = NichePieces(t, 0f, out var pieces);
            foreach (var pc in pieces)
                AddBox(decorBody, new Vector3(pc.Min.X, 0, pc.Min.Y), new Vector3(pc.Max.X, t.Height, pc.Max.Y));
            // Pour le test de colonne, la niche est élargie de NicheSlack (on peut s'y tenir sans être « dans » le mur).
            NichePieces(t, Tuning.C.Map.NicheSlack, out var colPieces);
            int i = 0;
            foreach (var pc in colPieces) solids.Add(new Solid($"{t.Id}#{i++}", pc.Min, pc.Max, t.Height));
            // Dessus de terrasse (niveau 1) sur toute l'emprise : le couvercle du tuyau en fait partie.
            AddBox(floorBody, new Vector3(t.Min[0], t.Height - slab, t.Min[1]), new Vector3(t.Max[0], t.Height, t.Max[1]));
            _ = hole;
        }

        foreach (var t in Layout.Towers)
        {
            solids.Add(new Solid(t.Id, new Vector2(t.Min[0], t.Min[1]), new Vector2(t.Max[0], t.Max[1]), t.Height));
            AddBox(decorBody, new Vector3(t.Min[0], 0, t.Min[1]), new Vector3(t.Max[0], t.Height, t.Max[1]));
            AddBox(floorBody, new Vector3(t.Min[0], t.Height - slab, t.Min[1]), new Vector3(t.Max[0], t.Height + 0.0f, t.Max[1]));
            // Garde-corps : côtés extérieurs de la tour (nord et ouest pour Orange, sud et est pour Bleu : symétrie de rotation 180°).
            AddTowerRails(t);
        }

        // Cage des monte-charges : 4 poteaux seulement (la plateforme n'est pas un volume solide du décor, ni du test de colonne).
        foreach (var l in Layout.Lifts)
            foreach (var post in LiftPosts(l))
                AddBox(decorBody, post.min, post.max);

        // Passerelle : plaque en diagonale (sol niveau 2) et garde-corps.
        if (GroundCourt)
        {
            foreach (int i in new[] {-1,1})
            {
                AddBox(decorBody, new Vector3(i*7.42f-.08f,0,-4), new Vector3(i*7.42f+.08f,1,4));
                AddBox(decorBody, new Vector3(-7.5f,0,i*3.92f-.08f), new Vector3(7.5f,1,i*3.92f+.08f));
            }
        }
        else
        {
            var c = Catwalk;
            floorBody.AddChild(new CollisionShape3D
            {
                Name = "Passerelle",
                Shape = new BoxShape3D { Size = new Vector3(c.Length, slab, c.Width) },
                Transform = new Transform3D(new Basis(Vector3.Up, c.Angle), new Vector3(c.Center.X, c.Height - slab * 0.5f, c.Center.Z)),
            });
            foreach (int side in new[] { -1, 1 })
            {
                var off = c.Perp * (c.Width * 0.5f * side);
                decorBody.AddChild(new CollisionShape3D
                {
                    Name = "GardeCorpsPasserelle",
                    Shape = new BoxShape3D { Size = new Vector3(c.Length, Tuning.C.Map.RailHeight, 0.05f) },
                    Transform = new Transform3D(new Basis(Vector3.Up, c.Angle), new Vector3(c.Center.X + off.X, c.Height + Tuning.C.Map.RailHeight * 0.5f, c.Center.Z + off.Z)),
                });
            }
        }

        // Lanceur central : cylindre (non listé comme bloc dans le JSON).
        launcherPos = new Vector2(Layout.Launcher.Pos[0], Layout.Launcher.Pos[1]);
        launcherRadius = Tuning.C.Map.LauncherRadius; launcherHeight = Layout.Launcher.Height;
        if (launcherHeight > 0) decorBody.AddChild(new CollisionShape3D
        {
            Name = "Lanceur",
            Shape = new CylinderShape3D { Radius = launcherRadius, Height = launcherHeight },
            Position = new Vector3(launcherPos.X, launcherHeight * 0.5f, launcherPos.Y),
        });

        if (Station) Halle.Build(this); else if (Rooftop) BuildRoof(); else BuildVisuals();

        Vertical = new VerticalSystem { Name = "Vertical" };
        AddChild(Vertical);
        Safety = new SafetyMonitor { Name = "Safety" };
        AddChild(Safety);
    }

    // ------------------------------------------------------------------ géométrie

    /// <summary>La passerelle : repère de la plaque (centre, axe, largeur) et utilitaires de test d'appartenance.</summary>
    public CatwalkFrame Catwalk => catwalk ??= new CatwalkFrame(Layout.Catwalk);
    CatwalkFrame? catwalk;

    /// <summary>Repère de la passerelle en diagonale entre deux coins de tours.</summary>
    public sealed class CatwalkFrame
    {
        public readonly Vector3 From, To, Center, Dir, Perp;
        public readonly float Length, Width, Height, Angle;
        public CatwalkFrame(MapLayout.CatwalkT c)
        {
            From = new Vector3(c.From[0], 0, c.From[1]); To = new Vector3(c.To[0], 0, c.To[1]);
            Center = (From + To) * 0.5f; Center.Y = 0;
            var d = To - From; Length = d.Length(); Dir = Length > 1e-4f ? d / Length : Vector3.Right;
            Perp = new Vector3(-Dir.Z, 0, Dir.X);
            Width = c.Width; Height = c.Height;
            // Basis(Up, θ) envoie +X vers (cos θ, 0, −sin θ) : θ = atan2(−dz, dx).
            Angle = Mathf.Atan2(-Dir.Z, Dir.X);
        }

        /// <summary>Vrai si (x,z) est sur la plaque, prolongée de <paramref name="extend"/> m à chaque bout (recouvrement avec les tours).</summary>
        public bool Contains(Vector3 p, float extend)
        {
            var v = new Vector3(p.X - From.X, 0, p.Z - From.Z);
            float along = v.Dot(Dir), across = v.Dot(Perp);
            return along >= -extend && along <= Length + extend && Mathf.Abs(across) <= Width * 0.5f;
        }
    }

    /// <summary>Découpe l'emprise de la terrasse moins la niche du tuyau (agrandie de <paramref name="grow"/>) en rectangles.</summary>
    static MapLayout.PipeT NichePieces(MapLayout.TerraceT t, float grow, out List<(Vector2 Min, Vector2 Max)> pieces)
    {
        var list = new List<(Vector2 Min, Vector2 Max)>();
        pieces = list;
        var p = t.Pipe;
        float tx0 = t.Min[0], tz0 = t.Min[1], tx1 = t.Max[0], tz1 = t.Max[1];
        if (p.Max[0] <= p.Min[0] || p.Max[1] <= p.Min[1]) { list.Add((new Vector2(tx0, tz0), new Vector2(tx1, tz1))); return p; }
        float hx0 = Mathf.Max(tx0, p.Min[0] - grow), hz0 = Mathf.Max(tz0, p.Min[1] - grow);
        float hx1 = Mathf.Min(tx1, p.Max[0] + grow), hz1 = Mathf.Min(tz1, p.Max[1] + grow);
        void Add(float x0, float z0, float x1, float z1) { if (x1 - x0 > 1e-4f && z1 - z0 > 1e-4f) list.Add((new Vector2(x0, z0), new Vector2(x1, z1))); }
        Add(tx0, tz0, hx0, tz1);          // à gauche de la niche
        Add(hx1, tz0, tx1, tz1);          // à droite
        Add(hx0, tz0, hx1, hz0);          // au-dessus
        Add(hx0, hz1, hx1, tz1);          // au-dessous
        return p;
    }

    IEnumerable<(Vector3 min, Vector3 max)> LiftPosts(MapLayout.LiftT l)
    {
        const float s = 0.05f;
        float h = l.Top + 1f;
        float[] xs = { l.Min[0] + s, l.Max[0] - s }, zs = { l.Min[1] + s, l.Max[1] - s };
        foreach (var x in xs)
            foreach (var z in zs)
                yield return (new Vector3(x - s, 0, z - s), new Vector3(x + s, h, z + s));
    }

    void AddTowerRails(MapLayout.TowerT t)
    {
        // Côtés extérieurs : ceux qui ne touchent ni le monte-charge ni la passerelle. Orange : nord (z min) et ouest (x min) ; Bleu : l'inverse.
        bool orange = MapLayout.ParseTeam(t.Team) == Team.Orange;
        float rh = Tuning.C.Map.RailHeight, y0 = t.Height, th = 0.05f;
        if (orange)
        {
            AddBox(decorBody!, new Vector3(t.Min[0], y0, t.Min[1]), new Vector3(t.Max[0], y0 + rh, t.Min[1] + th));
            AddBox(decorBody!, new Vector3(t.Min[0], y0, t.Min[1]), new Vector3(t.Min[0] + th, y0 + rh, t.Max[1]));
        }
        else
        {
            AddBox(decorBody!, new Vector3(t.Min[0], y0, t.Max[1] - th), new Vector3(t.Max[0], y0 + rh, t.Max[1]));
            AddBox(decorBody!, new Vector3(t.Max[0] - th, y0, t.Min[1]), new Vector3(t.Max[0], y0 + rh, t.Max[1]));
        }
    }

    static void AddBox(StaticBody3D body, Vector3 min, Vector3 max)
    {
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = max - min },
            Position = (min + max) * 0.5f,
        });
    }

    static float DistToRect(Vector2 p, Vector2 min, Vector2 max)
    {
        float dx = Mathf.Max(Mathf.Max(min.X - p.X, 0f), p.X - max.X);
        float dz = Mathf.Max(Mathf.Max(min.Y - p.Y, 0f), p.Y - max.Y);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // ------------------------------------------------------------------ requêtes

    partial void OnLineOfSight(Vector3 a, Vector3 b, ref bool clear)
    {
        if (!IsInsideTree()) return;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space == null) return;
        var q = PhysicsRayQueryParameters3D.Create(a, b, Layers.Decor);
        q.CollideWithAreas = false;
        var hit = space.IntersectRay(q);
        if (hit.Count > 0) clear = false;
    }

    partial void OnColumnInSolid(Vector3 head, float floorY, float radius, ref bool inside)
    {
        if (Training) return;
        var p = new Vector2(head.X, head.Z);
        float eps = Tuning.C.Map.ColumnEpsilon;
        foreach (var s in solids)
        {
            // Sur une terrasse (sol à 1,2 m) ou une tour, on n'est pas « dans » ce bloc : seul compte ce qui dépasse du sol virtuel.
            if (s.Height <= floorY + eps || s.Bottom>Mathf.Max(floorY+1.9f,head.Y+.08f)) continue;
            if (DistToRect(p, s.Min, s.Max) < radius) { inside = true; return; }
        }
        if (launcherHeight > floorY + eps && (p - launcherPos).Length() < launcherRadius + radius) inside = true;
    }

    /// <summary>Distance pour le guide visuel de tir. Les distributeurs sont
    /// des abris mais restent accessibles au ramassage et à la marche.</summary>
    public float DistanceToShotObstacle(Vector3 p)
    {
        float distance=DistanceToSolid(p);
        if (Training) return distance;
        foreach (var table in tables) distance=Mathf.Min(distance,table.DistanceTo(p));
        return distance;
    }

    partial void OnDistanceToSolid(Vector3 p, ref float distance)
    {
        if (Training) { distance = Mathf.Min(7.35f - Mathf.Abs(p.X), 3.775f - Mathf.Abs(p.Z)); return; }
        float best = distance;
        foreach (var s in solids)
        {
            float dx = Mathf.Max(Mathf.Max(s.Min.X - p.X, 0f), p.X - s.Max.X);
            float dz = Mathf.Max(Mathf.Max(s.Min.Y - p.Z, 0f), p.Z - s.Max.Y);
            float dy = Mathf.Max(Mathf.Max(s.Bottom-p.Y, 0f), p.Y - s.Height);
            best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        {
            float dh = Mathf.Max((new Vector2(p.X, p.Z) - launcherPos).Length() - launcherRadius, 0f);
            float dy = Mathf.Max(Mathf.Max(0f - p.Y, 0f), p.Y - launcherHeight);
            best = Mathf.Min(best, Mathf.Sqrt(dh * dh + dy * dy));
        }
        distance = best;
    }

    /// <summary>
    /// Déplacement horizontal le plus court pour sortir des décors qui contiennent la colonne du corps (flèche de sortie au sol,
    /// GDD § 6). Zéro si la colonne n'est dans aucun décor.
    /// </summary>
    public Vector3 ExitVector(Vector3 head, float floorY, float radius)
    {
        if (Training) return Vector3.Zero;
        var p = new Vector2(head.X, head.Z);
        float eps = Tuning.C.Map.ColumnEpsilon;
        var cands = new List<Vector2>();
        bool any = false;
        foreach (var s in solids)
        {
            if (s.Height <= floorY + eps || s.Bottom>Mathf.Max(floorY+1.9f,head.Y+.08f) || DistToRect(p, s.Min, s.Max) >= radius) continue;
            any = true;
            cands.Add(new Vector2(s.Min.X - radius - p.X, 0)); cands.Add(new Vector2(s.Max.X + radius - p.X, 0));
            cands.Add(new Vector2(0, s.Min.Y - radius - p.Y)); cands.Add(new Vector2(0, s.Max.Y + radius - p.Y));
        }
        if ((p - launcherPos).Length() < launcherRadius + radius && launcherHeight > floorY + eps)
        {
            any = true;
            var d = p - launcherPos; if (d.Length() < 1e-3f) d = Vector2.Right;
            cands.Add(d.Normalized() * (launcherRadius + radius + 0.01f) - d);
        }
        if (!any) return Vector3.Zero;
        cands.Sort((u, v) => u.LengthSquared().CompareTo(v.LengthSquared()));
        foreach (var d in cands)
        {
            var q = p + d * 1.001f;
            bool free = true;
            foreach (var s in solids) if (s.Height > floorY + eps && s.Bottom<=Mathf.Max(floorY+1.9f,head.Y+.08f) && DistToRect(q, s.Min, s.Max) < radius - 0.005f) { free = false; break; }
            if (free && Mathf.Abs(q.X) <= Layout.HalfX && Mathf.Abs(q.Y) <= Layout.HalfZ) return new Vector3(d.X, 0, d.Y);
        }
        return new Vector3(cands[0].X, 0, cands[0].Y);
    }
}
