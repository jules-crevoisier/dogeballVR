using Godot;

namespace LancerVR;

/// <summary>Constantes du prototype (physique du ballon, seuils de prise et d'attrape), lues dans res://config/lancer.json. Rien ne se règle en jeu.</summary>
public static class Tuning
{
    // Lancer
    public static float ReleaseLookbackMs = 200f;
    public static float MinThrowSpeed = 1.2f;
    public static float MaxThrowSpeed = 40f;
    /// <summary>
    /// Poignet et doigts, que la manette ne voit pas : la main de jules mesurée à 47 km/h sur un tir appuyé (39 tirs, 18/12)
    /// donne un ballon à <see cref="StrongShotKmh"/> en vrai. Gain = vitesse réelle / vitesse de la main.
    /// </summary>
    public static float StrongHandKmh = 47f;
    public static float StrongShotKmh = 80f;
    public static float FlickGain => StrongHandKmh > 1f ? StrongShotKmh / StrongHandKmh : 1f;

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
    public static float PartnerSpeed = 11f;
    public static float PartnerCatchRadius = 0.7f;
    /// <summary>0 = passes droites, 1 = variées (gauche, droite, haut, bas), 2 = en cloche.</summary>
    public static int PartnerPasses;

    // Balle
    // Ballon de handball taille 3 (règlement IHF) : 58 à 60 cm de tour, 425 à 475 g, rebond de 90 à 110 cm lâché de 2 m
    // sur une plaque d'acier, soit un coefficient de restitution d'environ 0,7.
    public static float BallRadius = 0.094f;
    public static float BallMass = 0.45f;
    public static float BallBounce = 0.73f;
    public static float BallFriction = 0.85f;
    public static float Gravity = 1f;
    /// <summary>
    /// Coefficient de traînée du ballon à vitesse lente (sphère, environ 0,47). Au-delà de <see cref="DragFastFrom"/> m/s
    /// l'écoulement devient turbulent (crise de traînée, Re ≈ 3·10⁵ pour 19 cm) et il descend jusqu'à
    /// <see cref="DragFast"/> à <see cref="DragFastTo"/> m/s (mesures sur ballons à panneaux, NASA : 0,25). 0 = pas d'air.
    /// </summary>
    public static float Drag = 0.47f;
    public static float DragFast = 0.25f;
    public static float DragFastFrom = 14f;
    public static float DragFastTo = 20f;
    public static float AirDensity = 1.2f;
    /// <summary>Force de Magnus (effet) : facteur sur le coefficient de portance mesuré CL = 1,15·S^0,83 (S = rω/v), plafonné à <see cref="LiftMax"/>. 0 = pas d'effet.</summary>
    public static float Magnus = 1f;
    public static float LiftMax = 0.45f;
    /// <summary>Restitution d'un ballon qui heurte une main sans être attrapé (la main est molle).</summary>
    public static float HandBounce = 0.5f;

    public static void Load(string path = "res://config/lancer.json")
    {
        if (!FileAccess.FileExists(path)) { GD.Print("[Lancer] Pas de ", path, " : réglages par défaut"); return; }
        var json = Json.ParseString(FileAccess.GetFileAsString(path));
        if (json.VariantType != Variant.Type.Dictionary) { GD.PushWarning("[Lancer] lancer.json illisible : réglages par défaut"); return; }
        var root = json.AsGodotDictionary();

        var l = Section(root, "lancer");
        MinThrowSpeed = F(l, "vitesseMin", MinThrowSpeed);
        MaxThrowSpeed = F(l, "vitesseMax", MaxThrowSpeed);
        ReleaseLookbackMs = F(l, "reculPicMs", ReleaseLookbackMs);
        StrongHandKmh = F(l, "mainTirAppuyeKmh", StrongHandKmh);
        StrongShotKmh = F(l, "tirAppuyeReelKmh", StrongShotKmh);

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
        DragFast = F(b, "traineeRapide", DragFast);
        DragFastFrom = F(b, "traineeRapideDe", DragFastFrom);
        DragFastTo = F(b, "traineeRapideA", DragFastTo);
        LiftMax = F(b, "portanceMax", LiftMax);
        AirDensity = F(b, "densiteAir", AirDensity);
        Magnus = F(b, "effetMagnus", Magnus);
        HandBounce = F(b, "rebondSurLaMain", HandBounce);
    }

    /// <summary>Surface frontale du ballon (m²).</summary>
    public static float BallArea => Mathf.Pi * BallRadius * BallRadius;

    static Godot.Collections.Dictionary Section(Godot.Collections.Dictionary root, string key) =>
        root.TryGetValue(key, out var v) && v.VariantType == Variant.Type.Dictionary ? v.AsGodotDictionary() : new Godot.Collections.Dictionary();

    static float F(Godot.Collections.Dictionary d, string key, float fallback) =>
        d.TryGetValue(key, out var v) && (v.VariantType == Variant.Type.Float || v.VariantType == Variant.Type.Int) ? (float)v.AsDouble() : fallback;
}
