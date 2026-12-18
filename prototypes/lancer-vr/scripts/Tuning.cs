using Godot;

namespace LancerVR;

/// <summary>Réglages du prototype, lus dans res://config/lancer.json (valeurs par défaut si le fichier manque).</summary>
public static class Tuning
{
    // Lancer
    public static float Multiplier = 1f;
    /// <summary>
    /// 0 = droite de régression sur <see cref="RegressionMs"/>, 1 = pic de vitesse lissé (positions), 2 = vitesse du casque
    /// à l'instant du lâcher, 3 = capteurs de la manette au pic du geste (le plus rapide des <see cref="ReleaseLookbackMs"/>
    /// dernières ms : la balle part au bout du fouetté, pas au moment où la poignée finit de s'ouvrir).
    /// </summary>
    public static int Method = 3;
    public const int MethodCount = 4;
    public static float ReleaseLookbackMs = 80f;
    public static float RegressionMs = 100f;
    public static float PeakWindowMs = 110f;
    public static float SmoothMs = 40f;
    public static float MinThrowSpeed = 1.2f;
    public static float MaxThrowSpeed = 40f;
    public static float AimAssist;
    public static float AimAssistDegrees = 14f;

    // Prise
    public static float GrabOn = 0.6f;
    public static float GrabOff = 0.3f;
    /// <summary>Lâcher aussi quand la pression chute de cette fraction depuis son maximum (0 = désactivé).</summary>
    public static float ReleaseDrop = 0.3f;
    public static float NearRadius = 0.13f;
    public static float PullRange = 14f;
    public static float PullConeDegrees = 9f;
    public static float PullMaxBallSpeed = 3.5f;
    public static float PullSeconds = 0.32f;
    public static float HoldClosure = 0.5f;

    // Attrape
    public static float CatchRadius = 0.2f;
    public static float CatchBeforeMs = 1500f;
    public static float CatchAfterMs = 180f;

    // Partenaire
    public static float PartnerDistance = 6f;
    public static float PartnerDelay = 0.8f;
    public static float PartnerSpeed = 7f;
    public static float PartnerCatchRadius = 1f;
    /// <summary>0 = passes droites, 1 = variées (gauche, droite, haut, bas), 2 = en cloche.</summary>
    public static int PartnerPasses;

    // Balle
    // Ballon de handball taille 3 (règlement IHF) : 58 à 60 cm de tour, 425 à 475 g, rebond de 90 à 110 cm lâché de 2 m
    // sur une plaque d'acier, soit un coefficient de restitution d'environ 0,7.
    public static float BallRadius = 0.094f;
    public static float BallMass = 0.45f;
    public static float BallBounce = 0.7f;
    public static float BallFriction = 0.85f;
    public static float Gravity = 1f;
    /// <summary>Coefficient de traînée d'une sphère à cette vitesse (environ 0,47) ; 0 = pas d'air.</summary>
    public static float Drag = 0.47f;
    public static float AirDensity = 1.2f;
    /// <summary>Force de Magnus (effet) : 1 = coefficient de portance égal au paramètre de rotation rω/v ; 0 = pas d'effet.</summary>
    public static float Magnus = 1f;
    /// <summary>Part de la rotation de la main (poignet) transmise au ballon au lâcher.</summary>
    public static float SpinFromHand = 1f;
    /// <summary>Restitution d'un ballon qui heurte une main sans être attrapé (la main est molle).</summary>
    public static float HandBounce = 0.5f;

    public static void Load(string path = "res://config/lancer.json")
    {
        if (!FileAccess.FileExists(path)) { GD.Print("[Lancer] Pas de ", path, " : réglages par défaut"); return; }
        var json = Json.ParseString(FileAccess.GetFileAsString(path));
        if (json.VariantType != Variant.Type.Dictionary) { GD.PushWarning("[Lancer] lancer.json illisible : réglages par défaut"); return; }
        var root = json.AsGodotDictionary();

        var l = Section(root, "lancer");
        Multiplier = F(l, "multiplicateur", Multiplier);
        Method = (int)F(l, "methode", Method);
        RegressionMs = F(l, "fenetreRegressionMs", RegressionMs);
        PeakWindowMs = F(l, "fenetrePicMs", PeakWindowMs);
        SmoothMs = F(l, "lissageMs", SmoothMs);
        MinThrowSpeed = F(l, "vitesseMin", MinThrowSpeed);
        MaxThrowSpeed = F(l, "vitesseMax", MaxThrowSpeed);
        ReleaseLookbackMs = F(l, "reculPicMs", ReleaseLookbackMs);
        AimAssist = F(l, "aideVisee", AimAssist);
        AimAssistDegrees = F(l, "angleAideDegres", AimAssistDegrees);

        var p = Section(root, "prise");
        GrabOn = F(p, "seuilSerre", GrabOn);
        GrabOff = F(p, "seuilLache", GrabOff);
        ReleaseDrop = F(p, "lacherChute", ReleaseDrop);
        NearRadius = F(p, "rayonProche", NearRadius);
        PullRange = F(p, "porteeRayon", PullRange);
        PullConeDegrees = F(p, "coneRayonDegres", PullConeDegrees);
        PullMaxBallSpeed = F(p, "vitesseMaxRappel", PullMaxBallSpeed);
        PullSeconds = F(p, "dureeRappel", PullSeconds);
        HoldClosure = F(p, "fermetureTenue", HoldClosure);

        var a = Section(root, "attrape");
        CatchRadius = F(a, "rayon", CatchRadius);
        CatchBeforeMs = F(a, "fenetreAvantMs", CatchBeforeMs);
        CatchAfterMs = F(a, "fenetreApresMs", CatchAfterMs);

        var t = Section(root, "partenaire");
        PartnerDistance = F(t, "distance", PartnerDistance);
        PartnerDelay = F(t, "delaiRenvoi", PartnerDelay);
        PartnerSpeed = F(t, "vitesseRenvoi", PartnerSpeed);
        PartnerCatchRadius = F(t, "rayonAttrape", PartnerCatchRadius);
        PartnerPasses = (int)F(t, "passes", PartnerPasses);

        var b = Section(root, "balle");
        BallRadius = F(b, "rayon", BallRadius);
        BallMass = F(b, "masse", BallMass);
        BallBounce = F(b, "rebond", BallBounce);
        BallFriction = F(b, "frottement", BallFriction);
        Gravity = F(b, "gravite", Gravity);
        Drag = F(b, "trainee", Drag);
        AirDensity = F(b, "densiteAir", AirDensity);
        Magnus = F(b, "effetMagnus", Magnus);
        SpinFromHand = F(b, "effetDeLaMain", SpinFromHand);
        HandBounce = F(b, "rebondSurLaMain", HandBounce);
    }

    const string UserPath = "user://reglages-lancer.json";
    const int UserVersion = 2;

    /// <summary>Surface frontale du ballon (m²).</summary>
    public static float BallArea => Mathf.Pi * BallRadius * BallRadius;

    /// <summary>Réglages changés au casque sur le tableau : gardés d'une session à l'autre (par-dessus lancer.json).</summary>
    public static void SaveUser()
    {
        var d = new Godot.Collections.Dictionary
        {
            ["version"] = UserVersion, ["multiplicateur"] = Multiplier, ["methode"] = Method, ["lacherChute"] = ReleaseDrop,
            ["aideVisee"] = AimAssist, ["passes"] = PartnerPasses, ["vitesseRenvoi"] = PartnerSpeed,
        };
        using var f = FileAccess.Open(UserPath, FileAccess.ModeFlags.Write);
        f?.StoreString(Json.Stringify(d));
    }

    public static void LoadUser()
    {
        if (!FileAccess.FileExists(UserPath)) return;
        var json = Json.ParseString(FileAccess.GetFileAsString(UserPath));
        if (json.VariantType != Variant.Type.Dictionary) return;
        var d = json.AsGodotDictionary();
        // Réglages d'une version précédente du prototype (autres valeurs par défaut) : on repart de lancer.json.
        if ((int)F(d, "version", 0) != UserVersion) { GD.Print("[Lancer] Réglages du tableau d'une ancienne version : ignorés"); return; }
        Multiplier = F(d, "multiplicateur", Multiplier);
        Method = (int)F(d, "methode", Method);
        ReleaseDrop = F(d, "lacherChute", ReleaseDrop);
        AimAssist = F(d, "aideVisee", AimAssist);
        PartnerPasses = (int)F(d, "passes", PartnerPasses);
        PartnerSpeed = F(d, "vitesseRenvoi", PartnerSpeed);
        GD.Print("[Lancer] Réglages du tableau repris de ", UserPath);
    }

    static Godot.Collections.Dictionary Section(Godot.Collections.Dictionary root, string key) =>
        root.TryGetValue(key, out var v) && v.VariantType == Variant.Type.Dictionary ? v.AsGodotDictionary() : new Godot.Collections.Dictionary();

    static float F(Godot.Collections.Dictionary d, string key, float fallback) =>
        d.TryGetValue(key, out var v) && (v.VariantType == Variant.Type.Float || v.VariantType == Variant.Type.Int) ? (float)v.AsDouble() : fallback;
}
