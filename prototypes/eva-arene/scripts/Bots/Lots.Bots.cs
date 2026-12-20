using Godot;

namespace EvaArene;

/// <summary>Branchements du lot 7 (bots, avatars, vitrine, tuto, caméra TV) sur les points d'accroche de <see cref="Lots"/>.</summary>
public static partial class Lots
{
    static partial void CreateBotDriverImpl(Main m, Player p, ref IPlayerDriver? driver)
    {
        var bot = new BotDriver(p);
        // Skill par défaut : coéquipier de l'humain = MateSkill ; autres = réglage global (la vitrine l'adapte ensuite).
        driver = bot;
    }

    static partial void CreateAvatarImpl(Main m, Player p) => AvatarBody.Create(p);

    static partial void SetupShowcaseImpl(Main m, ref bool startsMatch) 
    {
        ShowcaseDirector.Setup(m, ref startsMatch);
        if (Main.Flags.Contains("stats")) m.AddChild(new MatchStats { Name = "Stats" });
    }
}
