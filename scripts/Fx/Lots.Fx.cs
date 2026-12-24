using Godot;

namespace EvaArene;

public static partial class Lots
{
    /// <summary>Lot Fx : crée audio, annonceur, effets, tableau des scores, annonces et montre de l'humain.</summary>
    static partial void SetupPresentationImpl(Main m)
    {
        var root = new Node3D { Name = "Presentation" };
        m.AddChild(root);
        root.AddChild(new AudioDirector { Name = "Audio" });
        root.AddChild(new Announcer { Name = "Annonceur" });
        root.AddChild(new FxDirector { Name = "Fx" });
        if (Tuning.C.Gags.Enabled) root.AddChild(new Gags { Name = "Gags" });
        if (Tuning.C.Can.Enabled) root.AddChild(new CanFx { Name = "Canettes" });
        if (!Main.BalconyViewer) root.AddChild(new Scoreboard { Name = "Tableau" });
        root.AddChild(new RoundHud { Name = "Annonces" });
        foreach (var p in m.Players)
            if (p.IsHuman) root.AddChild(new WatchHud { Name = "Montre", Wearer = p });
    }
}
