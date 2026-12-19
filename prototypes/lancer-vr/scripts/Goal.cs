using System;
using System.Collections.Generic;
using Godot;

namespace LancerVR;

/// <summary>
/// But de handball réglementaire (3 × 2 m intérieur, poteaux carrés de 8 cm rayés rouge et blanc, filet de 80 cm de
/// profondeur). Repère le tir du joueur qui franchit la ligne de but et dit dans quelle zone il est entré
/// (lucarne, ras de terre, à gauche ou à droite vu du tireur).
/// </summary>
public partial class Goal : StaticBody3D
{
    public const float Width = 3f, Height = 2f, Post = 0.08f, Depth = 0.8f;

    /// <summary>Tir entré : balle, point de passage dans le plan du but, texte de la zone.</summary>
    public event Action<Ball, Vector3, string>? Scored;
    public int Goals { get; private set; }

    readonly Dictionary<Ball, Vector3> last = new();

    /// <summary>But marqué quand tout le ballon a passé la ligne (8 cm, au ras de l'arrière des poteaux) : centre au-delà de −(8 cm + rayon).</summary>
    static float LineZ => -(Post + Tuning.BallRadius);

    /// <summary>But posé avec sa ligne en <paramref name="lineCenter"/> (au sol), ouverture vers +Z.</summary>
    public static Goal Create(Vector3 lineCenter)
    {
        var g = new Goal { Name = "But", Position = lineCenter };
        g.Build();
        return g;
    }

    void Build()
    {
        PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0f, Friction = 0.6f };
        float half = Width / 2f + Post / 2f;
        float zc = -Post / 2f; // poteaux derrière la ligne (la ligne de but passe à l'avant des poteaux)
        AddPart(new Vector3(Post, Height + Post, Post), new Vector3(-half, (Height + Post) / 2f, zc), true);
        AddPart(new Vector3(Post, Height + Post, Post), new Vector3(half, (Height + Post) / 2f, zc), true);
        AddPart(new Vector3(Width + 2f * Post, Post, Post), new Vector3(0, Height + Post / 2f, zc), false);

        // Filet : il absorbe le rebond (0,7 du ballon - 1, ramené à 0) ; dans le but, le filet retient aussi le ballon (plus bas).
        var net = new StaticBody3D { Name = "Filet", PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 1f, Absorbent = true, Friction = 1f } };
        AddChild(net);
        net.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, Height, 0.1f) }, Position = new Vector3(0, Height / 2f, -Depth - 0.05f) });
        // Toit et côtés du filet commencent derrière les poteaux et la barre : un tir sur le poteau ne doit pas toucher aussi
        // le filet (absorbant), sinon le rebond est perdu.
        float sideDepth = Depth - Post, sideZ = -Post - sideDepth / 2f;
        net.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, 0.1f, sideDepth) }, Position = new Vector3(0, Height + 0.05f, sideZ) });
        foreach (float sx in new[] { -1f, 1f })
            net.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.1f, Height, sideDepth) }, Position = new Vector3(sx * (Width / 2f + 0.05f), Height / 2f, sideZ) });
        AddChild(NetMesh());

        // Ligne de but au sol.
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(Width, 0.004f, 0.05f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.95f, 0.92f), Roughness = 0.8f },
            Position = new Vector3(0, 0.002f, -0.025f),
        });
    }

    /// <summary>Poteau ou barre : collision + rayures de 20 cm rouges et blanches, comme en salle.</summary>
    void AddPart(Vector3 size, Vector3 pos, bool vertical)
    {
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });
        var red = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.13f, 0.12f), Roughness = 0.45f };
        var white = new StandardMaterial3D { AlbedoColor = new Color(0.96f, 0.96f, 0.94f), Roughness = 0.45f };
        float len = vertical ? size.Y : size.X;
        int n = Mathf.CeilToInt(len / 0.2f);
        for (int i = 0; i < n; i++)
        {
            float a = -len / 2f + i * 0.2f, b = Mathf.Min(len / 2f, a + 0.2f);
            float mid = (a + b) / 2f, seg = b - a;
            AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = vertical ? new Vector3(size.X, seg, size.Z) : new Vector3(seg, size.Y, size.Z) },
                MaterialOverride = i % 2 == 0 ? red : white,
                Position = pos + (vertical ? new Vector3(0, mid, 0) : new Vector3(mid, 0, 0)),
            });
        }
    }

    /// <summary>Filet en mailles de 20 cm (fond, toit, côtés) : une seule instance multiple de fines baguettes.</summary>
    static MultiMeshInstance3D NetMesh()
    {
        const float step = 0.2f, t = 0.018f;
        var bars = new List<Transform3D>();
        void Bar(Vector3 a, Vector3 b)
        {
            var d = b - a;
            var basis = new Basis(Vector3.Right * (Mathf.Abs(d.X) > 1e-3f ? Mathf.Abs(d.X) : t),
                Vector3.Up * (Mathf.Abs(d.Y) > 1e-3f ? Mathf.Abs(d.Y) : t), Vector3.Back * (Mathf.Abs(d.Z) > 1e-3f ? Mathf.Abs(d.Z) : t));
            bars.Add(new Transform3D(basis, (a + b) / 2f));
        }
        float hw = Width / 2f, z0 = -0.02f, zb = -Depth;
        for (float x = -hw; x <= hw + 1e-3f; x += step)
        {
            Bar(new Vector3(x, 0, zb), new Vector3(x, Height, zb));          // fond, verticales
            Bar(new Vector3(x, Height, z0), new Vector3(x, Height, zb));     // toit, dans la profondeur
        }
        for (float y = 0f; y <= Height + 1e-3f; y += step)
        {
            Bar(new Vector3(-hw, y, zb), new Vector3(hw, y, zb));            // fond, horizontales
            Bar(new Vector3(-hw, y, z0), new Vector3(-hw, y, zb));           // côtés
            Bar(new Vector3(hw, y, z0), new Vector3(hw, y, zb));
        }
        for (float z = z0; z >= zb - 1e-3f; z -= step)
        {
            Bar(new Vector3(-hw, Height, z), new Vector3(hw, Height, z));    // toit, en travers
            Bar(new Vector3(-hw, 0, z), new Vector3(-hw, Height, z));        // côtés, verticales
            Bar(new Vector3(hw, 0, z), new Vector3(hw, Height, z));
        }
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = Vector3.One },
            InstanceCount = bars.Count,
        };
        for (int i = 0; i < bars.Count; i++) mm.SetInstanceTransform(i, bars[i]);
        return new MultiMeshInstance3D
        {
            Name = "FiletRendu", Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.93f, 0.95f), Roughness = 1f },
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        foreach (var b in Ball.All)
        {
            var cur = ToLocal(b.GlobalPosition);
            if (last.TryGetValue(b, out var prev) && b.Mode == Ball.State.Free && b.LastThrower == Ball.By.Player
                && prev.Z > LineZ && cur.Z <= LineZ)
            {
                float k = (prev.Z - LineZ) / (prev.Z - cur.Z);
                var p = prev.Lerp(cur, k);
                if (Mathf.Abs(p.X) <= Width / 2f && p.Y >= 0f && p.Y <= Height)
                {
                    b.LastThrower = Ball.By.Nobody; // un seul but par tir
                    Goals++;
                    Scored?.Invoke(b, ToGlobal(p), $"BUT ! {Zone(p)} à {b.LinearVelocity.Length() * 3.6f:0} km/h");
                }
            }
            // Ballon dans le but qui repart vers le terrain : le filet le retient (il est souple, il ne renvoie pas).
            if (b.Mode == Ball.State.Free && cur.Z < LineZ && cur.Z > -Depth - 0.2f && Mathf.Abs(cur.X) < Width / 2f && cur.Y < Height)
            {
                var lv = b.LinearVelocity * GlobalBasis; // vitesse dans le repère du but
                if (lv.Z > 0f) b.LinearVelocity = GlobalBasis * new Vector3(lv.X * 0.8f, lv.Y, lv.Z * 0.3f);
            }
            last[b] = cur;
        }
    }

    /// <summary>Zone du but vue du tireur (il regarde vers -Z : sa gauche est en -X).</summary>
    public static string Zone(Vector3 local)
    {
        string side = local.X < -Width / 6f ? "gauche" : local.X > Width / 6f ? "droite" : "";
        if (local.Y > Height * 0.7f) return side == "" ? "en haut au centre" : $"lucarne {side}";
        if (local.Y < Height * 0.25f) return side == "" ? "à ras de terre au centre" : $"à ras de terre à {side}";
        return side == "" ? "à mi-hauteur au centre" : $"à mi-hauteur à {side}";
    }
}
