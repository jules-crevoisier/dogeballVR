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
    Ball? ball;
    Label3D title = null!, hint = null!;
    Vector3 spot;
    bool caught, success, released;
    double next, thrown;
    bool Arcade => human.Arcade;

    public override void _Ready()
    {
        game = Main.Instance!;
        human = game.Human!;
        dummy = game.Players.Find(p => p.Team != human.Team)!;
        var mark = game.Arena!.StartMark(human.Team, human.Slot);
        Vector3 forward = mark.Z < 0 ? Vector3.Back : Vector3.Forward;
        var center = mark + Vector3.Up * Mathf.Clamp(human.HeadPos.Y, 1.15f, 2.1f);
        savedDriver = dummy.Driver;
        original = dummy.Head;
        dummy.Driver = null;
        var pose = new Transform3D(Basis.LookingAt(-forward,Vector3.Up),
            mark + forward * Tuning.C.Tuto.TargetDistance + Vector3.Up * dummy.StandingHeight);
        var hand = pose.Translated(-forward * .32f - Vector3.Up * .38f);
        dummy.SetPose(pose,hand,hand,1);
        dummy.SetPose(pose,hand,hand,1); // vitesse de départ nulle
        dummy.SetButtons(false,false,false,false);
        foreach (var p in game.Players)
            if (p != human && p != dummy) { p.Visible = false; p.Invulnerable = true; }
        spot = center + forward * .63f - Vector3.Up * .29f;
        title = Label(center + forward * 1.48f + Vector3.Up * .48f, 64, Colors.White);
        hint = Label(center + forward * 1.48f + Vector3.Up * .34f, 46, new Color("deff49"));
        Label(center + forward * 1.48f - Vector3.Up * .39f, 36, Colors.White).Text =
            "Y   Refaire    /    A   Passer    /    Stick gauche   Pause";
        GameEvents.Hit += Hit;
        GameEvents.Caught += Catch;
        GameEvents.BallThrown += Throw;
        Retry();
    }

    Label3D Label(Vector3 point, int size, Color tint)
    {
        var label = new Label3D { FontSize = size, PixelSize = .00135f, OutlineSize = 12, NoDepthTest = true,
            Modulate = tint, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Position = point };
        if (size==64) label.Font=GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf");
        AddChild(label);
        return label;
    }

    public override void _ExitTree()
    {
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
        if (Step < 2) Serve();
    }

    public void Advance(bool skipped = false)
    {
        if (Done || (!skipped && !success)) return;
        if (Step == 3)
        {
            Done = true;
            ClearBall();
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
        hint.Text = message;
        next = GameClock.Now + .85;
    }

    void Hit(Player victim, Player? by, Ball b, Vector3 pos)
    {
        if (b != ball) return;
        victim.Hearts = 2;
        if (victim == dummy && by == human && Step == 1) Win("Cible touchée !");
        if (victim == human) hint.Text = "Trop tard. Présente la main devant toi.";
    }

    void Catch(Player p, Player? by, Ball b, bool perfect, bool pass)
    {
        if (b != ball || p != human || Step < 2) return;
        caught = true;
        if (Step == 2) Win("Attrapée ! Prochain exercice, renvoie-la.");
        else hint.Text = Arcade ? "Gâchette, puis relâche !" : "Renvoie-la maintenant !";
    }

    void Throw(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (b != ball || by != human) return;
        if (Step == 0) { Step = 1; success = false; }
        released = true;
        thrown = GameClock.Now;
        if (Step == 3 && counter) Win("Contre réussi ! Retour au lobby.");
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

    public override void _PhysicsProcess(double delta)
    {
        if (Done) return;
        double now = GameClock.Now;
        if (success) { if (now >= next) Advance(); return; }
        if (Step == 0)
        {
            title.Text = "1 / 4    Prends la balle devant toi";
            hint.Text = Arcade ? "Serre la poignée." : "Serre la poignée et garde-la enfoncée.";
            if (human.HeldBall == ball && ball != null) { success = true; Advance(); }
            return;
        }
        if (Step == 1)
        {
            title.Text = "2 / 4    Touche la cible bleue";
            if (released)
            {
                hint.Text = "Tir en cours…";
                if (now - thrown > 1.6) { Serve(); hint.Text = "Raté. Reprends la balle."; }
            }
            else if (human.HeldBall == null) hint.Text = "Reprends la balle avec la poignée.";
            else if (!human.HandTracked[(int)human.HeldHand]) hint.Text = "Replace la main dans le champ du casque.";
            else if (!human.Armed) hint.Text = Arcade ? "Regarde la cible et tiens la gâchette." : "Regarde la cible. Main près de l’épaule.";
            else if (human.LockTarget != dummy || human.LockBlocked) hint.Text = "Vise le torse jusqu’au verrouillage.";
            else hint.Text = $"Charge {human.ChargeTier}   /   " + (Arcade ? "Relâche la gâchette." : "Avance la main et relâche la poignée.");
            return;
        }
        title.Text = Step == 2 ? "3 / 4    Catch  •  serre et garde" : "4 / 4    Attrape et renvoie vite";
        if (caught)
        {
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
        if (ball == null) { if (hint.Text == "") hint.Text = "Main ouverte devant toi. Attends le signal."; return; }
        if (ball.State == BallState.Flying && ball.Target == human)
        {
            float eta = (ball.GlobalPosition.DistanceTo(human.Torso) - .45f) / 4.5f;
            hint.Text = human.GuardOpen ? "Garde la poignée serrée !" :
                eta <= Tuning.C.Defense.Window * (Arcade ? 1f : .78f) ? "SERRE LA POIGNÉE !" : "Attends… Frappe main ouverte pour parer";
        }
        else if (human.HandsState == HandsState.Disarmed) hint.Text = "Trop tôt. Attends le signal.";
    }

}
