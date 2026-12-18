using System;
using Godot;
using DogeballVR.Gameplay;

namespace DogeballVR.Xr;

/// <summary>
/// Aide flottante au-dessus d'une manette : quel bouton fait quoi, d'après ce que la main peut faire maintenant
/// (balle en main, balle visée, autre main qui tient déjà la balle, main bloquée…). Retour de jules au casque (18/12) :
/// « les boutons dans le jeu on comprend pas bien ». Utilisée par le bac à sable des contrôles et par l'essai maison.
/// </summary>
public partial class ControllerHints : Node3D
{
    /// <summary>Main suivie (le nœud est son enfant).</summary>
    public HandThrower Hand { get; set; } = null!;
    /// <summary>L'autre main du joueur : une seule balle par joueur.</summary>
    public HandThrower? Other { get; set; }
    /// <summary>Texte propre à un mode (menu survolé, consigne d'exercice) ; null pour garder l'aide générique.</summary>
    public Func<HandThrower, string?>? Override { get; set; }
    /// <summary>
    /// Après ce nombre de lancers de cette main, l'aide générique (« prendre », « lancer ») s'efface et seules restent les aides
    /// de situation (balle visée, une balle à la fois, main bloquée) ; 0 = jamais.
    /// </summary>
    public int FadeAfterThrows { get; set; }

    Label3D label = null!;
    int throws;

    public override void _Ready()
    {
        Name = "Aide";
        label = new Label3D
        {
            FontSize = 26, PixelSize = 0.0005f, Font = UI.UiKit.Font, Modulate = Colors.White,
            OutlineSize = 8, OutlineModulate = new Color("141821"), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            // Au-dessus et un peu en arrière de la manette : visible en regardant sa main, pas au milieu d'une balle qui arrive.
            Position = new Vector3(0, 0.09f, 0.06f), RenderPriority = 10, FixedSize = false,
        };
        AddChild(label);
        Hand.Thrown += _ => throws++;
        Refresh();
    }

    public override void _PhysicsProcess(double delta) => Refresh();

    void Refresh()
    {
        string text = Text();
        label.Visible = text.Length > 0;
        if (label.Text != text) label.Text = text;
    }

    /// <summary>Texte affiché maintenant (vide : rien à dire).</summary>
    public string Text()
    {
        var h = Hand;
        double now = Time.GetTicksMsec() / 1000.0;
        // Aides de situation : toujours affichées.
        if (h.Hurtbox != null && h.Hurtbox.Eliminated) return "";
        if (h.HeldBall == null && h.Hurtbox != null && h.Hurtbox.CatchLock.Locked(now)) return "Main bloquée un instant\n(attrape ratée)";
        if (h.Pulling) return "La balle arrive…";
        // Seulement quand la main vide essaie de prendre : sinon l'aide resterait affichée tout le temps qu'on tient la balle.
        if (h.HeldBall == null && Other?.HeldBall != null && h.GripDown) return "Une balle à la fois :\nlance d'abord l'autre";
        if (h.HeldBall == null && h.Aimed != null) return HandThrower.HomeAssist ? "Balle visée (rayon vert) :\ngrip ou gâchette, elle vient" : "Balle visée :\ngrip pour la faire venir";
        if (Override?.Invoke(h) is { } custom) return custom;
        if (FadeAfterThrows > 0 && throws >= FadeAfterThrows) return "";
        if (h.HeldBall != null) return HandThrower.HomeAssist ? "Lance d'un geste du bras\n(lâcher sans geste : tu la gardes)" : "Bras en arrière, puis lance :\nlâche le bouton en fin de geste";
        return HandThrower.HomeAssist ? "Grip (majeur) ou gâchette : prendre\nBalle au loin : pointe-la (rayon vert)" : "Grip (majeur) : prendre\nau moment du contact";
    }

    /// <summary>Pose une aide sur chacune des deux mains.</summary>
    public static (ControllerHints left, ControllerHints right) Attach(HandThrower left, HandThrower right, int fadeAfterThrows = 0, Func<HandThrower, string?>? custom = null)
    {
        var l = new ControllerHints { Hand = left, Other = right, FadeAfterThrows = fadeAfterThrows, Override = custom };
        var r = new ControllerHints { Hand = right, Other = left, FadeAfterThrows = fadeAfterThrows, Override = custom };
        left.AddChild(l);
        right.AddChild(r);
        return (l, r);
    }
}
