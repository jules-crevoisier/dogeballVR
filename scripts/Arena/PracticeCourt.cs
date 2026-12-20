using Godot;

namespace EvaArene;

public partial class Arena
{
    internal bool Training { get; private set; }

    internal void UsePracticeCourt(bool enabled)
    {
        Training = enabled;
        Visible = !enabled;
        if (decorBody != null) decorBody.CollisionLayer = enabled ? 0 : Layers.Decor;
        if (floorBody != null) floorBody.CollisionLayer = enabled ? 0 : Layers.Floor;
        if (Vertical != null) Vertical.ProcessMode = enabled ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }
}

/// <summary>Atelier indépendant. La zone réelle et le suivi de sécurité restent ceux de la salle.</summary>
public partial class PracticeCourt : Node3D
{
    public override void _Ready()
    {
        Halle.Model(this, "atelier");
        void Box(Vector3 center, Vector3 size, uint layer)
        {
            var body = new StaticBody3D { CollisionLayer = layer, CollisionMask = 0, Position = center };
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            AddChild(body);
        }
        Box(new(0, -.05f, 0), new(15.2f, .1f, 8.2f), Layers.Floor);
        Box(new(0, 5.26f, 0), new(15, .55f, 8), Layers.Decor);
        foreach (int side in new[] { -1, 1 })
        {
            Box(new(7.45f * side, 2.5f, 0), new(.19f, 5.1f, 8), Layers.Decor);
            Box(new(0, 2.5f, 3.9f * side), new(15, 5.1f, .25f), Layers.Decor);
            int i = 0;
            foreach (float x in new[] { -5.9f, -1.98f, 1.98f, 5.9f })
                Halle.Mark(this, $"ATELIER     0{++i}", new(x, 3.43f, side * 3.77f),
                    side > 0 ? Mathf.Pi : 0, .35f, ArenaUi.Soft);
        }
    }
}
