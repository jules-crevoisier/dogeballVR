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
