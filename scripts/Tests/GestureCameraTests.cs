using System.Collections;
using Godot;

namespace EvaArene;

/// <summary>Régie locale avec un vrai squelette, sans ouvrir de salle réseau.</summary>
public sealed class GestureCameraTest : IAreneTest
{
    public string Suite => "cam";
    public string Name => "intercepteur_profil_coude_et_choix_des_casques";

    public IEnumerable Run(TestContext t)
    {
        BotDriver.ResetNav();
        TribuneFixture.Court(t);
        var first = t.AddPlayer(Team.Orange, Vector3.Zero);
        var bot = t.AddPlayer(Team.Orange, new(-5, 0, 2), slot: 1);
        var second = t.AddPlayer(Team.Bleu, new(5, 0, -2));
        first.IsHuman = second.IsHuman = true;
        var avatar = AvatarBody.Create(first)!;
        var ball = Ball.Spawn(t.Root, first.HandPos(HandSide.Right));
        first.GiveBall(ball, HandSide.Right);
        var tv = new TvCamera();
        bool host = Main.Flags.Add("host"), study = Main.Flags.Add("intercepteur");
        try { t.Root.AddChild(tv); }
        finally
        {
            if (host) Main.Flags.Remove("host");
            if (study) Main.Flags.Remove("intercepteur");
        }
        const float dt = 1f/72;
        void Steps(int frames)
        {
            for (int i = 0; i < frames; i++) tv._PhysicsProcess(dt);
        }
        avatar.Refresh(dt);
        Steps(1);
        Vector3 eye = tv.GlobalPosition;
        t.Check(tv.Subject == first && (eye-first.HeadPos).Normalized().Dot(first.Head.Basis.X) > .90f,
            "profil du bras droit au premier plan");
        // Un robot traverse la ligne de vue du coude sans collision Decor.
        var elbow = avatar.ElbowPosition(1);
        var crossing = eye.Lerp(elbow, .5f);
        bot.Teleport(crossing);
        Steps(3);
        t.Check(tv.GlobalPosition.DistanceTo(eye) < .02f, "pas de coupe sur un masque très bref");
        Steps(24);
        var closest = Geometry3D.GetClosestPointToSegment(crossing, tv.GlobalPosition, elbow);
        t.Check(closest.DistanceTo(crossing) > .20f, "le robot au premier plan dégage le coude");
        bot.Teleport(new(-5, 1.7f, 2));
        Steps(115);
        t.Check(tv.GlobalPosition.DistanceTo(eye) < .10f, "retour temporisé au profil initial");
        first.GiveBall(ball, HandSide.Left);
        Steps(12);
        eye = tv.GlobalPosition;
        t.Check((eye-first.HeadPos).Normalized().Dot(first.Head.Basis.X) < -.90f, "profil gauche après transfert");
        first.DropBall();
        first.SetPose(new Transform3D(Basis.Identity, first.HeadPos), first.Hands[0], first.Hands[1], dt);
        Steps(26);
        t.Check(tv.GlobalPosition.DistanceTo(eye) < .02f, "axe conservé après le lâcher si la tête pivote");

        var unchanged = second.Head;
        tv._UnhandledKeyInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Key2 });
        Steps(1);
        t.Check(tv.Subject == second && second.Head == unchanged, "touche 2 pour J2 sans déplacer le casque");
        tv._UnhandledKeyInput(new InputEventKey { Pressed = true, Keycode = Key.Kp3 });
        Steps(1);
        t.Check(tv.Subject == second, "J3 est un bot, le cadrage reste sur J2");
        tv._UnhandledKeyInput(new InputEventKey { Pressed = true, Keycode = Key.Kp1 });
        Steps(1);
        t.Check(tv.Subject == first, "sélection au pavé numérique");
        first.IsHuman = false;
        Steps(1);
        t.Check(tv.Subject == second, "reprendre le casque restant après une déconnexion");
        second.IsHuman = false;
        Steps(1);
        t.Check(tv.Subject == null && tv.Shot == TvShot.Overview, "panorama sans casque");
        BotDriver.ResetNav();
        yield break;
    }
}
