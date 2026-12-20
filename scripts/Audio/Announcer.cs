using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Annonceur : voix françaises courtes (Piper, retravaillées en speaker de stade). Branché sur GameEvents.Announce(clé) et sur les
/// événements du jeu (CounterHit, attrape parfaite, début de manche, fin de match…). Les voix ne se superposent pas : une annonce
/// plus importante coupe la précédente, une moins importante est abandonnée ; la musique s'efface pendant qu'il parle.
/// </summary>
public partial class Announcer : Node
{
    public static Announcer? Current { get; private set; }

    AudioStreamPlayer voice = null!;
    readonly Dictionary<string, double> lastSaid = new();
    int currentPriority;
    double busyUntil;
    double lastCountdown3 = -100, lastGo = -100;

    /// <summary>Dernières voix prononcées (clé de fichier), les plus récentes à la fin : lecture pour les tests.</summary>
    public readonly List<string> Spoken = new();

    static int Priority(string voiceKey) => voiceKey switch
    {
        "go" or "go_phrase" or "victoire_orange" or "victoire_bleu" or "prolongation" => 5,
        "contre" => 4,
        "double" or "parfait" or "bombe" => 3,
        _ => 2,
    };

    public override void _EnterTree()
    {
        Current = this;
        GameEvents.Announce += OnAnnounce;
        GameEvents.CounterHit += OnCounterHit;
        GameEvents.Caught += OnCaught;
        GameEvents.RoundStarted += OnRoundStarted;
        GameEvents.MatchEnded += OnMatchEnded;
        GameEvents.CountdownTick += OnTick;
        GameEvents.SpecialIncoming += OnSpecial;
        GameEvents.PhaseChanged += OnPhase;
    }

    public override void _ExitTree()
    {
        GameEvents.Announce -= OnAnnounce;
        GameEvents.CounterHit -= OnCounterHit;
        GameEvents.Caught -= OnCaught;
        GameEvents.RoundStarted -= OnRoundStarted;
        GameEvents.MatchEnded -= OnMatchEnded;
        GameEvents.CountdownTick -= OnTick;
        GameEvents.SpecialIncoming -= OnSpecial;
        GameEvents.PhaseChanged -= OnPhase;
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        AudioDirector.EnsureBuses();
        voice = new AudioStreamPlayer { Name = "Voix", Bus = AudioDirector.BusVoice, VolumeDb = AudioDirector.VoiceDb };
        AddChild(voice);
    }

    /// <summary>Normalise une clé d'annonce du gameplay (« manche3 », « manche_3 », « victoire »…) en clé de voix, ou null.</summary>
    public static string? VoiceKey(string key)
    {
        key = key.Trim().ToLowerInvariant();
        if (key.StartsWith("manche") && key.Length > 6)
        {
            string n = key[6..].TrimStart('_');
            return int.TryParse(n, out int i) && i >= 1 && i <= 5 ? "manche_" + i : null;
        }
        return key switch
        {
            "contre" or "parfait" or "double" or "bombe" or "go" or "objets_debloques" or "balle_speciale" or "prolongation"
                or "victoire_orange" or "victoire_bleu" => key,
            "objets" => "objets_debloques",
            "doublé" => "double",
            _ => null,
        };
    }

    /// <summary>Dit une annonce par sa clé de jeu ; retourne vrai si la voix est lancée.</summary>
    public bool Say(string key)
    {
        string? vk = VoiceKey(key);
        if (vk == null) return false;
        double now = GameClock.Now;
        if (vk == "go")
        {
            // « Trois, deux, un, go ! » si l'annonce arrive au début du compte à rebours, « Go ! » seul sinon
            bool atStart = now - lastCountdown3 > 100 || now - lastCountdown3 < 0.4;
            vk = atStart ? "go_phrase" : "go";
            lastGo = now;
        }
        if (lastSaid.TryGetValue(vk, out var t) && now - t < 0.8) return false;
        int pr = Priority(vk);
        if (now < busyUntil && pr < currentPriority) return false;
        var stream = AudioBank.Voice(vk);
        if (stream == null) return false;
        lastSaid[vk] = now;
        voice.Stream = stream;
        voice.Play();
        currentPriority = pr;
        busyUntil = now + stream.GetLength();
        AudioDirector.Current?.Duck((float)stream.GetLength() + 0.3f);
        Spoken.Add(vk);
        return true;
    }

    void OnAnnounce(string key) => Say(key);
    void OnCounterHit(Player by, Player victim) => Say("contre");
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { if (perfect) Say("parfait"); }
    void OnRoundStarted(int n) => Say("manche_" + n);
    void OnMatchEnded(Team w) => Say(w == Team.Orange ? "victoire_orange" : "victoire_bleu");
    void OnSpecial(float s) => Say("balle_speciale");
    void OnPhase(MatchPhase ph) { if (ph == MatchPhase.Overtime) Say("prolongation"); }
    void OnTick(int s)
    {
        if (s == 3) lastCountdown3 = GameClock.Now;
        // filet de sécurité : le « go » tombe même si le directeur de match n'a pas d'annonce
        if (s == 0 && GameClock.Now - lastGo > 4.0) Say("go");
    }
}
