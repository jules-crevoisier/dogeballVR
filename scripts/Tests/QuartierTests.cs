using System.Collections;
using Godot;

namespace EvaArene;

/// <summary>Le Quartier : même plan que Halle 10, décor cuit en peu d'appels de dessin, distributeurs qui crachent des canettes.</summary>
public sealed class QuartierCarteEtCanettes : IAreneTest
{
    public string Suite => "arene";
    public string Name => "quartier : carte au choix, décor cuit léger, canettes des distributeurs";

    public IEnumerable Run(TestContext t)
    {
        // La carte est dans la liste du menu et du réseau, et se lit depuis son JSON.
        t.Check(Courts.Title(CourtId.Quartier) == Quartier.MapName, "Le Quartier absent de la liste des terrains");
        var layout = MapLayout.Load(Courts.Path(CourtId.Quartier));
        var halle = MapLayout.Load(Courts.Path(CourtId.Halle));
        t.Check(layout.Name == Quartier.MapName && layout.IsStation, "nom ou type de carte faux");
        t.Check(layout.Blocks.Count == halle.Blocks.Count, "Le Quartier doit garder le plan de Halle 10");
        for (int i = 0; i < Mathf.Min(layout.Blocks.Count, halle.Blocks.Count); i++)
            t.Check(layout.Blocks[i].Center().IsEqualApprox(halle.Blocks[i].Center()) && layout.Blocks[i].Height == halle.Blocks[i].Height,
                "couvert déplacé : " + layout.Blocks[i].Id);

        var arena = new Arena();
        t.Root.AddChild(arena);
        arena.Build(layout);
        yield return null;
        t.Check(Courts.From(arena) == CourtId.Quartier && Quartier.Active, "l'arène ne se reconnaît pas comme Le Quartier");
        t.Check(arena.Solids.Count == 6, $"six couverts attendus, {arena.Solids.Count}");
        var model = arena.GetNodeOrNull<Node3D>("Quartier");
        t.Check(model != null, "décor du Quartier absent");
        if (model != null)
        {
            int draws = 0, crowd = 0;
            foreach (MeshInstance3D m in model.FindChildren("*", "MeshInstance3D", true, false))
            {
                if (m.Name == "ProtectionsService") continue;
                draws += m.Mesh.GetSurfaceCount();
                for (int i = 0; i < m.Mesh.GetSurfaceCount(); i++)
                {
                    var mat = m.GetSurfaceOverrideMaterial(i);
                    // le public bouge dans un shader non éclairé (render_mode unshaded), le reste en StandardMaterial3D
                    if (mat is ShaderMaterial sm && sm.Shader.Code.Contains("unshaded") && sm.GetShaderParameter("cuite").Obj is Texture2D) crowd++;
                    else t.Check(mat is StandardMaterial3D { ShadingMode: BaseMaterial3D.ShadingModeEnum.Unshaded },
                        "le décor cuit doit être non éclairé : " + m.Name);
                }
            }
            t.Check(draws <= 4, $"décor trop coûteux pour le Quest : {draws} appels de dessin");
            t.Check(crowd >= 1 && crowd <= 3, $"décor cuit : de 1 à 3 matières à shader attendues ({crowd})");
        }

        // Le public exulte après un K.O. puis se calme.
        var pub = arena.GetNodeOrNull<Crowd>("Public");
        t.Check(pub != null, "public animé absent");
        if (pub != null)
        {
            pub.Exult();
            t.Check(pub.Cheer >= 0.99f, "pas de liesse après un K.O.");
            t.Check(pub.ConfettiBursts > 0 || Tuning.C.Feel.CrowdConfetti <= 0, "pas de confettis après un K.O.");
            yield return Tuning.C.Feel.CrowdCheerTime + 0.3f;
            t.Check(pub.Cheer == 0f, $"le public doit se calmer ({pub.Cheer})");
        }

        // Une balle rapide sur un distributeur : une canette sort ; trop tôt sur le même, rien ; balle lente, rien.
        var soda = arena.GetNodeOrNull<SodaMachines>("Distributeurs");
        t.Check(soda != null, "distributeurs absents");
        if (soda == null) yield break;
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        Arena.Solid tour = default;
        foreach (var s in arena.Solids) if (s.Id.StartsWith("tour")) { tour = s; break; }
        var face = new Vector3(tour.Max.X, 1.2f, (tour.Min.Y + tour.Max.Y) * 0.5f);
        GameEvents.RaiseBallBounced(ball, face, Vector3.Right, 10f);
        t.Check(soda.CansSpat == 1 && soda.CansAlive == 1, "pas de canette après une balle sur le distributeur");
        GameEvents.RaiseBallBounced(ball, face, Vector3.Right, 10f);
        t.Check(soda.CansSpat == 1, "une canette par distributeur et par demi-seconde au plus");
        GameEvents.RaiseBallBounced(ball, new Vector3(0, 0, 0), Vector3.Up, 10f);
        t.Check(soda.CansSpat == 1, "canette crachée par un rebond loin des distributeurs");
        yield return 0.6f;
        GameEvents.RaiseBallBounced(ball, face, Vector3.Right, 2f);
        t.Check(soda.CansSpat == 1, "canette crachée par une balle lente");
        yield return 5.5f;
        t.Check(soda.CansAlive == 0, "les canettes doivent disparaître");
    }
}
