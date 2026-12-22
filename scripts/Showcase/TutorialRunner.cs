using System;
using Godot;

namespace EvaArene;

/// <summary>Atelier sur la ligne de départ. Le joueur peut recommencer ou passer, sans limite de temps.</summary>
public partial class TutorialRunner : Node3D
{
    public event Action? Finished;
    public int Step { get; private set; }
    internal bool CurveOnly { get; set; }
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
    ExerciseGuide guide = null!;
    bool previousRetry, previousSkip, previousPass;
    Ball? ball;
    Label3D hint = null!;
    Vector3 spot;
    bool caught, success, released, validArc;
    static readonly string[] cues = { "prendre","lancer","attraper","renvoyer","devier","changer","passer","effet" };
    int said=-1;
    int pivotHint;
    double pivotSince;
    double next, thrown;
    bool Arcade => human.Arcade;

    public override void _Ready()
    {
        game = Main.Instance!;
        if (CurveOnly) Step=ExerciseGuide.Count-1;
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
        guide = new ExerciseGuide {
            Name = "Guide", Position = center + forward * 1.48f,
            Rotation = new(0, forward.Z > 0 ? Mathf.Pi : 0, 0)
        };
        AddChild(guide);
        hint = guide.Hint;
        coach = guide.Signal;
        GameEvents.Parried += Parry;
        GameEvents.Hit += Hit;
        GameEvents.Caught += Catch;
        GameEvents.BallThrown += Throw;
        Retry();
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
        success = released = caught = validArc = false;
        pivotHint=0;
        pivotSince=GameClock.Now;
        human.Turn.Cancel();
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
        if (Step==7)
        {
            // Le coéquipier occupait cette cible au poste précédent.
            mate.Teleport(mateOriginal.Origin);
            dummy.Teleport(teachingPose.Origin);
            dummy.SetButtons(false,false,false,false);
        }
        if (Step < 2 || Step >= 5) Serve();
    }

    public void Advance(bool skipped = false)
    {
        if (Done || (!skipped && !success)) return;
        if (Step == ExerciseGuide.Count - 1)
        {
            Done = true;
            if (!skipped) Announcer.Current?.Say("bravo");
            ClearBall();
            game.Arena!.UsePracticeCourt(false);
            mate.Driver = mateDriver;
            mate.Teleport(mateOriginal.Origin);
            dummy.Driver = savedDriver;
            dummy.Teleport(original.Origin);
            foreach (var p in game.Players) { p.Visible = true; p.Invulnerable = false; p.Hearts = 2; }
            human.CounterTarget = null;
            game.Match?.EndTraining();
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
        if (victim==dummy && by==human && Step==7 && validArc) Win("Le ballon revient sur la cible !");
        if (victim == human)
        {
            coach.Text = "";
            hint.Text = Step == 4 ? (Main.HeadsetView ? "Frappe plus tôt, sans gâchette." : "Appuie plus tôt sur Espace.") : (Main.HeadsetView ? "Trop tard. Main devant toi." : "Clic droit plus tôt.");
        }
    }

    void Catch(Player p, Player? by, Ball b, bool perfect, bool pass)
    {
        if (b != ball) return;
        if (Step == 6 && p == mate && pass) { Win("Passe reçue !"); return; }
        if (p != human || Step < 2) return;
        if (Step == 4) { coach.Text = ""; caught = true; hint.Text = Main.HeadsetView ? "Garde la main ouverte pour dévier." : "Utilise Espace sans cliquer."; next = GameClock.Now + 1; return; }
        coach.Text = "";
        caught = true;
        if (Step == 2) Win("Bien reçu !");
        else hint.Text = !Main.HeadsetView ? "Clic gauche, puis relâche !" : Arcade ? "Presse et lâche l’index !" : "Lance, relâche l’index !";
    }

    void Parry(Player p, Ball b)
    {
        if (b != ball || p != human) return;
        if (Step == 4) Win("Le ballon repart.");
        else { coach.Text = ""; hint.Text = Main.HeadsetView ? "Presse l’index pour garder le ballon." : "Clic droit pour garder le ballon."; }
    }

    void Throw(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (b != ball || by != human) return;
        if (Step == 0) { Step = 1; success = false; }
        released = true;
        thrown = GameClock.Now;
        if (Step==7) validArc=b.IsLob || Mathf.Abs(b.Bend)>.01f;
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
            hint.Text = Main.HeadsetView ? "Presse la gâchette sous l’index." : "Maintiens le clic droit.";
            return;
        }
        if (Step == 6)
        {
            hint.Text = Main.HeadsetView ? "Garde l’index appuyé et presse A." : "Appuie sur F pour faire la passe.";
            return;
        }
        firstHand ??= human.HeldHand;
        if (human.HeldHand != firstHand) { Win("Le ballon a changé de main."); return; }
        if (!Main.HeadsetView) { hint.Text = "Appuie sur F pour changer de main."; return; }
        string other = human.HeldHand == HandSide.Right ? "gauche" : "droite";
        if (human.Hands[0].Origin.DistanceTo(human.Hands[1].Origin) > .32f)
            hint.Text = "Rapproche tes mains devant toi.";
        else if (!human.Grab[1 - (int)human.HeldHand]) hint.Text = $"Presse la gâchette {other}.";
        else hint.Text = human.HeldHand == HandSide.Right ? "Relâche la gâchette droite." : "Relâche la gâchette gauche.";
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
        if (!Main.HeadsetView && !Done) Keyboard();
        if (Done) return;
        double now = GameClock.Now;
        Tick(now);
        if (!Done) guide.UpdateStep(Step,human.HeldBall!=null,Main.HeadsetView && Step==7 &&
            human.Grab[(int)human.HeldHand] && human.Turn.Amount==0);
    }

    void CoachTurn(double now)
    {
        if (!Main.HeadsetView || released || success) return;
        // L'effet dépend des poignées, quelle que soit la main qui tient la balle.
        int phase=human.HeldBall==null ? 0 : human.Turn.Amount!=0 ? 3 : human.Turn.Aiming ? 2 : 1;
        if (phase!=pivotHint) { pivotHint=phase; pivotSince=now; said=-1; }
        if (said==phase || phase!=3 && now-pivotSince<.12) return;
        string key=phase switch { 0=>"effet",3=>"lache",_=>"majeur" };
        if (Announcer.Current?.Say(key)==true) said=phase;
    }

    void TeachArc(double now)
    {
        if (released)
        {
            hint.Text=validArc ? "Suis la courbe du regard." :
                Main.HeadsetView ? "Tir droit. Garde le majeur serré au lancer." : "Tir droit. Attends la vibration.";
            if (now-thrown>1.45) Retry();
            return;
        }
        if (human.HeldBall==null)
        {
            if (ball?.State==BallState.Loose) Serve();
            hint.Text=Main.HeadsetView?"Prends la balle avec la gâchette de l’index.":"Prends le ballon avec le clic droit.";
            return;
        }
        int h=(int)human.HeldHand;
        if (Main.HeadsetView && !human.HandTracked[h]) hint.Text="Ramène la main devant toi.";
        else if (Main.HeadsetView && !human.Grab[h]) hint.Text="Garde l’index appuyé.";
        else if (Main.HeadsetView)
        {
            if (human.Turn.Amount!=0)
                hint.Text=human.Turn.IsLob ? "Lob prêt. Lance en relâchant l’index !" :
                    human.Turn.Amount>0 ? "Effet à droite. Lance en relâchant l’index !" :
                    "Effet à gauche. Lance en relâchant l’index !";
            else
                hint.Text="Choisis le côté avec le majeur gauche ou droit.";
        }
        else if (human.Turn.Amount!=0)
            hint.Text="Relâche le clic gauche.";
        else if (!human.Turn.Aiming)
            hint.Text="Vise. Tiens le clic gauche et Maj.";
        else if (human.Turn.Focus!=dummy)
            hint.Text="Regarde le torse du joueur bleu.";
        else hint.Text="Tourne à gauche ou à droite avec Maj.";
    }

    void Tick(double now)
    {
        if (success) { if (now >= next) Advance(); return; }
        if (Step==7) { CoachTurn(now); TeachArc(now);return; }
        if (Main.HeadsetView && said!=Step && Announcer.Current?.Say(cues[Step])==true) said=Step;
        if (Step >= 5) { Exchange(now); return; }
        if (Step == 0)
        {
            hint.Text = !Main.HeadsetView ? "Maintiens le clic droit." : "Maintiens la gâchette sous l’index.";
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
            else if (human.HeldBall == null) hint.Text = Main.HeadsetView ? "Reprends-la avec l’index." : "Maintiens le clic droit pour la reprendre.";
            else if (!human.HandTracked[(int)human.HeldHand]) hint.Text = "Ramène la main devant toi.";
            else if (!Main.HeadsetView) hint.Text = human.Armed ? "Relâche le clic gauche." : "Vise et tiens le clic gauche.";
            else if (human.Compact && !human.Grab[(int)human.HeldHand]) hint.Text = "Presse la gâchette sous l’index.";
            else if (!human.Armed) hint.Text = Arcade ? "Vise et presse la gâchette." : "Vise et amène la main à l’épaule.";
            else if (human.LockTarget != dummy || human.LockBlocked) hint.Text = "Vise le torse jusqu’au verrouillage.";
            else if (human.Compact && human.ChargeTier < 2) hint.Text = "Cible verrouillée. Garde l’index appuyé.";
            else hint.Text = Arcade ? "Relâche la gâchette." : "Avance la main et relâche l’index.";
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
            if (human.Grab[0] || human.Grab[1] || !human.HandsActive)
            {
                hint.Text = Main.HeadsetView ? "Relâche les deux index pour recevoir." : "Relâche le clic droit avant l’envoi.";
                return;
            }
            Feed(now);
        }
        if (ball == null)
        {
            if (hint.Text == "") hint.Text = Step == 4 ? (Main.HeadsetView ? "Frappe vers la balle sans appuyer." : "Espace pour parer au signal.") : Main.HeadsetView ? "Main ouverte devant toi." : "Clic droit au signal.";
            return;
        }
        if (ball.State == BallState.Flying && ball.Target == human)
        {
            float eta = (ball.GlobalPosition.DistanceTo(human.Torso) - .45f) / 4.5f;
            if (Step == 4)
            {
                coach.Text = eta < .21f ? (Main.HeadsetView ? "FRAPPE" : "ESPACE") : "";
                hint.Text = Main.HeadsetView ? "Main ouverte, pousse vers la balle." : "Appuie sur Espace au signal.";
                return;
            }
            coach.Text = eta <= human.CatchWindow * .88f && !human.GuardOpen ? "MAINTENANT" : "";
            hint.Text = human.GuardOpen ? (Main.HeadsetView ? "Garde l’index appuyé !" : "Garde le clic droit enfoncé !") :
                eta <= human.CatchWindow * .88f ? (Main.HeadsetView ? "PRESSE L’INDEX !" : "CLIC DROIT !") : "Attends le signal…";
        }
        else if (human.HandsState == HandsState.Disarmed) hint.Text = "Trop tôt. Attends le signal.";
    }

}
