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
    };

    public static readonly string[] Voices =
    {
        "contre", "parfait", "double", "bombe", "go", "go_phrase", "manche_1", "manche_2", "manche_3", "manche_4", "manche_5",
        "objets_debloques", "balle_speciale", "victoire_orange", "victoire_bleu", "prolongation",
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
