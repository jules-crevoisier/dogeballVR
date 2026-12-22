using System.Collections;
using Godot;

namespace EvaArene;

public sealed class QuestBudgetTests : IAreneTest
{
    public string Suite=>"vr2";
    public string Name=>"budget_geometrie_hysteresis_et_reprise";
    public IEnumerable Run(TestContext t)
    {
        const float normal=QuestFrameBudget.Standard, light=QuestFrameBudget.Busy;
        int late=0, stable=0;
        float q=normal;
        void Observe(double fps) => q=QuestFrameBudget.Select(q,fps,ref late,ref stable);
        Observe(52);Observe(72);Observe(63);
        t.Check(q==normal,"une seule seconde basse ne suffit pas");
        Observe(64);
        t.Check(q==light && q>normal,"géométrie lointaine allégée");
        for (int i=0;i<7;i++) Observe(72);
        Observe(69);
        for (int i=0;i<7;i++) Observe(72);
        t.Check(q==light,"pas de va-et-vient sur les tirs");
        Observe(71.1);
        t.Check(q==normal,"retour progressif après huit secondes stables");
        yield break;
    }
}
