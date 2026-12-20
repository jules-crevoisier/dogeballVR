using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Pilote de test : écrit la pose du joueur comme le pilote VR ou un bot (hauteur de tête = sol virtuel FloorY + taille),
/// avec une vitesse horizontale optionnelle et une main droite imposée.
/// </summary>
public sealed class ArenaPoseDriver : IPlayerDriver
{
    public Vector3 Pos, Vel;
    public float Height = 1.7f;
    public Vector3 Face = Vector3.Right;
    public Vector3? RightHand;

    public void Drive(Player p, double delta)
    {
        Pos += Vel * (float)delta;
        var head = new Vector3(Pos.X, p.FloorY + Height, Pos.Z);
        var basis = Basis.LookingAt(Face, Vector3.Up);
        var low = head + new Vector3(0, -0.6f, 0);
        var left = new Transform3D(basis, low - basis.X * 0.25f + Face * 0.2f);
        var right = new Transform3D(basis, RightHand ?? (low + basis.X * 0.25f + Face * 0.2f));
        p.SetPose(new Transform3D(basis, head), left, right, delta);
    }
}

/// <summary>Aides communes des tests de l'arène.</summary>
static class ArenaTestKit
{
    public const float Crouch = 1.0f, Stand = 1.7f;
    public static readonly Vector3 OrangeLift = new(-4.0f, 0, -0.1f), BleuLift = new(4.0f, 0, 0.1f), PipeNiche = new(0.9f, 0, -1.9f);

    public static (Player p, ArenaPoseDriver d) Spawn(TestContext t, Team team, Vector3 feet, int slot = 0)
    {
        var d = new ArenaPoseDriver { Pos = feet, Face = team == Team.Orange ? Vector3.Right : Vector3.Left };
        var p = t.AddPlayer(team, feet, d, slot);
        d.Drive(p, 1.0 / 72);
        return (p, d);
    }

    /// <summary>Monte en monte-charge : accroupi sur la plateforme jusqu'au niveau 2 (max 4 s), puis debout.</summary>
    public static IEnumerable Ride(Player p, ArenaPoseDriver d, Vector3 lift)
    {
        d.Pos = lift; d.Height = Crouch;
        double t0 = GameClock.Now;
        while (p.Level != 2 && GameClock.Now - t0 < 4.5) yield return null;
        d.Height = Stand;
        yield return 0.15f;
    }

    /// <summary>Monte à la terrasse nord par le tuyau (sans match : les tuyaux sont actifs).</summary>
    public static IEnumerable PipeUp(Player p, ArenaPoseDriver d)
    {
        d.Pos = PipeNiche; d.Height = Crouch;
        double t0 = GameClock.Now;
        while (p.Level != 1 && GameClock.Now - t0 < 3) yield return null;
        d.Height = Stand;
        yield return 0.15f;
    }
}

public sealed class ArenaCollisionsTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "collisions_pans_de_bois_et_sols";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        yield return 0.2f;
        // Un pan de bois (2,2 m) coupe le rayon à 1 m et à 2 m de haut ; sans obstacle la ligne est libre.
        t.Check(!a.LineOfSight(new Vector3(-6.2f, 1.0f, 0), new Vector3(-4.4f, 1.0f, 0)), "le pan de bois ouest bloque le rayon à 1 m");
        t.Check(!a.LineOfSight(new Vector3(-6.2f, 2.0f, 0), new Vector3(-4.4f, 2.0f, 0)), "le pan de bois (2,2 m) bloque encore à 2 m");
        t.Check(a.LineOfSight(new Vector3(-6.2f, 2.6f, 0), new Vector3(-4.4f, 2.6f, 0)), "au-dessus du pan de bois, la ligne est libre");
        t.Check(a.LineOfSight(new Vector3(-6.0f, 1.7f, 3.3f), new Vector3(-4.0f, 1.7f, 3.3f)), "rien sur la ligne le long du bord sud");
        // Le lanceur central (cylindre) bloque aussi.
        t.Check(!a.LineOfSight(new Vector3(-1.0f, 0.6f, 0), new Vector3(1.0f, 0.6f, 0)), "le lanceur central coupe le rayon");
        // La couche Floor : le sol, le dessus d'une terrasse et d'une tour sont touchés par un rayon vers le bas (masque Floor).
        var space = a.GetWorld3D().DirectSpaceState;
        float TopAt(float x, float z)
        {
            var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 5, z), new Vector3(x, -1, z), Layers.Floor);
            var hit = space.IntersectRay(q);
            return hit.Count > 0 ? ((Vector3)hit["position"]).Y : float.NaN;
        }
        t.Near(TopAt(-6.5f, 3f), 0f, 0.01f, "sol");
        t.Near(TopAt(2.0f, -2.3f), 1.2f, 0.01f, "dessus de terrasse");
        t.Near(TopAt(-3.5f, -1.8f), 2.4f, 0.01f, "dessus de tour");
        t.Near(TopAt(0f, 0f), 2.4f - 0.0f, 0.15f, "passerelle au-dessus du centre");
        // Le sol n'est pas un décor.
        var qd = PhysicsRayQueryParameters3D.Create(new Vector3(-6.5f, 1, 3), new Vector3(-6.5f, -1, 3), Layers.Decor);
        t.Check(space.IntersectRay(qd).Count == 0, "le sol n'est pas sur la couche Decor");
    }
}

public sealed class ArenaLineOfSightLevelsTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "ligne_de_vue_terrasse_vs_sol_accroupi";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        yield return 0.2f;
        // Cible au nord de l'étal ouest (z 0,9…1,4), torse à 1,35 m debout.
        var target = new Vector3(-2.7f, 1.35f, 0.4f);
        var crouchedGround = new Vector3(-2.7f, 1.1f, 1.5f);          // sol, accroupi, juste derrière l'étal
        var onTerrace = new Vector3(-2.7f, 1.2f + 1.7f, 2.0f);        // terrasse sud (niveau 1), debout
        t.Check(!a.LineOfSight(crouchedGround, new Vector3(-2.7f, 1.0f, 0.4f)), "depuis le sol accroupi, l'étal cache la cible");
        t.Check(a.LineOfSight(onTerrace, target), "depuis la terrasse, on voit par-dessus l'étal");
        var onTerraceCrouched = new Vector3(-2.7f, 1.2f + 1.1f, 2.0f);
        t.Check(a.LineOfSight(onTerraceCrouched, target), "accroupi sur la terrasse, on voit encore par-dessus l'étal");
    }
}

public sealed class ArenaColumnLevelsTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "colonne_selon_le_niveau";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        yield return null;
        float r = Tuning.C.Safety.BodyColumnRadius;
        t.Check(a.ColumnInSolid(new Vector3(-2.7f, 1.7f, 1.15f), 0f, r), "au sol, dans un étal : dans le décor");
        t.Check(!a.ColumnInSolid(new Vector3(-2.7f, 1.7f, 0.1f), 0f, r), "au sol, loin des décors : libre");
        t.Check(a.ColumnInSolid(new Vector3(2.0f, 1.7f, -2.3f), 0f, r), "au sol, dans la terrasse : dans le décor");
        t.Check(!a.ColumnInSolid(new Vector3(2.0f, 2.9f, -2.3f), 1.2f, r), "sur la terrasse (niveau 1) : pas dans ce bloc");
        t.Check(a.ColumnInSolid(new Vector3(-3.5f, 4.1f, -1.8f), 1.2f, r), "niveau 1 au-dessus d'une tour : dans la tour");
        t.Check(!a.ColumnInSolid(new Vector3(-3.5f, 4.1f, -1.8f), 2.4f, r), "sur la tour (niveau 2) : pas dans ce bloc");
        t.Check(!a.ColumnInSolid(new Vector3(0.0f, 4.1f, 0.0f), 2.4f, r), "sur la passerelle au-dessus du lanceur : libre");
        t.Check(a.ColumnInSolid(new Vector3(0.1f, 1.7f, 0.1f), 0f, r), "contre le lanceur central : dans le décor");
        t.Check(!a.ColumnInSolid(new Vector3(PipeNiche().X, 1.7f, PipeNiche().Z), 0f, r), "dans la niche du tuyau, au sol : on peut s'y tenir");
        t.Check(!a.ColumnInSolid(new Vector3(-4.0f, 1.7f, -0.1f), 0f, r), "sur la plateforme du monte-charge : libre");
        // Distance des mains
        t.Near(a.DistanceToSolid(new Vector3(-5.5f, 1.0f, 0f)), 0.1f, 0.01f, "main à 10 cm du pan de bois");
        t.Check(a.DistanceToSolid(new Vector3(-6.5f, 1.0f, 3.2f)) > 1.0f, "main loin de tout décor");
        // Flèche de sortie : dans l'étal, la sortie la plus courte est de moins de 0,5 m + rayon
        var v = a.ExitVector(new Vector3(-2.7f, 1.7f, 1.15f), 0f, r);
        t.Check(v.Length() > 0.1f && v.Length() < 1.0f, $"flèche de sortie courte ({v.Length():0.##} m)");
        var vt = a.ExitVector(new Vector3(-3.5f, 1.7f, -1.8f), 0f, r);
        t.Check(vt.Length() <= 1.1f + r + 0.05f, $"sortie de la tour au plus 1,1 m + rayon ({vt.Length():0.##} m)");
    }

    static Vector3 PipeNiche() => ArenaTestKit.PipeNiche;
}

public sealed class ArenaOutOfPlayTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "hors_jeu_dans_un_etal_puis_sortie_apres_0_3_s";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, new Vector3(-2.7f, 0, 0.1f));
        var events = new List<bool>();
        Action<Player, bool> h = (pl, inside) => { if (pl == p) events.Add(inside); };
        GameEvents.OutOfPlay += h;
        yield return 0.3f;
        t.Check(p.Position == PositionState.InPlay, "libre au départ");
        d.Pos = new Vector3(-2.7f, 0, 1.15f);       // dans l'étal ouest
        yield return 0.2f;
        t.Check(p.Position == PositionState.OutOfPlay, "dans un étal : hors jeu");
        t.Check(!p.HandsActive, "hors jeu : mains coupées");
        t.Check(p.Touchable, "hors jeu : reste touchable");
        d.Pos = new Vector3(-2.7f, 0, 0.1f);        // dehors
        yield return 0.15f;
        t.Check(p.Position == PositionState.OutOfPlay, "0,15 s après la sortie : encore hors jeu");
        yield return 0.35f;
        t.Check(p.Position == PositionState.InPlay, "0,3 s après la sortie : l'état tombe");
        GameEvents.OutOfPlay -= h;
        t.Check(events.Count == 2 && events[0] && !events[1], "événements OutOfPlay entré puis sorti");
    }
}

public sealed class ArenaLiftTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "monte_charge_accroupi_0_8_s_montee_1_5_s";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.OrangeLift);
        var levels = new List<int>();
        Action<Player, int> h = (pl, l) => { if (pl == p) levels.Add(l); };
        GameEvents.LevelChanged += h;
        var lifts = new List<(string, bool)>();
        Action<string, bool> lm = (id, up) => lifts.Add((id, up));
        GameEvents.LiftMoved += lm;
        yield return 1.2f;
        t.Check(p.Level == 0, "debout sur la plateforme : rien ne se passe");
        d.Height = ArenaTestKit.Crouch;
        double t0 = GameClock.Now;
        yield return 0.6f;
        t.Check(p.Level == 0 && p.FloorY == 0f, "accroupi 0,6 s : pas encore");
        yield return 0.95f;                       // à 1,55 s : montée commencée depuis 0,75 s (±)
        t.Check(p.FloorY > 0.8f && p.FloorY < 1.7f && p.Level == 0, $"en cours de montée, vitesse constante (FloorY {p.FloorY:0.00})");
        while (p.Level != 2 && GameClock.Now - t0 < 4.5) yield return null;
        double dtUp = GameClock.Now - t0;
        t.Near((float)dtUp, Tuning.C.Vertical.LiftCrouchTime + Tuning.C.Vertical.LiftTravel, 0.15f, "durée accroupi + montée");
        t.Near(p.FloorY, 2.4f, 0.001f, "sol virtuel à 2,4 m");
        yield return 0.1f;
        t.Check(p.ArrivedViaLift == "tour_orange", "ArrivedViaLift = tour_orange");
        t.Check(p.Position == PositionState.Perched, "état Perché");
        t.Check(levels.Count > 0 && levels[levels.Count - 1] == 2, "LevelChanged(2) déclenché");
        t.Check(lifts.Count > 0 && lifts[0].Item1 == "monte_charge_orange" && lifts[0].Item2, "LiftMoved vers le haut");
        t.Near(a.Vertical!.PlatformHeight("monte_charge_orange"), 2.4f, 0.01f, "plateforme en haut");
        var plat = a.LiftPlatform("monte_charge_orange");
        t.Check(plat != null && Mathf.Abs(plat.Position.Y - 2.4f) < 0.05f, "nœud Plateforme animé");
        GameEvents.LevelChanged -= h; GameEvents.LiftMoved -= lm;
    }
}

public sealed class ArenaLiftDescentTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "monte_charge_redescente_accroupi_et_recharge_5_s";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.OrangeLift);
        foreach (var x in ArenaTestKit.Ride(p, d, ArenaTestKit.OrangeLift)) yield return x;
        t.Check(p.Level == 2, "monté");
        // Encore accroupi à l'arrivée : ne redescend pas tant qu'il ne s'est pas relevé (le couvercle ne redéclenche rien).
        yield return 1.0f;
        t.Check(p.Level == 2, "debout sur la plateforme en haut : il reste en haut");
        d.Height = ArenaTestKit.Crouch;
        double t0 = GameClock.Now;
        yield return 0.8f + 0.75f;
        t.Check(p.Level == 2 && p.FloorY > 0.8f && p.FloorY < 1.7f, $"redescente en cours à vitesse constante (FloorY {p.FloorY:0.00})");
        while (p.Level != 0 && GameClock.Now - t0 < 4.5) yield return null;
        t.Near((float)(GameClock.Now - t0), 2.3f, 0.2f, "accroupi 0,8 s puis descente 1,5 s");
        t.Near(p.FloorY, 0f, 0.001f, "de retour au sol");
        t.Check(p.ArrivedViaLift == null, "ArrivedViaLift effacé");
        // Recharge 5 s : accroupi sur place, le monte-charge ne reprend pas le joueur.
        d.Height = ArenaTestKit.Stand; yield return 0.2f;
        d.Height = ArenaTestKit.Crouch;
        double t1 = GameClock.Now;
        yield return 2.5f;
        t.Check(p.Level == 0 && p.FloorY == 0f, "recharge : pas de remontée dans les 2,5 s");
        yield return Tuning.C.Vertical.LiftCooldown + 1.0f;
        t.Check(p.Level != 0 || p.FloorY > 0f, "après la recharge, le monte-charge reprend le joueur");
    }
}

public sealed class ArenaOneAtATimeTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "un_seul_joueur_par_tour_cadenas_et_acces_ferme";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p1, d1) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.OrangeLift);
        foreach (var x in ArenaTestKit.Ride(p1, d1, ArenaTestKit.OrangeLift)) yield return x;
        t.Check(p1.Level == 2, "le premier joueur est en haut de la tour orange");
        t.Check(a.Vertical!.TowerOccupant("tour_orange") == p1, "il occupe la tour");
        t.Check(a.Vertical.IsLiftLocked("monte_charge_orange"), "le monte-charge est verrouillé (cadenas)");
        var lk = a.LiftLock("monte_charge_orange");
        t.Check(lk != null && lk.Visible, "cadenas visible");

        // Un deuxième joueur s'accroupit sur le monte-charge verrouillé : rien.
        var (p2, d2) = ArenaTestKit.Spawn(t, Team.Bleu, ArenaTestKit.OrangeLift, 1);
        d2.Height = ArenaTestKit.Crouch;
        yield return 1.5f;
        t.Check(p2.Level == 0 && p2.FloorY == 0f, "monte-charge verrouillé : le second reste au sol");

        // Il monte par la tour bleue, traverse la passerelle et arrive à la tour orange occupée : hors jeu.
        foreach (var x in ArenaTestKit.Ride(p2, d2, ArenaTestKit.BleuLift)) yield return x;
        t.Check(p2.Level == 2 && p2.ArrivedViaLift == "tour_bleu", "le second est en haut de la tour bleue");
        var path = new[] { new Vector3(3.5f, 0, 1.0f), new Vector3(2.0f, 0, 0.5f), new Vector3(-2.0f, 0, -0.5f) };
        foreach (var w in path)
        {
            d2.Pos = w; yield return 0.3f;
            t.Check(p2.Level == 2 && p2.Position == PositionState.Perched, $"sur la tour bleue ou la passerelle ({w.X:0.0};{w.Z:0.0}) : perché, pas de garde-corps franchi");
        }
        d2.Pos = new Vector3(-3.0f, 0, -1.5f);        // dessus de la tour orange, occupée
        yield return 0.3f;
        t.Check(p2.Position == PositionState.OutOfPlay, "accès à une tour occupée : hors jeu");
        t.Check(a.Vertical.TowerOccupant("tour_orange") == p1, "la tour reste au premier joueur");
        d2.Pos = new Vector3(-2.0f, 0, -0.5f);        // il recule sur la passerelle
        yield return 0.8f;
        t.Check(p2.Position == PositionState.Perched, "reculé sur la passerelle : de nouveau perché");
    }
}

public sealed class ArenaPerchTimeoutTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "perche_8_s_puis_fondu_et_sol";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.OrangeLift);
        var fades = new List<float>();
        Action<Player, float> h = (pl, s) => { if (pl == p) fades.Add(s); };
        GameEvents.FadeRequested += h;
        foreach (var x in ArenaTestKit.Ride(p, d, ArenaTestKit.OrangeLift)) yield return x;
        double arrival = GameClock.Now - 0.15;
        yield return Tuning.C.Vertical.PerchMax - 1.0f;
        t.Check(p.Level == 2, "perché à 7 s");
        t.Check(fades.Count == 0, "pas de fondu avant la fin des 8 s");
        while (p.Level != 0 && GameClock.Now - arrival < 12) yield return null;
        double dtDown = GameClock.Now - arrival;
        t.Near((float)dtDown, Tuning.C.Vertical.PerchMax + Tuning.C.Vertical.FadeTime, 0.25f, "redescente au bout de 8 s (+ fondu)");
        t.Check(fades.Count == 1 && Mathf.Abs(fades[0] - Tuning.C.Vertical.FadeTime) < 0.001f, "FadeRequested 0,3 s une fois");
        t.Near(p.FloorY, 0f, 0.001f, "au sol");
        yield return 0.1f;
        t.Check(p.Position == PositionState.InPlay, "état redevenu En jeu");
        GameEvents.FadeRequested -= h;
    }
}

public sealed class ArenaRailTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "garde_corps_franchi_avertissement_1_s_puis_sol";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.OrangeLift);
        var warn = new List<bool>();
        Action<Player, bool> w = (pl, on) => { if (pl == p) warn.Add(on); };
        ArenaEvents.RailWarning += w;
        foreach (var x in ArenaTestKit.Ride(p, d, ArenaTestKit.OrangeLift)) yield return x;
        // Sortie dans le vide, puis retour avant 1 s : annulé.
        d.Pos = new Vector3(-4.0f, 0, 1.5f); yield return 0.5f;
        t.Check(p.Level == 2 && warn.Count == 1 && warn[0], "garde-corps franchi : avertissement allumé, toujours en haut");
        d.Pos = ArenaTestKit.OrangeLift; yield return 0.3f;
        t.Check(p.Level == 2 && warn.Count == 2 && !warn[1], "retour dans les temps : avertissement éteint");
        // Sortie définitive.
        d.Pos = new Vector3(-4.0f, 0, 1.5f);
        double t0 = GameClock.Now;
        yield return 0.9f;
        t.Check(p.Level == 2, "0,9 s après le franchissement : encore en haut");
        while (p.Level != 0 && GameClock.Now - t0 < 3) yield return null;
        t.Near((float)(GameClock.Now - t0), Tuning.C.Vertical.RailWarn + Tuning.C.Vertical.FadeTime, 0.2f, "1 s d'avertissement + 0,3 s de fondu");
        t.Near(p.FloorY, 0f, 0.001f, "au sol, même position horizontale");
        t.Near(p.HeadPos.X, -4.0f, 0.01f, "position au sol inchangée (x)");
        ArenaEvents.RailWarning -= w;
    }
}

public sealed class ArenaPipeTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "tuyau_a_joueur_niveau_plus_ou_moins_1_recharge_3_s";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        // Avant la manche des objets, les tuyaux sont inactifs.
        var md = new MatchDirector { Name = "Match" };
        t.Root.AddChild(md);
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.PipeNiche);
        yield return 0.3f;
        t.Check(p.Position == PositionState.InPlay, "dans la niche du tuyau, au sol : pas hors jeu");
        d.Height = ArenaTestKit.Crouch;
        yield return 1.2f;
        t.Check(p.Level == 0, "manche sans objets : le tuyau ne marche pas");
        t.Root.RemoveChild(md); md.Free();
        var fades = new List<float>();
        Action<Player, float> h = (pl, s) => { if (pl == p) fades.Add(s); };
        GameEvents.FadeRequested += h;
        double t0 = GameClock.Now;
        yield return 0.55f;
        t.Check(p.Level == 0 && fades.Count == 1, "après 0,5 s accroupi : aspiré (fondu demandé)");
        while (p.Level != 1 && GameClock.Now - t0 < 3) yield return null;
        t.Near((float)(GameClock.Now - t0), Tuning.C.Vertical.PipeCrouchTime + Tuning.C.Vertical.FadeTime, 0.2f, "0,5 s accroupi + fondu 0,3 s");
        t.Near(p.FloorY, 1.2f, 0.001f, "niveau 1 : sol virtuel à 1,2 m");
        t.Near(p.HeadPos.X, 0.9f, 0.01f, "ressort au même endroit (x)");
        yield return 0.1f;
        t.Check(p.Position == PositionState.Terrace, "état Terrasse");
        // Encore accroupi sur le couvercle : ne redéclenche pas ; il se relève, la recharge de 3 s passe, il s'accroupit : redescend.
        yield return 0.8f;
        t.Check(p.Level == 1, "accroupi sur le couvercle : pas de redescente immédiate");
        d.Height = ArenaTestKit.Stand;
        yield return Tuning.C.Vertical.PipeCooldown;
        d.Height = ArenaTestKit.Crouch;
        double t1 = GameClock.Now;
        yield return 0.4f;
        t.Check(p.Level == 1, "0,4 s accroupi : pas encore");
        while (p.Level != 0 && GameClock.Now - t1 < 3) yield return null;
        t.Check(p.Level == 0, "par la bouche du haut : un niveau plus bas");
        t.Near(p.FloorY, 0f, 0.001f, "sol");
        GameEvents.FadeRequested -= h;
    }
}

public sealed class ArenaTerraceRailTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "terrasse_bord_franchi_et_10_s_max";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, ArenaTestKit.PipeNiche);
        foreach (var x in ArenaTestKit.PipeUp(p, d)) yield return x;
        t.Check(p.Level == 1, "monté sur la terrasse nord");
        d.Pos = new Vector3(0.1f, 0, -1.9f);       // hors de la terrasse (x < 0,6)
        double t0 = GameClock.Now;
        yield return 0.7f;
        t.Check(p.Level == 1, "0,7 s hors de la terrasse : encore dessus (avertissement)");
        while (p.Level != 0 && GameClock.Now - t0 < 3) yield return null;
        t.Near((float)(GameClock.Now - t0), Tuning.C.Vertical.RailWarn + Tuning.C.Vertical.FadeTime, 0.2f, "bord franchi : 1 s puis fondu 0,3 s");
        // 10 s max sur la terrasse : retour par le tuyau (recharge passée), puis on reste sur la terrasse.
        d.Pos = ArenaTestKit.PipeNiche; d.Height = ArenaTestKit.Crouch;
        double t1 = GameClock.Now;
        while (p.Level != 1 && GameClock.Now - t1 < 6) yield return null;
        t.Check(p.Level == 1, "remonté par le tuyau après la recharge");
        double arrival = GameClock.Now;
        d.Height = ArenaTestKit.Stand; d.Pos = new Vector3(2.5f, 0, -2.3f);
        yield return Tuning.C.Vertical.TerraceMax - 1.0f;
        t.Check(p.Level == 1, "9 s sur la terrasse : toujours dessus");
        while (p.Level != 0 && GameClock.Now - arrival < 14) yield return null;
        t.Near((float)(GameClock.Now - arrival), Tuning.C.Vertical.TerraceMax + Tuning.C.Vertical.FadeTime, 0.35f, "10 s max sur la terrasse");
    }
}

public sealed class ArenaBoundaryTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "alerte_de_bord_graduee_1_0_et_0_5_m";
    public IEnumerable Run(TestContext t)
    {
        t.Check(HumanSafety.Level(1.2f) == 0, "à 1,2 m du bord : rien");
        t.Check(HumanSafety.Level(0.9f) == 1, "à 0,9 m : alerte douce");
        t.Check(HumanSafety.Level(0.45f) == 2, "à 0,45 m : alerte forte");
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, new Vector3(0, 0, 1.5f));
        p.IsHuman = true;
        var hs = new HumanSafety { Name = "SecuriteHumain", Human = p };
        t.Root.AddChild(hs);
        var levels = new List<int>();
        Action<Player, int> h = (pl, l) => { if (pl == p) levels.Add(l); };
        GameEvents.BoundaryWarning += h;
        yield return 0.2f;
        t.Check(levels.Count == 0, "au centre : aucun événement");
        d.Pos = new Vector3(6.7f, 0, 1.5f); yield return 0.2f;          // 0,8 m du bord est
        t.Check(levels.Count == 1 && levels[0] == 1, "0,8 m du bord : douce");
        d.Pos = new Vector3(7.1f, 0, 1.5f); yield return 0.2f;          // 0,4 m
        t.Check(levels.Count == 2 && levels[1] == 2, "0,4 m du bord : forte");
        t.Check(p.Position == PositionState.OutOfZone && !p.HandsActive, "au-delà de 7,0 m : hors zone, mains coupées");
        d.Pos = new Vector3(6.9f, 0, 1.5f); yield return 0.2f;          // 0,6 m : redescend à douce
        t.Check(levels.Count == 3 && levels[2] == 1, "0,6 m du bord : redescend à douce");
        t.Check(p.Position == PositionState.InPlay, "de retour dans la zone jouable");
        d.Pos = new Vector3(0, 0, 1.5f); yield return 0.2f;
        t.Check(levels.Count == 4 && levels[3] == 0, "retour au centre : plus d'alerte");
        // Bord nord : z = −3,7 → 0,3 m du bord
        d.Pos = new Vector3(0, 0, -3.7f); yield return 0.2f;
        t.Check(levels.Count == 5 && levels[4] == 2, "bord nord : forte aussi");
        GameEvents.BoundaryWarning -= h;
    }
}

public sealed class ArenaRunningTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "course_on_marche_mains_coupees";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, new Vector3(-6.5f, 0, -3.3f));
        yield return 0.3f;
        // Marche à 1,4 m/s : rien.
        d.Vel = new Vector3(1.4f, 0, 0); yield return 1.0f;
        t.Check(!p.RunningCut && p.HandsActive, "marche à 1,4 m/s : mains actives");
        // Course à 3 m/s.
        d.Vel = new Vector3(3.0f, 0, 0);
        yield return 1.1f;
        t.Check(p.RunningCut, "course à 3 m/s : mains coupées (RunningCut)");
        t.Check(!p.HandsActive, "HandsActive faux pendant la course");
        d.Vel = Vector3.Zero;
        yield return 1.0f;
        t.Check(!p.RunningCut && p.HandsActive, "arrêté : mains de retour");
        // Une téléportation n'est pas une course.
        d.Pos = new Vector3(-6.5f, 0, 3.0f); yield return 0.3f;
        t.Check(!p.RunningCut, "un saut de position n'est pas une course");
    }
}

public sealed class ArenaCalibrationTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "recalage_2_gachettes_2_s_sur_la_marque";
    public IEnumerable Run(TestContext t)
    {
        PlayArea.Reset(); Calibration.Reset();
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, new Vector3(-5.9f, 0, -2.2f));
        var headLocal = new Vector3(1.0f, 0, 2.0f);
        var facingLocal = new Vector3(0, 0, -1);
        // Une seule gâchette : jamais.
        double t0 = GameClock.Now;
        bool any = false;
        while (GameClock.Now - t0 < 2.5) { any |= Calibration.TryCalibrate(p, false, headLocal, facingLocal); yield return null; }
        t.Check(!any && !PlayArea.Calibrated, "une seule gâchette : pas de recalage");
        // Deux gâchettes : abouti à 2 s.
        double t1 = GameClock.Now; bool ok = false;
        while (!ok && GameClock.Now - t1 < 4) { ok = Calibration.TryCalibrate(p, true, headLocal, facingLocal); if (!ok) yield return null; }
        t.Check(ok, "recalage abouti");
        t.Near((float)(GameClock.Now - t1), Tuning.C.Map.CalibHold, 0.1f, "au bout de 2 s");
        var onMap = PlayArea.ToMap(headLocal);
        var mark = a.StartMark(Team.Orange, 0);
        t.Near(onMap.X, mark.X, 0.01f, "casque sur la marque (x)");
        t.Near(onMap.Z, mark.Z, 0.01f, "casque sur la marque (z)");
        var f = PlayArea.LocalToMap.Basis * facingLocal;
        t.Near(f.X, 1f, 0.01f, "regard vers +X carte");
        t.Near(f.Z, 0f, 0.01f, "regard vers +X carte (z)");
        // Gâchettes toujours tenues : pas de second recalage (verrou) ; tête qui bouge : le décompte repart.
        bool again = false;
        for (int i = 0; i < 20; i++) { again |= Calibration.TryCalibrate(p, true, headLocal, facingLocal); yield return null; }
        t.Check(!again, "gâchettes encore tenues : un seul recalage");
        Calibration.TryCalibrate(p, false, headLocal, facingLocal);
        double t2 = GameClock.Now; bool moved = false;
        while (GameClock.Now - t2 < 2.4)
        {
            var wander = headLocal + new Vector3(Mathf.Sin((float)(GameClock.Now - t2) * 6f) * 0.8f, 0, 0);
            moved |= Calibration.TryCalibrate(p, true, wander, facingLocal);
            yield return null;
        }
        t.Check(!moved, "tête qui bouge de plus de 0,3 m : pas de recalage");
        PlayArea.Reset(); Calibration.Reset();
    }
}

public sealed class ArenaBallMouthTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "bouche_a_balle_ressort_0_5_s_par_la_bouche_liee";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var entered = new List<(string, bool)>();
        Action<string, Ball, bool> eh = (id, b, e) => entered.Add((id, e));
        ArenaEvents.BallMouth += eh;
        var cible = ArenaTestKit.Spawn(t, Team.Bleu, new Vector3(-3.0f, 0, 0.2f)).p;           // en ligne de vue depuis la sortie
        var derriere = ArenaTestKit.Spawn(t, Team.Bleu, new Vector3(-6.0f, 0, 0.0f), 1).p;      // derrière le pan de bois
        yield return 0.3f;
        var mouth = new Vector3(3.1f, Tuning.C.Map.MouthHeight, -2.3f);
        Ball Throw(Player? target)
        {
            var b = Ball.Spawn(t.Root, mouth);
            b.State = BallState.Flying; b.Velocity = new Vector3(1, 0, 0) * 15f; b.Target = target; b.ThrownAt = Ball.Now;
            return b;
        }
        var b0 = Throw(null);
        var b1 = Throw(cible);
        var b2 = Throw(derriere);
        yield return 0.15f;
        t.Check(b0.State == BallState.InPipe && !b0.Visible, "la balle entrée dans la bouche passe InPipe (cachée)");
        t.Check(entered.Count >= 3 && entered[0].Item1 == "bouche_nord" && entered[0].Item2, "événement d'entrée par la bouche nord");
        yield return 0.2f;
        t.Check(b0.State == BallState.InPipe, "0,35 s plus tard : encore dans le tuyau");
        // On observe la sortie dès la première image en vol : avec la vraie carte et le vrai vol (gravité, traînée,
        // rebond sur le pan de bois du centre, haut de 2,2 m comme la bouche), la balle ne garde pas 15 m/s plus tard.
        int guard = 0;
        while (b0.State == BallState.InPipe && guard++ < 72) yield return null;
        t.Check(b0.State == BallState.Flying && b0.Visible, $"après 0,5 s : ressort en vol ({b0.State}, {b0.Visible}, {b0.GlobalPosition}, v={b0.Velocity})");
        var exit = new Vector3(-3.1f, Tuning.C.Map.MouthHeight, 2.3f);
        t.Check((b0.GlobalPosition - exit).Length() < 0.8f, $"près de la bouche liée (sud) : {b0.GlobalPosition}");
        var toCenter = new Vector3(-exit.X, 0, -exit.Z).Normalized();
        t.Check(b0.Velocity.Normalized().Dot(toCenter) > 0.95f, "sans cible : vers l'avant de la sortie (le centre)");
        t.Near(b0.Velocity.Length(), 15f, 0.5f, "même vitesse (à la gravité et la traînée d'une image près)");
        t.Check(b0.Target == null, "pas de cible");
        var aim = cible.Torso + new Vector3(0, Tuning.C.Throw.AimAboveTorso, 0);
        t.Check(b1.Target == cible, "cible en ligne de vue : le verrou est gardé");
        t.Check(b1.Velocity.Normalized().Dot((aim - b1.GlobalPosition).Normalized()) > 0.99f, "la vitesse est réorientée vers la cible");
        t.Check(b2.Target == null, "cible derrière un pan de bois : verrou perdu");
        t.Check(b2.Velocity.Normalized().Dot(toCenter) > 0.95f, "…et la balle part vers l'avant de la sortie");
        // Pas de nouvelle entrée immédiate : une balle sortie reste libre.
        yield return 0.2f;
        t.Check(b0.State != BallState.InPipe, "elle ne rentre pas aussitôt dans la bouche");
        ArenaEvents.BallMouth -= eh;
    }
}

public sealed class ArenaHandsNearDecorTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "main_pres_d_un_decor_contour_et_main_dans_le_decor";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        var (p, d) = ArenaTestKit.Spawn(t, Team.Orange, new Vector3(-6.5f, 0, 0f));
        var near = new List<int>();
        Action<Player, int> h = (pl, hand) => { if (pl == p) near.Add(hand); };
        GameEvents.DecorHandNear += h;
        yield return 0.3f;
        t.Check(near.Count == 0, "mains loin des décors : aucun contour");
        d.RightHand = new Vector3(-5.5f, 1.0f, 0f);          // 10 cm du pan de bois
        yield return 0.2f;
        t.Check(near.Count == 1 && near[0] == 1, "main droite à 10 cm : DecorHandNear(1)");
        t.Check(!a.Safety!.HandInDecor(p, 1), "à 10 cm : pas encore dans le décor");
        d.RightHand = new Vector3(-5.2f, 1.0f, 0f);          // dans le pan
        yield return 0.2f;
        t.Check(a.Safety.HandInDecor(p, 1), "main dans le pan de bois : désactivée");
        GameEvents.DecorHandNear -= h;
    }
}

public sealed class ArenaVisualsFallbackTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "visuels_de_secours_et_environnement";
    public IEnumerable Run(TestContext t)
    {
        var a = t.BuildArena();
        yield return null;
        int meshes = 0;
        void Count(Node n) { foreach (var c in n.GetChildren()) { if (c is MeshInstance3D) meshes++; Count(c); } }
        Count(a);
        t.Check(meshes >= 3, $"des visuels existent ({meshes} maillages)");
        // Vrais glb Blender : 42 maillages pour l'arène seule ; budget Quest < 100 appels de dessin pour toute la scène, on en réserve ~40 aux joueurs, balles, HUD et FX.
        t.Check(meshes <= 60, $"budget d'appels de dessin tenu ({meshes} maillages)");
        t.Check(a.LiftPlatform("monte_charge_orange") != null && a.LiftPlatform("monte_charge_bleu") != null, "plateformes des monte-charges");
        t.Check(a.FallbackModels.Count + a.LoadedModels.Count >= 20, "chaque élément a son visuel (glb ou secours)");

        var m = new Main();
        Lots.SetupEnvironment(m);
        int lights = 0, envs = 0;
        foreach (var c in m.GetChildren()) { if (c is DirectionalLight3D l) { lights++; t.Check(l.ShadowEnabled == !Main.VrActive, "ombres seulement hors casque"); } if (c is WorldEnvironment w) { envs++; t.Check(w.Environment != null && !w.Environment.SsaoEnabled && !w.Environment.GlowEnabled, "pas de SSAO ni de glow"); } }
        t.Check(lights == 1 && envs == 1, "une seule lumière directionnelle et un WorldEnvironment");
        m.Free();
    }
}
