using Godot;

namespace EvaArene;

public static partial class Lots
{
    static partial void SetupXrImpl(Main m, ref bool vr)
    {
        vr = XrBoot.Start(m.GetViewport());
        if (vr)
        {
            // Espace de jeu plus petit qu'un quart d'arène : petit espace par défaut.
            var size = XrBoot.PlayAreaSize();
            var t = Tuning.C.Vr;
            ShowcaseSettings.Physical = !Main.Flags.Contains("salon");
            if (size.X < t.SalonAreaMinX || size.Y < t.SalonAreaMinZ) Main.Salon = true;
        }
    }

    static partial void CreateHumanDriverImpl(Main m, Player p, ref IPlayerDriver? driver)
    {
        if (Main.VrActive)
        {
            var rig = new VrRig { Name = "VrRig" };
            m.AddChild(rig);
            Haptics.Bind(p, rig);
            driver = new VrDriver(rig);
            m.AddChild(new VrGlue { Name = "VrGlue", Rig = rig, Wearer = p });
        }
        else
        {
            // Sans casque : clavier-souris (PcDriver est un Node : il lit les entrées et porte la caméra).
            var pc = new PcDriver { Name = "PcDriver" };
            m.AddChild(pc);
            driver = pc;
        }
    }
}
