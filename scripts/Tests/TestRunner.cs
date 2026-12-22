using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Un test automatique sans casque. Chaque lot ajoute ses tests dans scripts/Tests/&lt;Lot&gt;Tests.cs (une classe par test,
/// constructeur sans paramètre). Run est une coroutine : « yield return null » attend un pas de physique,
/// « yield return 0.5f » attend 0,5 s de temps de jeu. Vérifier avec t.Check(...).
/// </summary>
public interface IAreneTest
{
    /// <summary>Suite (« combat », « match », « arene », « vr », « bots », « fx », « integration »).</summary>
    string Suite { get; }
    string Name { get; }
    IEnumerable Run(TestContext t);
}

/// <summary>Bac à sable d'un test : nœud racine libéré à la fin, aides pour créer carte et joueurs.</summary>
public sealed class TestContext
{
    public Node3D Root = null!;
    public int Failures;
    public readonly List<string> Messages = new();
    public string TestName = "";

    // Un pas de physique ne garantit pas que le HUD a reçu _Process.
    // Synchroniser les assertions d'affichage même en rendu ralenti.
    public IEnumerable NextDisplay()
    {
        ulong frame=Engine.GetProcessFrames();
        while (Engine.GetProcessFrames()==frame) yield return null;
    }

    public bool Check(bool cond, string what)
    {
        if (!cond) { Failures++; Messages.Add(what); GD.Print($"[AreneTest]   ✗ {TestName} : {what}"); }
        return cond;
    }

    public bool Near(float actual, float expected, float tol, string what) =>
        Check(Mathf.Abs(actual - expected) <= tol, $"{what} : {actual:0.###} au lieu de {expected:0.###} ± {tol}");

    /// <summary>Carte réelle (maps/pans_de_bois.json) construite dans le bac à sable.</summary>
    public Arena BuildArena()
    {
        var a = new Arena { Name = "Arena" };
        Root.AddChild(a);
        a.Build(MapLayout.Load());
        return a;
    }

    /// <summary>Joueur debout à la position donnée (sol), tête à 1,7 m, regard vers +X pour Orange, −X pour Bleu.</summary>
    public Player AddPlayer(Team team, Vector3 feet, IPlayerDriver? driver = null, int slot = 0)
    {
        var p = new Player { Name = $"P_{team}_{slot}_{Root.GetChildCount()}", Team = team, Slot = slot, Id = Player.All.Count, Driver = driver };
        Root.AddChild(p);
        var face = team == Team.Orange ? Vector3.Right : Vector3.Left;
        var basis = Basis.LookingAt(face, Vector3.Up);
        var head = feet + new Vector3(0, p.StandingHeight, 0);
        var right = basis.X;
        p.SetPose(new Transform3D(basis, head),
                  new Transform3D(basis, head + new Vector3(0, -0.6f, 0) - right * 0.25f + face * 0.2f),
                  new Transform3D(basis, head + new Vector3(0, -0.6f, 0) + right * 0.25f + face * 0.2f), 1.0 / 72);
        return p;
    }
}

/// <summary>Lance tous les tests (ou une suite : --arene-test=combat), écrit « [AreneTest] TOUT OK » ou « [AreneTest] ÉCHEC », puis quitte.</summary>
public partial class TestRunner : Node
{
    public string Suite = "";
    readonly List<IAreneTest> tests = new();
    int index = -1, failures, failedTests;
    IEnumerator? current;
    TestContext? ctx;
    double waitUntil;
    double testStart;
    const double TestTimeout = 240.0;

    public override void _Ready()
    {
        var type = typeof(IAreneTest);
        foreach (var t in type.Assembly.GetTypes().Where(t => type.IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface).OrderBy(t => t.FullName))
        {
            if (t.GetConstructor(Type.EmptyTypes) == null) continue;
            var inst = (IAreneTest)Activator.CreateInstance(t)!;
            if (Suite.Length == 0 || Suite.Split(',').Contains(inst.Suite)) tests.Add(inst);
        }
        GD.Print($"[AreneTest] {tests.Count} test(s){(Suite.Length > 0 ? $" (suite {Suite})" : "")}");
        Next();
    }

    void Next()
    {
        if (ctx != null)
        {
            if (ctx.Failures > 0) { failedTests++; failures += ctx.Failures; GD.Print($"[AreneTest] ÉCHEC {ctx.TestName}"); }
            else GD.Print($"[AreneTest] ok {ctx.TestName}");
            ctx.Root.QueueFree();
        }
        index++;
        if (index >= tests.Count) { Finish(); return; }
        var test = tests[index];
        GameEvents.ClearAll();
        Tuning.Load();
        ctx = new TestContext { TestName = $"{test.Suite}/{test.Name}" };
        ctx.Root = new Node3D { Name = "Bac_" + index };
        AddChild(ctx.Root);
        try { current = test.Run(ctx).GetEnumerator(); }
        catch (Exception e) { ctx.Check(false, "exception au démarrage : " + e); current = null; }
        waitUntil = 0; testStart = GameClock.Now;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (ctx == null || index >= tests.Count) return;
        if (GameClock.Now < waitUntil) return;
        if (GameClock.Now - testStart > TestTimeout) { ctx.Check(false, "délai dépassé"); current = null; }
        bool more = false;
        if (current != null)
        {
            try { more = current.MoveNext(); }
            catch (Exception e) { ctx.Check(false, "exception : " + e); more = false; }
        }
        if (!more) { Next(); return; }
        switch (current!.Current)
        {
            case float f: waitUntil = GameClock.Now + f; break;
            case double d: waitUntil = GameClock.Now + d; break;
            default: waitUntil = 0; break;
        }
    }

    void Finish()
    {
        GD.Print(failedTests == 0 ? $"[AreneTest] TOUT OK ({tests.Count} tests)" : $"[AreneTest] ÉCHEC : {failedTests} test(s), {failures} contrôle(s)");
        GetTree().Quit(failedTests == 0 ? 0 : 1);
    }
}

/// <summary>Test de base : réglages et carte se chargent, la carte se construit.</summary>
public sealed class SmokeTest : IAreneTest
{
    public string Suite => "smoke";
    public string Name => "reglages_et_carte";
    public IEnumerable Run(TestContext t)
    {
        t.Check(Tuning.C.Throw.TMin > 0.4f, "réglages chargés");
        var a = t.BuildArena();
        yield return null;
        t.Check(a.Layout.Blocks.Count >= 8, "8 blocs dans la carte");
        t.Near(a.Layout.Size[0], 15f, 0.01f, "largeur de carte");
        t.Check(a.StartMark(Team.Orange, 0).X < -5f, "marque de départ orange à l'ouest");
    }
}
