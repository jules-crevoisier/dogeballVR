using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Speaker de stade. Les commentaires sont espacés et s'effacent devant les annonces de match.
/// Les gestes ordinaires et les attrapes parfaites restent du ressort des bruitages.
/// </summary>
public partial class Announcer : Node
{
    public static Announcer? Current { get; private set; }

    AudioStreamPlayer voice = null!;
    readonly Dictionary<string, double> lastSaid = new();
    int currentPriority;
    double busyUntil;
    double nextComment, nextPoint;
    double lastPoint = -100;
    bool five, marks, galleryHint, wasOut;
    int round;

    /// <summary>Dernières voix prononcées (clé de fichier), les plus récentes à la fin : lecture pour les tests.</summary>
    public readonly List<string> Spoken = new();

    static int Priority(string voiceKey) => voiceKey switch
    {
        "un" or "deux" or "trois" or "depart" or "fin_orange" or "fin_bleu" or "point_orange" or "point_bleu" => 7,
        "pause_courte" or "pause_poste" or "pause_regie" or "cinq" or "egalite" or "marques" or "derniere" or "descente" => 6,
        "ko_orange" or "ko_bleu" or "balle_bleu" or "balle_orange" => 5,
        "go" or "go_phrase" or "victoire_orange" or "victoire_bleu" or "prolongation" => 5,
        "lache" => 6,
        "contre" => 4,
        "double" or "panier" or "filet" or "cinq_paniers" or "bombe" => 3,
        _ => 2,
    };

    public override void _EnterTree()
    {
        Current = this;
        GameEvents.Announce += OnAnnounce;
        GameEvents.CounterHit += OnCounterHit;
        GameEvents.RoundStarted += OnRoundStarted;
        GameEvents.MatchEnded += OnMatchEnded;
        GameEvents.RoundEnded += OnRoundEnded;
        GameEvents.CountdownTick += OnTick;
        GameEvents.SpecialIncoming += OnSpecial;
        GameEvents.PhaseChanged += OnPhase;
    }

    public override void _ExitTree()
    {
        GameEvents.Announce -= OnAnnounce;
        GameEvents.CounterHit -= OnCounterHit;
        GameEvents.RoundStarted -= OnRoundStarted;
        GameEvents.MatchEnded -= OnMatchEnded;
        GameEvents.RoundEnded -= OnRoundEnded;
        GameEvents.CountdownTick -= OnTick;
        GameEvents.SpecialIncoming -= OnSpecial;
        GameEvents.PhaseChanged -= OnPhase;
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        if (AudioDirector.Current == null) AudioDirector.EnsureBuses();
        foreach (var key in new[] { "panier", "filet", "cinq_paniers", "contre", "un", "deux", "trois", "depart" })
            AudioBank.Voice(key);
        voice = new AudioStreamPlayer { Name = "Voix", Bus = AudioDirector.BusVoice, VolumeDb = AudioDirector.VoiceDb };
        AddChild(voice);
    }

    /// <summary>Normalise une clé d'annonce du gameplay (« manche3 », « manche_3 », « victoire »…) en clé de voix, ou null.</summary>
    public static string? VoiceKey(string key)
    {
        key = key.Trim().ToLowerInvariant();
        if (System.Array.IndexOf(AudioBank.Voices,key)>=0) return key;
        if (key.StartsWith("manche") && key.Length > 6)
        {
            string n = key[6..].TrimStart('_');
            return int.TryParse(n, out int i) && i >= 1 && i <= 5 ? "manche_" + i : null;
        }
        return key switch
        {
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
        if (vk == "go") vk="depart";
        if (vk=="prolongation") vk="egalite";
        if (vk=="victoire_orange") vk="fin_orange";
        if (vk=="victoire_bleu") vk="fin_bleu";
        // Ne pas empiler une remarque, un K.O. et un retour en jeu sur le même échange.
        // Le tutoriel garde ses consignes et le compte à rebours a toujours la priorité.
        bool comment = vk is "contre" or "double" or "panier" or "filet" or "cinq_paniers" or "retour";
        bool point = vk is "ko_bleu" or "ko_orange";
        if (comment && (now < nextComment || ShowcaseDirector.Instance?.Tuto != null)) return false;
        if (point && now < nextPoint) return false;
        if (lastSaid.TryGetValue(vk, out var t) && now - t < (comment ? 30.0 : .8)) return false;
        int pr = Priority(vk);
        if (now < busyUntil && (pr < currentPriority || pr == currentPriority && pr < 6)) return false;
        var stream = AudioBank.Voice(vk);
        if (stream == null) return false;
        lastSaid[vk] = now;
        voice.Stream = stream;
        voice.Play();
        currentPriority = pr;
        busyUntil = now + stream.GetLength();
        if (comment) nextComment = now + 14;
        else nextComment = System.Math.Max(nextComment, busyUntil + 2.5);
        if (point) nextPoint = now + 4;
        AudioDirector.Current?.Duck((float)stream.GetLength() + 0.3f);
        if (Spoken.Count>=64) Spoken.RemoveAt(0);
        Spoken.Add(vk);
        return true;
    }

    void OnAnnounce(string key)
    {
        // La mise en place et le départ ne doivent pas se couper mutuellement.
        if (key.StartsWith("manche_") || key=="objets_debloques") return;
        Say(key);
    }
    void OnCounterHit(Player by,Player victim)
    {
        if (MatchDirector.Current?.Practice!=true && (by.IsHuman || RoomHost.Wanted))
            Say("contre");
    }
    void OnRoundStarted(int n) { round=n; marks=false; five=false; wasOut=false; if (n==1) galleryHint=false; }
    void OnRoundEnded(int n,Team? w)
    {
        if (w.HasValue) Say(w.Value==Team.Orange?"point_orange":"point_bleu");
    }
    void OnMatchEnded(Team w)=>Say(w==Team.Orange?"fin_orange":"fin_bleu");
    void OnSpecial(float s)=>Say("balle_speciale");
    void OnPhase(MatchPhase ph)
    {
        if (ph==MatchPhase.Overtime) Say("egalite");
        if (ph==MatchPhase.Pause)
        {
            five=false;
            bool spectator=RoomHost.Wanted || ShowcaseDirector.Instance?.Running==GameMode.Spectacle;
            bool high=Main.Instance?.Human?.Level>0;
            if (Tuning.C.Match.PauseSeconds>=3)
                Say(spectator?"pause_regie":high?"descente":Main.Salon?"pause_poste":"pause_courte");
        }
    }
    void OnTick(int s)
    {
        if (s is >=0 and <=3) Say(s switch {3=>"trois",2=>"deux",1=>"un",_=>"depart"});
    }

    public override void _PhysicsProcess(double delta)
    {
        var m=MatchDirector.Current;
        if (m==null || ShowcaseDirector.Instance?.Menu!=null || ShowcaseDirector.Instance?.Tuto!=null) return;
        var c=Tuning.C.Match;
        if (!marks && m.Phase==MatchPhase.WaitingMarks && m.PhaseTime>.47f)
        {
            marks=true;
            Say(round>=c.Rounds?"derniere":"marques");
        }
        if (!five && m.Phase==MatchPhase.Pause && c.PauseSeconds>=7.95f &&
            c.PauseSeconds-m.PhaseTime<=5 && c.PauseSeconds-m.PhaseTime>4)
        {
            five=true;
            Say("cinq");
        }
        if (m.Phase==MatchPhase.Playing && Main.Instance?.Human is { IsHuman:true } wearer)
        {
            if (!m.Practice && wasOut && !wearer.IsGhost && !m.IsAbsent(wearer)) Say("retour");
            wasOut=wearer.IsGhost;
            if (!galleryHint && Arena.Current?.Gallery==true)
            {
                if (wearer.Level>0) galleryHint=true;
                else if (m.PhaseTime>1.45f && m.PhaseTime<4.2f && !wearer.IsGhost &&
                    !m.IsAbsent(wearer) && GameClock.Now-m.ScoredAt>3) galleryHint=Say("tribune");
            }
        }
        // Attendre la décision de la manche. Ne pas annoncer deux fois le dernier K.O.
        if (m.Practice || m.Phase!=MatchPhase.Playing || m.Scorer is not Team scorer || m.ScoredAt<=lastPoint) return;
        double age=GameClock.Now-m.ScoredAt;
        if (age<.09 || age>1.3) return;
        bool chance=m.RoundKo[(int)scorer]==c.KoToWinRound-1;
        string side=scorer==Team.Orange?"orange":"bleu";
        if (Say((chance?"balle_":"ko_")+side)) lastPoint=m.ScoredAt;
    }
}
