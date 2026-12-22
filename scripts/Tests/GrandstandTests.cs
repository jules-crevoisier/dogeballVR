using Godot;
using System.Collections;

namespace EvaArene;

public sealed class GrandstandTests : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"public_budget_et_reaction";

    public IEnumerable Run(TestContext t)
    {
        var stands=new Grandstand();
        t.Root.AddChild(stands);
        int draws=0, fans=0, triangles=0;
        foreach (var node in stands.GetChildren())
        {
            if (node is MultiMeshInstance3D group)
            {
                var batch=group.Multimesh;
                t.Check(batch.UseCustomData && batch.Mesh.GetSurfaceCount()==1,"variations de tenue dans un seul lot");
                fans+=batch.InstanceCount;
                triangles+=batch.InstanceCount*batch.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array().Length/3;
                draws++;
                if (DisplayServer.GetName()=="headless") continue;
                for (int i=0;i<batch.InstanceCount;i++)
                {
                    var p=batch.GetInstanceTransform(i).Origin;
                    t.Check(Mathf.Abs(p.X)>8 || Mathf.Abs(p.Z)>5,"public hors du terrain");
                }
            }
            else if (node is MeshInstance3D props)
            {
                triangles+=props.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array().Length/3;
                draws+=props.Mesh.GetSurfaceCount();
            }
        }
        t.Check(fans>=250 && draws<=5 && triangles<42000,$"public et décor : {fans} supporters, {draws} lots, {triangles} triangles");
        t.Check(stands.FindChildren("*","CollisionObject3D",true,false).Count==0,"aucune collision de jeu");
        t.Check(!stands.IsProcessing(),"aucun traitement continu du public sur le CPU");
        GameEvents.RaiseRoundEnded(1,Team.Orange);
        t.Check(stands.IsProcessing(),"réaction au gain de la manche");
        stands._Process(2.6);
        t.Check(!stands.IsProcessing(),"retour au repos");
        yield break;
    }
}
