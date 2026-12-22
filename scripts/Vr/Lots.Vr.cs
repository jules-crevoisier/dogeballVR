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
            if (!Main.Restarting) ShowcaseSettings.Physical = !Main.Flags.Contains("salon");
            if (size.X < t.SalonAreaMinX || size.Y < t.SalonAreaMinZ) Main.Salon = true;
        }
    }

    static partial void CreateHumanDriverImpl(Main m, Player p, ref IPlayerDriver? driver)
    {
        // Le banc d'essai remplace uniquement les capteurs, jamais le pilote de jeu.
        if (Main.VrActive || Main.OfflineRig || (RoomClient.Pending != null && Main.SimulatedHeadset))
        {
            var rig = new VrRig { Name = "VrRig", Simulated = !Main.VrActive };
            m.AddChild(rig);
            if (RoomClient.Pending is { } seat && seat.eyeLevel>0)
                rig.SetStartHeight(seat.eyeLevel);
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
