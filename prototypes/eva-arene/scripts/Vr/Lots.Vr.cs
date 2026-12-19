using Godot;

namespace EvaArene;

public static partial class Lots
{
    static partial void SetupXrImpl(Main m, ref bool vr)
    {
        vr = XrBoot.Start(m.GetViewport());
    }

    static partial void CreateHumanDriverImpl(Main m, Player p, ref IPlayerDriver? driver)
    {
        if (Main.VrActive)
        {
            var rig = new VrRig { Name = "VrRig" };
            m.AddChild(rig);
            Haptics.Bind(p, rig);
            driver = new VrDriver(rig);
        }
        else
        {
            // Sans casque : le lot 5b fournit PcDriver (clavier-souris). En attendant, un pilote immobile.
            driver = new StillDriver();
        }
    }
}

/// <summary>Pilote immobile (remplacé par PcDriver du lot 5b à l'intégration).</summary>
public sealed class StillDriver : IPlayerDriver
{
    public void Drive(Player player, double delta) { }
}
