using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Catalogue des sons générés (assets/audio/*.wav, voix dans assets/audio/voix/) : chargement paresseux, cache,
/// variantes bouclées (sifflement, foule, musique, mèche, monte-charge). Un son absent donne null (jamais d'exception en jeu).
/// </summary>
public static class AudioBank
{
    /// <summary>Tous les sons attendus : le test « sons chargeables » les parcourt.</summary>
    public static readonly string[] Sfx =
    {
        "lancer_faible", "lancer_moyen", "lancer_fort", "sifflement_vol", "impact_joueur", "rebond", "attrape", "parfaite", "verrou",
        "verrou_bloque", "palier_1", "palier_2", "palier_3", "surchauffe", "desarme", "etourdi", "contre", "foule_cri", "foule_ooh",
        "ko", "bombe_bip", "bombe_explosion", "meche", "bouclier", "bouclier_eclat", "monte_charge", "tuyau", "compte_tick",
        "compte_go", "fin_manche", "menace", "ramasse", "alerte_attente", "objet_recu", "banniere", "coup_special", "foule_loop", "musique_arene",
        "gag_pouet", "gag_bonk", "gag_boing", "gag_ploc", "gag_trombone",
        "gag_pouet_2", "gag_pouet_3", "gag_bonk_2", "gag_bonk_3", "gag_ploc_2", "gag_ploc_3", "gag_gonfle", "gag_pfff", "gag_canette",
        "gag_pschitt", "gag_pschitt_2", "gag_geyser", "gag_secoue", "gag_secoue_2", "gag_secoue_3",
    };

    public static readonly string[] HalleSounds =
    {
        "h10_tir0", "h10_tir1", "h10_tir2", "h10_passe", "h10_gants", "h10_retour", "h10_parade", "h10_contre",
        "h10_sol", "h10_mousse", "h10_contact", "h10_charge1", "h10_charge2", "h10_charge3", "h10_vise", "h10_valide",
        "h10_effet", "h10_coupure", "h10_reprise", "h10_montee", "h10_descente", "h10_cible",
        "h10_lob", "h10_touche", "h10_filet", "h10_panier"
    };

    public static readonly string[] Voices =
    {
        "contre", "double", "bombe", "go", "go_phrase", "manche_1", "manche_2", "manche_3", "manche_4", "manche_5",
        "objets_debloques", "balle_speciale", "victoire_orange", "victoire_bleu", "prolongation",
        "trois", "deux", "un", "depart", "ko_orange", "ko_bleu", "point_orange", "point_bleu",
        "pause_courte", "pause_poste", "pause_regie", "cinq", "marques", "derniere", "egalite", "fin_orange", "fin_bleu",
        "balle_orange", "balle_bleu", "retour", "effet", "majeur", "pivote", "lache",
        "prendre", "lancer", "attraper", "renvoyer", "devier", "changer", "passer",
        "bravo", "tribune", "descente", "panier", "filet", "cinq_paniers",
    };

    static readonly HashSet<string> Loops = new() { "sifflement_vol", "foule_loop", "musique_arene", "meche", "monte_charge" };
    static readonly Dictionary<string, AudioStream?> cache = new();

    public static string Path(string name) => $"res://assets/audio/{name}.wav";
    public static string VoicePath(string key) => $"res://assets/audio/voix/voix_{key}.wav";

    /// <summary>Son par nom (sans extension) ; null si absent.</summary>
    public static AudioStream? Get(string name) => Load(name, Path(name), Loops.Contains(name));

    /// <summary>Voix de l'annonceur par clé (« contre », « manche_3 »…) ; null si absente.</summary>
    public static AudioStream? Voice(string key) => Load("voix:" + key, VoicePath(key), false);

    static AudioStream? Load(string id, string path, bool loop)
    {
        if (cache.TryGetValue(id, out var s)) return s;
        AudioStream? res = null;
        if (ResourceLoader.Exists(path))
        {
            res = ResourceLoader.Load<AudioStream>(path);
            if (res is AudioStreamWav wav && loop)
            {
                // on boucle une copie : la ressource importée reste intacte
                var c = (AudioStreamWav)wav.Duplicate();
                c.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                c.LoopBegin = 0;
                c.LoopEnd = c.Data.Length / (c.Stereo ? 4 : 2);
                res = c;
            }
        }
        else GD.PushWarning($"[Audio] son introuvable : {path}");
        cache[id] = res;
        return res;
    }
}
