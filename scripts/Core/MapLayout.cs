using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace EvaArene;

/// <summary>Modèle de res://maps/pans_de_bois.json (GDD § 5). Coordonnées [x, z] au sol, mètres, origine au centre de la carte.</summary>
public sealed class MapLayout
{
    public string Name = "";
    public float[] Size = { 15f, 8f };
    public float PlayMargin = 0.5f;
    public float[] Levels = { 0f, 1.2f, 2.4f };
    public List<StartT> Starts = new();
    // Trajet du premier joueur orange en mode 2 m. Les trois autres
    // utilisent les symétries de leur place, sans modifier la salle physique.
    public List<float[]> Stations = new();
    public bool IsStation => Name is "Halle 10" or "Écluse" or "Forges" or Quartier.MapName || Balconies.Count!=0;
    public List<BlockT> Blocks = new();
    public List<BalconyT> Balconies = new();
    public List<TerraceT> Terraces = new();
    public List<TowerT> Towers = new();
    public List<LiftT> Lifts = new();
    public CatwalkT Catwalk = new();
    public LauncherT Launcher = new();
    public List<PadT> Pads = new();
    public BackdropT Backdrop = new();

    public sealed class StartT { public string Team = "Orange"; public float[] Band = new float[2]; public List<float[]> Marks = new(); }
    public class BoxT
    {
        public string Id = ""; public string Model = ""; public float[] Min = new float[2]; public float[] Max = new float[2]; public float RotY;
        public Vector3 Center(float y = 0f) => new((Min[0] + Max[0]) * 0.5f, y, (Min[1] + Max[1]) * 0.5f);
        public Vector2 SizeXZ => new(Max[0] - Min[0], Max[1] - Min[1]);
        public bool ContainsXZ(Vector3 p, float grow = 0f) => p.X >= Min[0] - grow && p.X <= Max[0] + grow && p.Z >= Min[1] - grow && p.Z <= Max[1] + grow;
    }
    public sealed class BlockT : BoxT { public string Kind = ""; public float Height, Bottom; }
    public sealed class BalconyT : BoxT
    {
        public float Height;
        public BoxT Gate = new();
        public float[] Stop = new float[2], Perch = new float[2];
        public Vector3 Pad => V(Stop);
        public Vector3 Lookout => V(Perch,Height);
        public float PadDistance(Vector3 p) =>
            new Vector2(p.X-Stop[0],p.Z-Stop[1]).Length();
    }
    public sealed class PipeT : BoxT { }
    public sealed class MouthT { public string Id = ""; public string Model = ""; public float[] Pos = new float[2]; public string LinkedTo = ""; }
    public sealed class TerraceT : BoxT { public float Height; public PipeT Pipe = new(); public MouthT BallMouth = new(); }
    public sealed class TowerT : BoxT { public string Team = ""; public float Height; public float[] Crate = new float[2]; }
    public sealed class LiftT : BoxT { public string Team = ""; public string Tower = ""; public float Top; }
    public sealed class CatwalkT { public string Id = ""; public string Model = ""; public float[] From = new float[2]; public float[] To = new float[2]; public float Width = 1f; public float Height = 2.4f; }
    public sealed class LauncherT { public string Id = ""; public string Model = ""; public float[] Pos = new float[2]; public float Height = 1.1f; }
    public sealed class PadT { public string Team = ""; public string Model = ""; public float[] Pos = new float[2]; public float Height = 1.1f; }
    public sealed class BackdropT { public string Model = ""; }

    public float HalfX => Size[0] * 0.5f;
    public float HalfZ => Size[1] * 0.5f;

    public static Team ParseTeam(string s) => s.StartsWith("B", StringComparison.OrdinalIgnoreCase) ? EvaArene.Team.Bleu : EvaArene.Team.Orange;
    public static Vector3 V(float[] xz, float y = 0f) => new(xz[0], y, xz[1]);

    public static MapLayout Load(string path = "res://maps/pans_de_bois.json")
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) throw new InvalidOperationException($"Carte introuvable : {path}");
        var opts = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
        return JsonSerializer.Deserialize<MapLayout>(f.GetAsText(), opts) ?? throw new InvalidOperationException("Carte vide");
    }
}
