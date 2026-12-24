using System.Collections;
using Godot;

namespace EvaArene;

// Tests du lot 6 (suite « fx ») : effets, sons, annonceur, HUD. Aucun ne dépend d'un rendu : ils vérifient les objets créés et les compteurs.

public sealed class FxSonsChargeables : IAreneTest
{
    public string Suite => "fx";
    public string Name => "sons et voix chargeables";
    public IEnumerable Run(TestContext t)
    {
        foreach (var s in AudioBank.Sfx) t.Check(AudioBank.Get(s) != null, $"son manquant : {s}");
        foreach (var v in AudioBank.Voices) t.Check(AudioBank.Voice(v) != null, $"voix manquante : {v}");
        t.Check(Announcer.VoiceKey("manche3") == "manche_3", "clé « manche3 » mal normalisée");
        yield return null;
    }
}

public sealed class FxBalleEtPaliers : IAreneTest
{
    public string Suite => "fx";
    public string Name => "effets de balle par palier";
    public IEnumerable Run(TestContext t)
    {
        t.Root.AddChild(new FxDirector());
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        var fx = BallFx.Attach(ball);
        yield return null;
        t.Check(fx.Trail != null && fx.Rings[0] != null && fx.Rings[1] != null && fx.Flame != null && fx.Padlock != null, "parties de la balle manquantes");
        t.Check(BallFx.Of(ball) == fx, "BallFx.Of ne retrouve pas la présentation");
        for (int tier = 0; tier <= 3; tier++)
        {
            ball.Tier = tier; ball.State = BallState.Flying; ball.Velocity = new Vector3(20, 0, 0);
            yield return null; yield return null;
        }
        t.Check(fx.Tier == 3, $"palier montré {fx.Tier} au lieu de 3");
        fx.Freeze(0.08f);
        t.Check(fx.IsFrozen, "arrêt sur image non actif");
        yield return 0.2f;
        t.Check(!fx.IsFrozen, "arrêt sur image jamais terminé");
    }
}

public sealed class FxVerrouEtMenace : IAreneTest
{
    public string Suite => "fx";
    public string Name => "cercle de verrou et alerte de menace";
    public IEnumerable Run(TestContext t)
    {
        var d = new FxDirector(); t.Root.AddChild(d);
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0)); a.IsHuman = true;
        var b = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        yield return null;
        // Le Player réel (lot combat) fait retomber un verrou non armé : on fige sa logique pour ne tester que le rendu du FxDirector.
        a.SetProcess(false); a.SetPhysicsProcess(false);
        t.Check(!d.LockCircleVisible(a), "cercle visible sans cible");
        a.LockTarget = b; a.LockBlocked = false;
        foreach (var step in t.NextDisplay()) yield return step;
        t.Check(d.LockCircleVisible(a) && !d.LockCircleBlocked(a), "cercle de verrou normal absent");
        a.LockBlocked = true;
        foreach (var step in t.NextDisplay()) yield return step;
        t.Check(d.LockCircleBlocked(a), "cercle gris barré absent quand bloqué");
        a.LockTarget = null;
        foreach (var step in t.NextDisplay()) yield return step;
        t.Check(!d.LockCircleVisible(a), "cercle encore visible sans cible");
        GameEvents.RaiseThreatStarted(a, b);
        yield return null;
        t.Check(d.ThreatCount == 1, "alerte de menace non créée chez l'humain");
        GameEvents.RaiseThreatStarted(b, a);
        t.Check(d.ThreatCount == 1, "alerte créée chez un bot");
        GameEvents.RaiseThreatEnded(a, b);
        t.Check(d.ThreatCount == 0, "alerte non retirée");
    }
}

public sealed class FxImpactsEtPeinture : IAreneTest
{
    public string Suite => "fx";
    public string Name => "impacts, peinture bornée et vidée par manche";
    public IEnumerable Run(TestContext t)
    {
        var d = new FxDirector(); t.Root.AddChild(d);
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0));
        var b = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        var fx = BallFx.Attach(ball);
        yield return null;
        GameEvents.RaiseHit(b, a, ball, new Vector3(3, 1.2f, 0));
        t.Check(d.ImpactCount == 1, "impact non compté");
        t.Check(fx.IsFrozen, "balle non figée à l'impact");
        for (int i = 0; i < 40; i++) GameEvents.RaiseKnockedOut(b, a);
        yield return null;
        t.Check(d.Paints.Count > 0 && d.Paints.Count <= FxDirector.MaxPaints, $"peinture hors borne : {d.Paints.Count}");
        GameEvents.RaiseRoundStarted(2);
        t.Check(d.Paints.Count == 0, "peinture gardée après le début de manche");
        yield return 0.5f;
    }
}

public sealed class FxBandeauxEtEffets : IAreneTest
{
    public string Suite => "fx";
    public string Name => "bandeaux, étoiles, explosion, bouclier, fondu";
    public IEnumerable Run(TestContext t)
    {
        var d = new FxDirector(); t.Root.AddChild(d);
        t.Root.AddChild(new RoundHud());
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0)); a.IsHuman = true;
        var b = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        yield return null;
        GameEvents.RaiseCounterHit(a, b);
        GameEvents.RaiseAnnounce("contre");
        t.Check(d.BannerLog.FindAll(s => s == "CONTRE !").Count == 1, "bandeau CONTRE absent ou répété");
        GameEvents.RaiseCaught(a, b, ball, true, false);
        GameEvents.RaiseAnnounce("double");
        GameEvents.RaiseCountdownTick(3);
        GameEvents.RaiseCountdownTick(0);
        GameEvents.RaiseRoundStarted(1);
        t.Check(d.BannerLog.Contains("PARFAIT !") && d.BannerLog.Contains("DOUBLÉ !"), "bandeaux PARFAIT/DOUBLÉ absents");
        t.Check(d.BannerLog.Contains("3") && d.BannerLog.Contains("GO !") && d.BannerLog.Contains("MANCHE 1"), "compte à rebours ou manche absents");
        GameEvents.RaiseStunned(b, 1f);
        GameEvents.RaiseBombExploded(new Vector3(0, 0, 0), Team.Orange);
        GameEvents.RaiseShieldBlocked(a, ball);
        GameEvents.RaiseFadeRequested(a, 0.6f);
        yield return null; yield return null;
        t.Check(d.StarCount == 1 && d.ExplosionCount == 1 && d.ShieldCount == 1, "étoiles/explosion/bouclier non comptés");
        t.Check(d.FadeActive, "fondu non actif");
        t.Check(d.BannerLog.Contains("BOMBE !"), "bandeau BOMBE absent");
        yield return 1.0f;
        t.Check(!d.FadeActive, "fondu jamais terminé");
    }
}

public sealed class FxMontreEtTableau : IAreneTest
{
    public string Suite => "fx";
    public string Name => "montre au poignet et tableau des scores";
    public IEnumerable Run(TestContext t)
    {
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0)); a.IsHuman = true;
        var w = new WatchHud { Wearer = a }; t.Root.AddChild(w);
        var sb = new Scoreboard(); t.Root.AddChild(sb);
        a.Hearts = 1; a.CatchReady01 = 0.5f; a.WatchItem = ItemKind.Bomb; a.RunningCut = true;
        foreach (var step in t.NextDisplay()) yield return step;
        t.Check(w.HeartsFilled == 1, $"cœurs pleins {w.HeartsFilled} au lieu de 1");
        t.Check(w.ItemLabel.Text == "BOMBE", "objet de la montre non affiché");
        t.Check(w.WalkVisible, "« On marche ! » absent");
        a.RunningCut = false; a.Hearts = 2; a.WatchItem = ItemKind.None;
        foreach (var step in t.NextDisplay()) yield return step;
        t.Check(!w.WalkVisible && w.HeartsFilled == 2 && w.ItemLabel.Text == "", "montre non remise à jour");
        t.Check(Scoreboard.Clock(61.2f) == "1:02" && Scoreboard.Clock(-3f) == "0:00", "format du chrono");
        t.Near(sb.Position.Y, 4f, 0.01f, "hauteur du tableau");
        t.Near(sb.Position.Z, -7f, 0.01f, "profondeur du tableau");
        t.Check(sb.TimeLabel.Text.Length > 0, "chrono du tableau vide");
        // Un seul tableau au casque : le tableau physique est réservé à la TV, le joueur garde son bandeau.
        t.Check(sb.TimeLabel.Layers == Scoreboard.TvOnlyLayer, "tableau physique hors de la couche TV");
        var cam = new Camera3D(); Scoreboard.HideFrom(cam);
        t.Check((cam.CullMask & Scoreboard.TvOnlyLayer) == 0 && (cam.CullMask & 1u) != 0, "caméra du joueur voit encore le tableau");
        cam.Free();
        // Coque des robots aux couleurs d'équipe : au moins la moitié de la teinte d'équipe sur le blanc.
        var coque = AvatarBody.RobotMaterial(new StandardMaterial3D { ResourceName = "Porcelaine", AlbedoColor = Colors.White }, Team.Bleu);
        t.Check(coque.AlbedoColor.R < 0.65f, $"coque bleue trop blanche ({coque.AlbedoColor})");
    }
}

public sealed class FxMomentsWaouh : IAreneTest
{
    public string Suite => "fx";
    public string Name => "impact, parfaite, contre et KO : effets créés";
    public IEnumerable Run(TestContext t)
    {
        var d = new FxDirector(); t.Root.AddChild(d);
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0));
        var b = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        yield return null;
        GameEvents.RaiseHit(b, a, ball, new Vector3(3, 1.2f, 0));
        t.Check(d.ImpactCount == 1 && d.FlashCount >= 2, "flash de hit-stop (balle + avatar) absent");
        GameEvents.RaiseKnockedOut(b, a);
        t.Check(d.KoMomentCount == 1, "moment KO absent");
        GameEvents.RaiseCounterHit(a, b);
        t.Check(d.CounterMomentCount == 1, "moment contre absent");
        yield return 0.05f;
        t.Check(d.GetChildCount() > 4, "effets non créés");
        yield return 2.2f;
    }
}

public sealed class FxGagsCanardsEtTaches : IAreneTest
{
    public string Suite => "fx";
    public string Name => "gags : canards-trophées, onomatopées, taches sur les murs";
    public IEnumerable Run(TestContext t)
    {
        var g = new Gags(); t.Root.AddChild(g);
        var a = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0));
        var b = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        var ball = Ball.Spawn(t.Root, new Vector3(0, 1.5f, 0));
        var avB = AvatarBody.Create(b);
        yield return null;
        // Trois K.O. de a sur b : trois canards sur la tête de a, aucun sur b.
        for (int i = 0; i < 3; i++) GameEvents.RaiseKnockedOut(b, a);
        yield return null;
        t.Check(g.TrophiesOf(a) == 3, $"a devrait porter 3 canards, en porte {g.TrophiesOf(a)}");
        t.Check(g.TrophiesOf(b) == 0, "la victime ne gagne pas de canard");
        // Tête-baudruche de la victime : elle gonfle et le corps reste opaque le temps du gag.
        yield return 0.3f;
        if (avB != null)
        {
            t.Check(avB.HeadInflate > 1.3f, $"la tête de la victime n'a pas gonflé ({avB.HeadInflate})");
            t.Check(avB.HoldSolid, "la victime doit rester opaque pendant le gonflement");
        }
        t.Check(Gags.StackTop(a) > 0.3f, "les étiquettes de nom doivent passer au-dessus des canards");
        // Au-delà du plafond, le compte continue mais la pile reste bornée.
        for (int i = 0; i < Tuning.C.Gags.TrophyMax + 4; i++) GameEvents.RaiseKnockedOut(b, a);
        yield return null;
        t.Check(g.DucksShownOf(a) == Tuning.C.Gags.TrophyMax, $"pile non bornée : {g.DucksShownOf(a)} canards");
        var pile = g.GetNode<Node3D>("Canards_" + a.Name);
        t.Check(pile.GetChildCount() == 1, "la pile doit tenir en un seul MultiMesh (un appel de dessin)");
        // b met a K.O. : les canards de a s'envolent, b en gagne un.
        GameEvents.RaiseKnockedOut(a, b);
        yield return null;
        t.Check(g.TrophiesOf(a) == 0 && g.FlyAwayCount == 1, "les canards de a ne se sont pas envolés");
        t.Check(g.TrophiesOf(b) == 1, "b n'a pas gagné son canard");
        t.Check(g.DucksShownOf(a) == 0, "pile de a pas vidée");
        t.Check(g.BalloonCount >= 1, "pas de tête-baudruche au K.O.");
        // Onomatopée à la touche qui ne met pas K.O. (sauf pour le joueur qui porte le casque) ; rien sur la touche du K.O.
        b.Hearts = 1;
        GameEvents.RaiseHit(b, a, ball, new Vector3(3, 1.2f, 0));
        t.Check(g.HitWordCount == 1, "pas d'onomatopée à la touche");
        b.Hearts = 0;
        GameEvents.RaiseHit(b, a, ball, new Vector3(3, 1.2f, 0));
        t.Check(g.HitWordCount == 1, "onomatopée empilée sur le K.O.");
        b.Hearts = 1;
        Gags.ExtraViewer = b;
        GameEvents.RaiseHit(b, a, ball, new Vector3(3, 1.2f, 0));
        t.Check(g.HitWordCount == 1, "onomatopée collée au casque de la victime qui porte le casque");
        Gags.ExtraViewer = null;
        // Un casque distant (IsHuman sur le PC arbitre) n'est pas « porteur du casque » ici : la TV voit ses gags.
        b.IsHuman = true;
        t.Check(!Gags.IsViewer(b), "un humain distant ne doit pas masquer ses gags à la TV");
        b.IsHuman = false;
        // Le joueur PC en vue subjective regarde par ses yeux : rien sur sa tête.
        var pc = new PcDriver();
        var oldDriver = b.Driver;
        b.Driver = pc;
        t.Check(Gags.IsViewer(b), "le joueur PC en vue subjective doit être traité comme celui qui regarde");
        b.Driver = oldDriver;
        pc.Free();
        // Taches : mur touché vite = tache ; sol ou balle lente = rien ; nombre borné ; vidées à la manche suivante.
        ball.LastThrower = a;
        GameEvents.RaiseBallBounced(ball, new Vector3(1, 1, 0), Vector3.Left, 12f);
        t.Check(g.WallPaintCount == 1, "pas de tache sur le mur");
        GameEvents.RaiseBallBounced(ball, new Vector3(1, 0, 0), Vector3.Up, 12f);
        GameEvents.RaiseBallBounced(ball, new Vector3(1, 1, 0), Vector3.Left, 2f);
        t.Check(g.WallPaintCount == 1, "tache posée au sol ou par une balle lente");
        for (int i = 0; i < 60; i++) GameEvents.RaiseBallBounced(ball, new Vector3(1, 1, i * 0.1f), Vector3.Left, 15f);
        t.Check(g.WallPaintCount == Tuning.C.Gags.WallPaintMax, $"taches non bornées : {g.WallPaintCount}");
        GameEvents.RaiseRoundStarted(2);
        t.Check(g.WallPaintCount == 0, "taches gardées après le début de manche");
        t.Check(g.TrophiesOf(b) == 1, "les canards doivent durer tout le match");
        GameEvents.RaiseRoundStarted(1);
        t.Check(g.TrophiesOf(b) == 0, "un nouveau match doit repartir sans canard");
        t.Check(Gags.BuildDuck().GetSurfaceCount() == 1, "le canard doit tenir en un seul appel de dessin");
        // Victime en casque : elle entend sa tête-baudruche (compté), sans rien voir gonfler.
        Gags.ExtraViewer = b;
        int balloons = g.BalloonCount;
        GameEvents.RaiseKnockedOut(b, null);
        t.Check(g.BalloonCount == balloons + 1, "la victime en casque doit entendre sa tête-baudruche");
        Gags.ExtraViewer = null;
        yield return 1.5f;
        if (avB != null) t.Check(avB.HeadInflate == 1f && !avB.HoldSolid, "la tête doit revenir à la normale après le gag");
    }
}
