using System.Collections;
using Godot;

namespace EvaArene;

public sealed class TribuneAudioTests : IAreneTest
{
    public string Suite => "fx";
    public string Name => "prise_parade_touche_panier_et_speaker";

    public IEnumerable Run(TestContext t)
    {
        var audio = new AudioDirector();
        var speaker = new Announcer();
        t.Root.AddChild(audio);
        t.Root.AddChild(speaker);
        var me = t.AddPlayer(Team.Orange, Vector3.Zero);
        var other = t.AddPlayer(Team.Bleu, new Vector3(4,0,0));
        me.IsHuman = true;
        var ball = Ball.Spawn(t.Root, me.HeadPos);
        int Count(string name) => audio.Played.TryGetValue(name, out int n) ? n : 0;
        yield return null;

        GameEvents.RaiseCaught(me, other, ball, false, false);
        GameEvents.RaiseCaught(me, other, ball, true, false);
        GameEvents.RaiseCaught(other, me, ball, true, false);
        GameEvents.RaiseParried(me, ball);
        GameEvents.RaiseAnnounce("parfait");
        t.Check(Count("h10_contre") > 0 && Count("h10_gants") == 1 && Count("h10_parade") == 1,
            "identités séparées de la prise, du blocage et de la prise parfaite");
        t.Check(speaker.Spoken.Count == 0, "pas de commentaire sur les prises, y compris à distance");

        GameEvents.RaiseHit(me, other, ball, me.HeadPos);
        t.Check(Count("h10_touche") == 0 && Count("h10_contact") == 1, "impact reçu sans confirmation de tir");
        GameEvents.RaiseHit(other, me, ball, other.HeadPos);
        t.Check(Count("h10_touche") == 1, "confirmation sèche pour le tireur");
        ball.IsLob = true;
        GameEvents.RaiseBallThrown(ball, me, null, 0, false, false);
        t.Check(Count("h10_lob") == 1 && Count("h10_effet") == 0, "le lob se distingue de la courbe");
        audio.OnBasket(me, BasketHoops.Centre(1), 1);
        t.Check(Count("h10_filet") == 1 && Count("h10_panier") == 1 && Count("foule_cri") == 1,
            "filet et réaction de la salle");
        t.Check(speaker.Spoken.Count == 1 && speaker.Spoken[0] == "panier", "premier panier annoncé");
        yield return 1.1f;
        audio.OnBasket(me, BasketHoops.Centre(1), 2);
        t.Check(Count("h10_panier") == 2 && Count("foule_cri") == 1 && !speaker.Say("contre"),
            "réaction de foule et commentaire espacés sans supprimer le signal du panier");
        GameEvents.RaiseCountdownTick(3);
        t.Check(speaker.Spoken.Count == 2 && speaker.Spoken[1] == "trois", "décompte prioritaire");
        yield return 13f;
        t.Check(!speaker.Say("panier") && speaker.Say("cinq_paniers"),
            "une nouvelle réplique est possible avant de répéter la précédente");
    }
}
