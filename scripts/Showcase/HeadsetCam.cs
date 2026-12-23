using Godot;

namespace EvaArene;

/// <summary>
/// Caméra « vue casque » simulée (--cam=casque) : première personne sur la tête du joueur 0 (piloté par un bot en Spectacle),
/// champ ~90° (Tv.HeadFov), hauteur des yeux de la tête logique, lissage léger (Tv.HeadSmooth). Le corps du joueur est masqué
/// comme dans le casque ; l'interface de jeu (anneau de verrou, anneaux de charge, bannière CONTRE, montre) s'affiche pour lui car
/// Main marque le joueur 0 « IsHuman » dans ce mode. Si le joueur 0 est KO (fantôme), on suit un allié encore en jeu.
/// Sert aux vidéos de démonstration : il montre depuis le casque armer, verrouiller, contrer, mettre KO.
/// </summary>
public partial class HeadsetCam : Node3D
{
    /// <summary>Vrai si l'argument --cam=casque a été passé.</summary>
    public static bool Wanted => Main.Args.TryGetValue("cam", out var v) && (v == "casque" || v == "head");

    public Camera3D Camera { get; private set; } = null!;
    /// <summary>Joueur dont on voit par les yeux (joueur 0, ou un allié s'il est KO).</summary>
    public Player? Target { get; private set; }
    bool snap = true;

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "Casque", Fov = Tuning.C.Tv.HeadFov, Near = 0.05f, Far = 80f, Current = true };
        AddChild(Camera);
        AvatarBody.HideOwnBodyFrom(Camera);
        Scoreboard.HideFrom(Camera);
    }

    /// <summary>Joueur à suivre : le joueur 0 s'il est en jeu, sinon un allié en jeu, sinon lui quand même.</summary>
    /// <summary>Joueur dont la vue casque est filmée (null hors --cam=casque) : les effets se règlent sur lui comme sur un joueur casque.</summary>
    public static Player? Viewer { get; private set; }

    public static Player? Pick()
    {
        Player? zero = null;
        foreach (var p in Player.All) if (p.Id == 0) zero = p;
        if (zero == null || !zero.IsGhost) return zero;
        foreach (var p in Player.All) if (p.Team == zero.Team && !p.IsGhost && p != zero) return p;
        return zero;
    }

    public override void _Process(double delta)
    {
        var t = Pick();
        if (t == null) return;
        if (t != Target) { Target = t; snap = true; }
        Viewer = t;
        var head = t.Head;
        if (snap) { GlobalTransform = head; snap = false; return; }
        float k = 1f - Mathf.Exp(-(float)delta * Tuning.C.Tv.HeadSmooth);
        var q = GlobalTransform.Basis.GetRotationQuaternion().Slerp(head.Basis.GetRotationQuaternion(), k);
        GlobalTransform = new Transform3D(new Basis(q), GlobalPosition.Lerp(head.Origin, k));
    }
}
