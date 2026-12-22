using Godot;
namespace EvaArene;

/// <summary>Petite ombre de contact de la semelle. Aucune lumière mobile supplémentaire.</summary>
internal sealed class SoleContact
{
    readonly MeshInstance3D mark;
    readonly ShaderMaterial ink;
    readonly Skeleton3D rig;
    readonly int index;
    readonly float floor;
    public SoleContact(Node3D root, Skeleton3D skeleton, int foot, uint layers, float floorHeight = 0)
    {
        rig = skeleton;
        index = foot;
        floor = floorHeight;
        ink = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/appui.gdshader") };
        ink.SetShaderParameter("sole",true);
        mark = new MeshInstance3D
        {
            Name = "Contact" + skeleton.GetBoneName(foot),
            Mesh = new PlaneMesh { Size = new(.237f,.427f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = layers, MaterialOverride = ink
        };
        root.AddChild(mark);
    }

    public void Update(bool visible, uint layers, Transform3D? toRoot = null)
    {
        mark.Visible = visible;
        mark.Layers = layers;
        if (!visible) return;
        var ankle = rig.GetBoneGlobalPose(index);
        if (toRoot.HasValue) ankle = toRoot.Value * ankle;
        var dir = ankle.Basis.Y;
        var point = ankle.Origin + dir * .064f;
        float delta = Mathf.Max(0,point.Y - floor - .103f);
        mark.Position = new(point.X, floor + .0047f, point.Z);
        mark.Rotation = new(0,Mathf.Atan2(-dir.X,-dir.Z),0);
        ink.SetShaderParameter("lift",Mathf.Min(1,delta * 9.5f));
    }
}
