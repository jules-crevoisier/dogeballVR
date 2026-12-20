using System;
using Godot;

namespace EvaArene;

/// <summary>Atelier sur la ligne de départ. Le joueur peut recommencer ou passer, sans limite de temps.</summary>
public partial class TutorialRunner : Node3D
{
    public event Action? Finished;
    public int Step { get; private set; }
    public bool Done { get; private set; }
    Player human = null!, dummy = null!;
    Main game = null!;
    IPlayerDriver? savedDriver;
    Transform3D original;
    Player mate = null!;
    IPlayerDriver? mateDriver;
    Transform3D mateOriginal, teachingPose;
    HandSide? firstHand;
    Label3D coach = null!;
    Label3D controls = null!;
    bool previousRetry, previousSkip, previousPass;
    Ball? ball;
    Label3D title = null!, hint = null!;
    readonly ShaderMaterial[] progress = new ShaderMaterial[7];
    int shownStep = -1;
    Vector3 spot;
    bool caught, success, released;
    double next, thrown;
    bool Arcade => human.Arcade;

    public override void _Ready()
    {
        game = Main.Instance!;
        game.Arena!.UsePracticeCourt(true);
        AddChild(new PracticeCourt { Name = "Atelier" });
        human = game.Human!;
        mate = game.Players.Find(p => p.Team == human.Team && p != human)!;
        mateDriver = mate.Driver;
        mateOriginal = mate.Head;
        mate.Driver = null;
        dummy = game.Players.Find(p => p.Team != human.Team)!;
        var mark = game.Arena!.StartMark(human.Team, human.Slot);
        Vector3 forward = mark.Z < 0 ? Vector3.Back : Vector3.Forward;
        if (human.Driver is PcDriver pc && !pc.Manual)
        {
            pc.Yaw = forward.Z > 0 ? Mathf.Pi : 0;
            pc.Pitch = 0;
        }
        var center = mark + Vector3.Up * Mathf.Clamp(human.HeadPos.Y, 1.15f, 2.1f);
        savedDriver = dummy.Driver;
        original = dummy.Head;
        dummy.Driver = null;
        var pose = new Transform3D(Basis.LookingAt(-forward,Vector3.Up),
            mark + forward * Tuning.C.Tuto.TargetDistance + Vector3.Up * dummy.StandingHeight);
        teachingPose = pose;
        var hand = pose.Translated(-forward * .32f - Vector3.Up * .38f);
        dummy.SetPose(pose,hand.Translated(-pose.Basis.X*.19f),hand.Translated(pose.Basis.X*.19f),1);
        dummy.SetPose(pose,hand.Translated(-pose.Basis.X*.19f),hand.Translated(pose.Basis.X*.19f),1); // vitesse de départ nulle
        dummy.SetButtons(false,false,false,false);
        foreach (var p in game.Players)
            if (p != human && p != dummy) { p.Visible = false; p.Invulnerable = true; }
        spot = center + forward * .63f - Vector3.Up * .29f;
        var board = new Node3D {
            Name = "Guide", Position = center + forward * 1.48f,
            Rotation = new(0, forward.Z > 0 ? Mathf.Pi : 0, 0)
        };
        AddChild(board);
        ArenaUi.Plate(board, new(1.65f, .434f), new(0, .475f, -.012f), ArenaUi.Ink, 0, 7);
        for (int i = 0; i < progress.Length; i++)
            progress[i] = (ShaderMaterial)ArenaUi.Plate(board, new(.194f, .017f),
                new((i - 3f) * .214f, .634f, 0), ArenaUi.Soft, 4, 8).MaterialOverride;
        title = ArenaUi.Text(board, "", new(0, .538f, 0), .096f, Colors.White, true, 9);
        hint = ArenaUi.Text(board, "", new(0, .422f, 0), .055f, ArenaUi.Lime, false, 9);
        hint.Name = "Consigne";
        controls = ArenaUi.Text(board, "", new(0, .318f, 0), .043f, ArenaUi.Soft, false, 9);
        coach = ArenaUi.Text(board, "", new(0, .136f, 0), .072f, ArenaUi.Lime, true, 10);
        coach.Name = "Signal";
        coach.OutlineSize = 14;
        coach.OutlineModulate = ArenaUi.Ink;
        coach.OutlineRenderPriority = 9;
        GameEvents.Parried += Parry;
        GameEvents.Hit += Hit;
        GameEvents.Caught += Catch;
        GameEvents.BallThrown += Throw;
        Retry();
    }

    void ShowStep()
    {
        if (shownStep == Step) return;
        shownStep = Step;
        title.Text = Step switch {
            0 => "01    PRENDS LA BALLE",
            1 => "02    TOUCHE LA CIBLE BLEUE",
            2 => "03    ATTRAPE LA BALLE",
            3 => "04    ATTRAPE ET RENVOIE",
            4 => "05    DÉVIE LA BALLE",
            5 => "06    CHANGE DE MAIN",
            _ => "07    PASSE À TON ÉQUIPIER"
        };
        controls.Text = Main.VrActive ? Step == 6 ? "Y   Refaire       A   Faire la passe       Clic stick gauche   Pause" :
            "Y   Refaire       A   Sauter l’exercice       Clic stick gauche   Pause" :
            "R   Refaire       Entrée   Passer       P   Pause";
        for (int i = 0; i < progress.Length; i++)
            progress[i].SetShaderParameter("accent", i <= Step ? ArenaUi.Lime : new Color("375068"));
    }

    public override void _ExitTree()
    {
        GameEvents.Parried -= Parry;
        GameEvents.Hit -= Hit;
        GameEvents.Caught -= Catch;
        GameEvents.BallThrown -= Throw;
    }

    void ClearBall()
    {
        if (IsInstanceValid(ball) && !ball!.IsQueuedForDeletion())
        {
            ball.EndThreat();
            ball.Despawn();
        }
        ball = null;
    }

    void Serve()
    {
        ClearBall();
        ball = Ball.Spawn(this,spot);
        ball.PlaceOnPad(spot);
        released = false;
    }

    public void Retry()
    {
        if (Done) return;
        ClearBall();
        success = released = caught = false;
        next = GameClock.Now + 1.5;
        human.Hearts = dummy.Hearts = 2;
        human.CounterTarget = null;
        hint.Text = "";
        firstHand = null;
        coach.Text = "";
        dummy.Visible = Step != 6;
        dummy.Invulnerable = Step == 6;
        mate.Visible = Step == 6;
        mate.Invulnerable = Step != 6;
        if (Step == 6)
        {
            dummy.Teleport(mateOriginal.Origin);
            var grip = teachingPose.Translated(-teachingPose.Basis.Z * .32f - Vector3.Up * .38f);
            mate.SetPose(teachingPose, grip.Translated(-teachingPose.Basis.X*.16f), grip.Translated(teachingPose.Basis.X*.16f), 1);
            mate.SetPose(teachingPose, grip.Translated(-teachingPose.Basis.X*.16f), grip.Translated(teachingPose.Basis.X*.16f), 1);
            mate.SetButtons(false, false, false, false);
        }
        if (Step < 2 || Step >= 5) Serve();
    }

    public void Advance(bool skipped = false)
    {
        if (Done || (!skipped && !success)) return;
        if (Step == progress.Length - 1)
        {
            Done = true;
            ClearBall();
            game.Arena!.UsePracticeCourt(false);
            mate.Driver = mateDriver;
            mate.Teleport(mateOriginal.Origin);
            dummy.Driver = savedDriver;
            dummy.Teleport(original.Origin);
            foreach (var p in game.Players) { p.Visible = true; p.Invulnerable = false; p.Hearts = 2; }
            human.CounterTarget = null;
            Finished?.Invoke();
            return;
        }
        Step++;
        if (Step == 1 && human.HeldBall == ball && ball != null)
        {
            success = false;
            hint.Text = "";
        }
        else Retry();
    }

    void Win(string message)
    {
        success = true;
        coach.Text = "RÉUSSI";
        hint.Text = message;
        next = GameClock.Now + .85;
    }

    void Hit(Player victim, Player? by, Ball b, Vector3 pos)
    {
        if (b != ball) return;
        victim.Hearts = 2;
        if (victim == dummy && by == human && Step == 1) Win("Cible touchée !");
        if (victim == human)
        {
            coach.Text = "";
            hint.Text = Step == 4 ? "Frappe plus tôt, sans serrer." : "Trop tard. Main devant toi.";
        }
    }

    void Catch(Player p, Player? by, Ball b, bool perfect, bool pass)
    {
        if (b != ball) return;
        if (Step == 6 && p == mate && pass) { Win("Passe reçue ! Retour au lobby."); return; }
        if (p != human || Step < 2) return;
        if (Step == 4) { coach.Text = ""; caught = true; hint.Text = "Garde la main ouverte pour dévier."; next = GameClock.Now + 1; return; }
        coach.Text = "";
        caught = true;
        if (Step == 2) Win("Bien reçu !");
        else hint.Text = Arcade ? "Gâchette, puis relâche !" : "Renvoie-la maintenant !";
    }

    void Parry(Player p, Ball b)
    {
        if (b != ball || p != human) return;
        if (Step == 4) Win("Parade réussie, la balle repart.");
        else { coach.Text = ""; hint.Text = "Parade ! Serre pour garder la balle."; }
    }

    void Throw(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (b != ball || by != human) return;
        if (Step == 0) { Step = 1; success = false; }
        released = true;
        thrown = GameClock.Now;
        if (Step == 3 && counter) Win("Contre réussi !");
    }

    // Même vol et même défense que le match. La vitesse d’exercice laisse le temps de voir le signal.
    void Feed(double now)
    {
        ClearBall();
        var origin = dummy.Torso + (human.Torso - dummy.Torso).Normalized() * .42f;
        ball = Ball.Spawn(this,origin);
        ball.State = BallState.Flying;
        ball.LastThrower = dummy;
        ball.Target = ball.ThreatVictim = human;
        ball.ThrownAt = now;
        ball.ThrowOrigin = origin;
        ball.Velocity = (human.Torso - origin).Normalized() * 4.5f;
        ball.BeginFlight(4.5f,false,HandSide.Right);
        GameEvents.RaiseThreatStarted(human,dummy);
        GameEvents.RaiseBallThrown(ball,dummy,human,0,false,false);
        next = now + 2.6;
    }

    void Exchange(double now)
    {
        if (released)
        {
            if (now - thrown > 1.7) Retry();
            return;
        }
        if (human.HeldBall == null)
        {
            if (ball?.State == BallState.Loose) Retry();
            hint.Text = Main.VrActive ? "Prends la balle avec la poignée." : "Maintiens le clic droit.";
            return;
        }
        if (Step == 6)
        {
            hint.Text = Main.VrActive ? "Garde la balle en main et appuie sur A." : "Appuie sur F pour faire la passe.";
            return;
        }
        firstHand ??= human.HeldHand;
        if (human.HeldHand != firstHand) { Win("La balle a changé de main."); return; }
        if (!Main.VrActive) { hint.Text = "Appuie sur F pour changer de main."; return; }
        string other = human.HeldHand == HandSide.Right ? "gauche" : "droite";
        if (human.Hands[0].Origin.DistanceTo(human.Hands[1].Origin) > .32f)
            hint.Text = "Rapproche tes mains devant toi.";
        else if (!human.Grip[1 - (int)human.HeldHand]) hint.Text = $"Serre la poignée {other}.";
        else hint.Text = human.HeldHand == HandSide.Right ? "Relâche la poignée droite." : "Relâche la poignée gauche.";
    }

    void Keyboard()
    {
        bool skip = Input.IsKeyPressed(Key.Enter), retry = Input.IsKeyPressed(Key.R), pass = Input.IsKeyPressed(Key.F);
        if (skip && !previousSkip) Advance(true);
        else if (retry && !previousRetry) Retry();
        else if (pass && !previousPass && human.HeldBall != null && !success)
        {
            if (Step == 6) human.PassToMate();
            else if (Step == 5) human.GiveBall(human.HeldBall, (HandSide)(1 - (int)human.HeldHand));
        }
        previousRetry = retry; previousSkip = skip; previousPass = pass;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Main.VrActive && !Done) Keyboard();
        if (Done) return;
        double now = GameClock.Now;
        ShowStep();
        if (success) { if (now >= next) Advance(); return; }
        if (Step >= 5) { Exchange(now); return; }
        if (Step == 0)
        {
            hint.Text = !Main.VrActive ? "Maintiens le clic droit." : Arcade ? "Serre la poignée." : "Maintiens la poignée serrée.";
            if (human.HeldBall == ball && ball != null) { success = true; Advance(); }
            return;
        }
        if (Step == 1)
        {
            if (ball != null && ball.State == BallState.Loose && !released) Serve();
            if (released)
            {
                hint.Text = "Tir en cours…";
                if (now - thrown > 1.6) { Serve(); hint.Text = "Raté. Reprends la balle."; }
            }
            else if (human.HeldBall == null) hint.Text = "Reprends la balle avec la poignée.";
            else if (!human.HandTracked[(int)human.HeldHand]) hint.Text = "Ramène la main devant toi.";
            else if (!Main.VrActive) hint.Text = human.Armed ? "Relâche le clic gauche." : "Vise et tiens le clic gauche.";
            else if (human.Compact && !human.Grip[(int)human.HeldHand]) hint.Text = "Vise et presse la gâchette de la main porteuse.";
            else if (!human.Armed) hint.Text = Arcade ? "Regarde la cible et tiens la gâchette." : "Vise et amène la main à l’épaule.";
            else if (human.LockTarget != dummy || human.LockBlocked) hint.Text = "Vise le torse jusqu’au verrouillage.";
            else if (human.Compact && human.ChargeTier < 2) hint.Text = "Cible verrouillée. Garde la poignée serrée pour charger.";
            else hint.Text = Arcade ? "Relâche la gâchette." : human.Compact ? "Relâche la poignée ou presse la gâchette." : "Avance la main et relâche la poignée.";
            return;
        }
        if (caught)
        {
            if (Step == 4) { if (now >= next) Retry(); return; }
            if (released || human.CounterTarget == null || now > human.CounterUntil)
            {
                Retry();
                hint.Text = "Délai dépassé. On recommence.";
            }
            return;
        }
        if (now >= next)
        {
            if (human.Grip[0] || human.Grip[1] || !human.HandsActive)
            {
                hint.Text = "Ouvre les mains pour recevoir.";
                return;
            }
            Feed(now);
        }
        if (ball == null)
        {
            if (hint.Text == "") hint.Text = Step == 4 ? (Main.VrActive ? "Frappe vers la balle sans appuyer." : "Espace pour parer au signal.") : "Main ouverte devant toi.";
            return;
        }
        if (ball.State == BallState.Flying && ball.Target == human)
        {
            float eta = (ball.GlobalPosition.DistanceTo(human.Torso) - .45f) / 4.5f;
            if (Step == 4)
            {
                coach.Text = eta < .21f ? "FRAPPE" : "";
                hint.Text = Main.VrActive ? "Main ouverte, pousse vers la balle." : "Appuie sur Espace au signal.";
                return;
            }
            coach.Text = eta <= human.CatchWindow * .88f && !human.GuardOpen ? "MAINTENANT" : "";
            hint.Text = human.GuardOpen ? (Main.VrActive ? "Garde la poignée serrée !" : "Garde le clic droit enfoncé !") :
                eta <= human.CatchWindow * .88f ? (Main.VrActive ? "SERRE LA POIGNÉE !" : "CLIC DROIT !") : "Attends le signal…";
        }
        else if (human.HandsState == HandsState.Disarmed) hint.Text = "Trop tôt. Attends le signal.";
    }

}
