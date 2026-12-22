using Godot;

namespace EvaArene;

/// <summary>
/// La carte en jeu. CONTRAT partagé (lot « arène ») : construit collisions et visuels depuis <see cref="MapLayout"/>
/// (modèles Blender res://assets/models/arena/&lt;model&gt;.glb, sinon blocs de secours colorés pour ne jamais bloquer les autres lots),
/// et répond aux requêtes de règles : ligne de vue, colonne du corps dans un décor, hauteurs des niveaux, points clés.
/// Les mécaniques (monte-charges, tuyaux, terrasses, occupation des tours) sont des nœuds enfants gérés par ce lot.
/// </summary>
public partial class Arena : Node3D
{
    public bool Gallery => Layout.Balconies.Count!=0;
    public bool Station => Layout.IsStation;
    internal Vector3[] CompactStations { get; private set; } = System.Array.Empty<Vector3>();
    public bool GroundCourt => Station || Rooftop;
    public static Arena? Current { get; private set; }
    public MapLayout Layout { get; private set; } = new();

    public override void _EnterTree() => Current = this;
    public override void _ExitTree() { if (Current == this) Current = null; }

    /// <summary>Construit la carte (appelé une fois par Main).</summary>
    public void Build(MapLayout layout)
    {
        Layout=layout;
        CompactStations=layout.Stations.ConvertAll(point=>MapLayout.V(point)).ToArray();
        OnBuild();
    }

    /// <summary>Vrai si rien de solide (couche Decor) ne coupe le segment a→b.</summary>
    public bool LineOfSight(Vector3 a, Vector3 b) { bool r = true; OnLineOfSight(a, b, ref r); return r; }

    /// <summary>Vrai si la colonne du corps (rayon r, du sol virtuel à la tête) est dans un volume solide (→ Hors jeu).</summary>
    public bool ColumnInSolid(Vector3 head, float floorY, float radius) { bool r = false; OnColumnInSolid(head, floorY, radius, ref r); return r; }

    /// <summary>Distance du point au décor solide le plus proche (mains : contour qui s'allume à 0,15 m). Grand nombre si loin.</summary>
    public float DistanceToSolid(Vector3 p) { float d = 99f; OnDistanceToSolid(p, ref d); return d; }

    public float LevelHeight(int level) => level >= 0 && level < Layout.Levels.Length ? Layout.Levels[level] : 0f;

    public Vector3 PadBallPosition(Team t)
    {
        foreach (var p in Layout.Pads) if (MapLayout.ParseTeam(p.Team) == t) return MapLayout.V(p.Pos, p.Height);
        return Vector3.Zero;
    }

    public Vector3 LauncherMuzzle => MapLayout.V(Layout.Launcher.Pos, GroundCourt ? .2f : Layout.Launcher.Height);

    public Vector3 StartMark(Team t, int slot)
    {
        foreach (var s in Layout.Starts)
            if (MapLayout.ParseTeam(s.Team) == t && s.Marks.Count > 0) return MapLayout.V(s.Marks[slot % s.Marks.Count]);
        return Vector3.Zero;
    }

    /// <summary>Vrai si (x,z) est dans la bande de départ de l'équipe (retour des fantômes).</summary>
    public bool InStartBand(Team t, Vector3 p)
    {
        foreach (var s in Layout.Starts) if (MapLayout.ParseTeam(s.Team) == t) return p.X >= s.Band[0] && p.X <= s.Band[1];
        return false;
    }

    partial void OnBuild();
    partial void OnLineOfSight(Vector3 a, Vector3 b, ref bool clear);
    partial void OnColumnInSolid(Vector3 head, float floorY, float radius, ref bool inside);
    partial void OnDistanceToSolid(Vector3 p, ref float distance);
}
