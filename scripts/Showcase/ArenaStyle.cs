using Godot;

namespace EvaArene;

/// <summary>Habillage statique sans collision. Un seul MultiMesh par espace.</summary>
public static class ArenaStyle
{
    static readonly Color Ink = new("091021"), Steel = new("182540"), Ice = new("87edff"),
        Blue = new("159aff"), Orange = new("ff672a");

    sealed class Kit
    {
        readonly System.Collections.Generic.List<(Transform3D, Color)> parts = new();
        public void Bar(Vector3 pos, Vector3 size, Color tint, float yaw = 0, float roll = 0)
        {
            var axis = new Basis(Vector3.Up, yaw);
            var basis = axis * new Basis(Vector3.Back, roll) * Basis.FromScale(size);
            parts.Add((new Transform3D(basis, axis * pos), tint));
        }

        public void Finish(Node3D root, string name)
        {
            var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
                Mesh = new BoxMesh { Material = mat }, InstanceCount = parts.Count };
            for (int i = 0; i < parts.Count; i++)
            {
                batch.SetInstanceTransform(i, parts[i].Item1);
                batch.SetInstanceColor(i, parts[i].Item2.SrgbToLinear());
            }
            root.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    public static void Lobby(Node3D root)
    {
        var k = new Kit();
        k.Bar(new(0,-1.7f,0), new(10,.12f,10), Ink);
        k.Bar(new(0,2.7f,0), new(10,.12f,10), Ink);
        for (int i = 0; i < 24; i++)
        {
            float a = Mathf.Tau * i / 24;
            var accent = i == 0 || i == 12 ? Ice : i < 12 ? Orange : Blue;
            k.Bar(new(0,.5f,-4), new(1.09f,4.4f,.12f), Ink, a);
            k.Bar(new(0,.35f,-3.9f), new(.985f,3.8f,.1f), Steel, a);
            k.Bar(new(0,.4f,-3.8f), new(.86f,2.45f,.13f), Ink, a);
            k.Bar(new(0,1.81f,-3.81f), new(.79f,.045f,.06f), accent, a);
            k.Bar(new(0,-1.36f,-3.81f), new(.97f,.08f,.06f), accent, a);
            k.Bar(new(0,-1.625f,-1.28f), new(.31f,.012f,.026f), accent, a);
            k.Bar(new(0,2.58f,-1.8f), new(.45f,.06f,.13f), Ice, a);
            for (int j = 0; j < 3; j++)
                k.Bar(new((j-1)*.18f,.45f,-3.71f), new(.084f,.55f,.025f), accent, a, -.43f);
        }
        k.Bar(new(0,0,-1.53f), new(2.42f,1.47f,.08f), Ink);
        for (int i = -1; i <= 1; i+=2)
        {
            var c = i < 0 ? Orange : Blue;
            k.Bar(new(i*.61f,.72f,-1.47f), new(1.18f,.019f,.04f), c);
            k.Bar(new(i*1.17f,0,-1.46f), new(.026f,1.41f,.08f), c);
            k.Bar(new(i*.61f,-.71f,-1.47f), new(1.18f,.012f,.04f), c);
        }
        k.Finish(root, "Vestiaire");
    }

    public static void Court(Node3D root)
    {
        var k = new Kit();
        foreach (int side in new[] {-1,1})
        {
            var c = side < 0 ? Orange : Blue;
            k.Bar(new(side*7.68f,.24f,0), new(.12f,.48f,8.2f), Ink);
            k.Bar(new(side*7.60f,.43f,0), new(.035f,.055f,8.2f), c);
            for (int i=-3; i<=3; i++)
                k.Bar(new(side*7.60f,.21f,i), new(.036f,.11f,.62f), c);
            foreach (int z in new[] {-1,1})
            {
                k.Bar(new(side*3.84f,.12f,z*4.15f), new(7.6f,.24f,.1f), Ink);
                k.Bar(new(side*3.84f,.25f,z*4.15f), new(7.56f,.035f,.1f), c);
                k.Bar(new(side*7.68f,1.55f,z*4.15f), new(.17f,3.1f,.17f), Steel);
                k.Bar(new(side*7.58f,1.7f,z*4.15f), new(.04f,2.8f,.095f), c);
            }
        }
        k.Finish(root, "BalisageEquipes");
    }
}
