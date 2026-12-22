using Godot;

namespace EvaArene;

/// <summary>Démarrage OpenXR (Meta Quest) : 72 Hz, sans MSAA 3D, ombres dures (pièges relevés au casque dans le prototype Lancer).</summary>
public static class XrBoot
{
    internal static bool Focused { get; private set; }
    public static OpenXRInterface? OpenXr { get; private set; }

    /// <summary>Active le rendu XR si un casque tourne. Renvoie vrai si OpenXR est initialisé.</summary>
    public static bool Start(Viewport viewport)
    {
        var xr = XRServer.FindInterface("OpenXR");
        if (xr == null || !xr.IsInitialized()) return false;
        if (OpenXr != null && OpenXr == xr && viewport.UseXR) return true;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        // Réduire la charge par œil avant la première image du viewport XR.
        if (xr is OpenXRInterface device && OS.HasFeature("android"))
            device.RenderTargetSizeMultiplier = .75;
        viewport.UseXR = true;
        // Mobile (Vulkan) : seul le tampon stéréo reçoit la densité variable.
        // Les interfaces 2D et le rendu de régie gardent leur définition native.
        if (OS.HasFeature("android"))
        {
            viewport.VrsMode=Viewport.VrsModeEnum.XR;
            viewport.VrsUpdateMode=Viewport.VrsUpdateModeEnum.Once;
        }
        // Pas de MSAA 3D (le GPU du Quest 2 tombait à 52 i/s) ; ombres dures, atlas réduit.
        viewport.Msaa3D = Viewport.Msaa.Disabled;
        RenderingServer.DirectionalShadowAtlasSetSize(1024, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.Hard);
        OpenXr = xr as OpenXRInterface;
        if (OpenXr != null)
        {
            OpenXr.SessionBegun += OnSessionBegun;
            OpenXr.SessionFocussed += () => Focused=true;
            OpenXr.SessionVisible += () => Focused=false;
            OpenXr.SessionStopping += () => Focused=false;
            OpenXr.SessionLossPending += () => Focused=false;
            OpenXr.PoseRecentered += () => GD.Print("[Vr] recentrage demandé par le casque");
        }
        GD.Print($"[Vr] OpenXR actif, vue {xr.GetRenderTargetSize()}, VRS {viewport.VrsMode}");
        return true;
    }

    static void OnSessionBegun()
    {
        if (OpenXr == null) return;
        // Le Quest 2 démarre à 90 Hz que le GPU ne tient pas : on demande 72 Hz et la physique suit.
        bool to72 = OpenXr.GetAvailableDisplayRefreshRates().Contains(72f);
        if (to72) OpenXr.DisplayRefreshRate = 72f;
        float rate = to72 ? 72f : OpenXr.DisplayRefreshRate;
        if (rate > 30f) Engine.PhysicsTicksPerSecond = Mathf.RoundToInt(rate);
        GD.Print($"[Vr] Session OpenXR : {rate:0} Hz");
    }

    /// <summary>Taille de l'espace de jeu du casque (Stage), (0,0) si inconnue.</summary>
    public static Vector2 PlayAreaSize()
    {
        var a = OpenXr?.GetPlayArea();
        return a != null && a.Length >= 2 ? new Vector2(Mathf.Abs(a[0].X - a[1].X), Mathf.Abs(a[0].Y - a[1].Y)) : Vector2.Zero;
    }
}
