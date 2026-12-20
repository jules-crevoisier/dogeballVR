using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Mixage et déclenchement des sons : bus (Musique, Sfx, Voix, Foule) avec limiteur sur le Master, pools de lecteurs 3D/2D,
/// ambiance de foule en boucle qui monte avec l'action, musique en boucle effacée pendant les annonces.
/// Écoute GameEvents ; ne décide d'aucune règle.
/// </summary>
public partial class AudioDirector : Node
{
    public const string BusMusic = "Musique", BusSfx = "Sfx", BusVoice = "Voix", BusCrowd = "Foule";
    public static AudioDirector? Current { get; private set; }

    // Niveaux de mixage (dB). La musique reste basse, la voix passe devant, rien ne dépasse le limiteur.
    public const float MusicDb = -17f, MusicDuckedDb = -28f, VoiceDb = 0f, SfxDb = -3f, CrowdMinDb = -30f, CrowdMaxDb = -10f;

    readonly List<AudioStreamPlayer3D> pool3D = new();
    readonly List<AudioStreamPlayer> pool2D = new();
    readonly Dictionary<string, double> lastPlayed = new();
    AudioStreamPlayer music = null!, crowd = null!;
    double duckUntil;
    float musicDb = MusicDb;
    float crowdIntensity = 0.25f;
    double lastLift = -10;

    /// <summary>Compteur de sons déclenchés par nom (utile aux tests : « tel événement a joué tel son »).</summary>
    public readonly Dictionary<string, int> Played = new();
    /// <summary>Intensité de la foule 0..1 (monte avec l'action, redescend vers le calme).</summary>
    public float CrowdIntensity => crowdIntensity;
    public bool MusicPlaying => music != null && music.Playing;

    /// <summary>Crée les bus du jeu s'ils n'existent pas (idempotent).</summary>
    public static void EnsureBuses()
    {
        void Add(string name, float db)
        {
            int i = AudioServer.GetBusIndex(name);
            if (i < 0)
            {
                AudioServer.AddBus();
                i = AudioServer.BusCount - 1;
                AudioServer.SetBusName(i, name);
                AudioServer.SetBusSend(i, "Master");
            }
            AudioServer.SetBusVolumeDb(i, db);
        }
        Add(BusMusic, 0f); Add(BusSfx, 0f); Add(BusVoice, 0f); Add(BusCrowd, 0f);
        int m = AudioServer.GetBusIndex("Master");
        bool has = false;
        for (int e = 0; e < AudioServer.GetBusEffectCount(m); e++) if (AudioServer.GetBusEffect(m, e) is AudioEffectHardLimiter) has = true;
        if (!has) AudioServer.AddBusEffect(m, new AudioEffectHardLimiter { CeilingDb = -1.0f, PreGainDb = 0f });
    }

    public override void _EnterTree()
    {
        Current = this;
        EnsureBuses();
        Subscribe();
    }

    public override void _ExitTree()
    {
        Unsubscribe();
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        for (int i = 0; i < 14; i++)
        {
            var p = new AudioStreamPlayer3D { Bus = BusSfx, MaxDistance = 40f, UnitSize = 5f, MaxPolyphony = 1 };
            AddChild(p); pool3D.Add(p);
        }
        for (int i = 0; i < 6; i++)
        {
            var p = new AudioStreamPlayer { Bus = BusSfx };
            AddChild(p); pool2D.Add(p);
        }
        music = new AudioStreamPlayer { Name = "Musique", Bus = BusMusic, Stream = AudioBank.Get("musique_arene"), VolumeDb = 0f };
        crowd = new AudioStreamPlayer { Name = "Foule", Bus = BusCrowd, Stream = AudioBank.Get("foule_loop"), VolumeDb = CrowdMinDb };
        AddChild(music); AddChild(crowd);
        if (music.Stream != null) music.Play();
        if (crowd.Stream != null) crowd.Play();
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(BusMusic), MusicDb);
    }

    // ---------- Lecture ----------

    /// <summary>Joue un son dans le monde (lecteur du pool). Retourne le lecteur, ou null si limité/absent.</summary>
    public AudioStreamPlayer3D? Play3D(string sound, Vector3 at, float db = 0f, float pitch = 1f, float minGap = 0.04f)
    {
        if (!Allowed(sound, minGap)) return null;
        var s = AudioBank.Get(sound);
        if (s == null) return null;
        AudioStreamPlayer3D? p = pool3D.Find(x => !x.Playing) ?? pool3D[0];
        p.Stream = s; p.GlobalPosition = at; p.VolumeDb = db + SfxDb; p.PitchScale = pitch;
        p.Play();
        Count(sound);
        return p;
    }

    /// <summary>Joue un son non positionnel (interface, joueur humain).</summary>
    public AudioStreamPlayer? Play2D(string sound, float db = 0f, float pitch = 1f, float minGap = 0.04f)
    {
        if (!Allowed(sound, minGap)) return null;
        var s = AudioBank.Get(sound);
        if (s == null) return null;
        AudioStreamPlayer? p = pool2D.Find(x => !x.Playing) ?? pool2D[0];
        p.Stream = s; p.VolumeDb = db + SfxDb; p.PitchScale = pitch;
        p.Play();
        Count(sound);
        return p;
    }

    bool Allowed(string sound, float minGap)
    {
        double now = GameClock.Now;
        if (lastPlayed.TryGetValue(sound, out var t) && now - t < minGap) return false;
        lastPlayed[sound] = now;
        return true;
    }

    void Count(string sound) { Played.TryGetValue(sound, out int n); Played[sound] = n + 1; }

    /// <summary>Efface la musique pendant <paramref name="seconds"/> (annonces).</summary>
    public void Duck(float seconds) => duckUntil = System.Math.Max(duckUntil, GameClock.Now + seconds);

    /// <summary>Monte l'ambiance de la foule (contre, KO, bombe).</summary>
    public void Excite(float amount) => crowdIntensity = Mathf.Clamp(crowdIntensity + amount, 0f, 1f);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool ducked = GameClock.Now < duckUntil;
        float target = ducked ? MusicDuckedDb : MusicDb;
        musicDb = Mathf.MoveToward(musicDb, target, dt * (ducked ? 60f : 12f));
        int mi = AudioServer.GetBusIndex(BusMusic);
        if (mi >= 0) AudioServer.SetBusVolumeDb(mi, musicDb);
        // la foule redescend lentement vers un fond calme qui dépend du nombre de joueurs en vie
        crowdIntensity = Mathf.MoveToward(crowdIntensity, 0.25f, dt * 0.25f);
        if (crowd != null)
        {
            crowd.VolumeDb = Mathf.Lerp(CrowdMinDb, CrowdMaxDb, crowdIntensity);
            crowd.PitchScale = 0.95f + 0.15f * crowdIntensity;
        }
    }

    // ---------- Événements ----------

    Player? Human => Player.All.Find(p => p.IsHuman);

    void Subscribe()
    {
        GameEvents.BallThrown += OnThrown;
        GameEvents.CannonFired += OnCannon;
        GameEvents.BallBounced += OnBounced;
        GameEvents.BallPicked += OnPicked;
        GameEvents.BallHoldWarning += OnHoldWarning;
        GameEvents.LockChanged += OnLockChanged;
        GameEvents.LockBlocked += OnLockBlocked;
        GameEvents.ChargeTier += OnChargeTier;
        GameEvents.Overheat += OnOverheat;
        GameEvents.ThreatStarted += OnThreat;
        GameEvents.Caught += OnCaught;
        GameEvents.Disarmed += OnDisarmed;
        GameEvents.Stunned += OnStunned;
        GameEvents.Parried += OnParried;
        GameEvents.CounterHit += OnCounter;
        GameEvents.Hit += OnHit;
        GameEvents.KnockedOut += OnKo;
        GameEvents.HeartRegen += OnRegen;
        GameEvents.RoundEnded += OnRoundEnded;
        GameEvents.MatchEnded += OnMatchEnded;
        GameEvents.CountdownTick += OnCountdown;
        GameEvents.LiftMoved += OnLift;
        GameEvents.FadeRequested += OnFade;
        GameEvents.ItemGranted += OnItem;
        GameEvents.BombExploded += OnBomb;
        GameEvents.ShieldBlocked += OnShield;
        GameEvents.SpecialIncoming += OnSpecial;
    }

    void Unsubscribe()
    {
        GameEvents.BallThrown -= OnThrown;
        GameEvents.CannonFired -= OnCannon;
        GameEvents.BallBounced -= OnBounced;
        GameEvents.BallPicked -= OnPicked;
        GameEvents.BallHoldWarning -= OnHoldWarning;
        GameEvents.LockChanged -= OnLockChanged;
        GameEvents.LockBlocked -= OnLockBlocked;
        GameEvents.ChargeTier -= OnChargeTier;
        GameEvents.Overheat -= OnOverheat;
        GameEvents.ThreatStarted -= OnThreat;
        GameEvents.Caught -= OnCaught;
        GameEvents.Disarmed -= OnDisarmed;
        GameEvents.Stunned -= OnStunned;
        GameEvents.Parried -= OnParried;
        GameEvents.CounterHit -= OnCounter;
        GameEvents.Hit -= OnHit;
        GameEvents.KnockedOut -= OnKo;
        GameEvents.HeartRegen -= OnRegen;
        GameEvents.RoundEnded -= OnRoundEnded;
        GameEvents.MatchEnded -= OnMatchEnded;
        GameEvents.CountdownTick -= OnCountdown;
        GameEvents.LiftMoved -= OnLift;
        GameEvents.FadeRequested -= OnFade;
        GameEvents.ItemGranted -= OnItem;
        GameEvents.BombExploded -= OnBomb;
        GameEvents.ShieldBlocked -= OnShield;
        GameEvents.SpecialIncoming -= OnSpecial;
    }

    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        string s = counter || tier >= 2 ? "lancer_fort" : tier == 1 ? "lancer_moyen" : "lancer_faible";
        if (pass) s = "lancer_faible";
        Play3D(s, b.GlobalPosition, 0f, 1f + 0.04f * tier);
        if (b.Kind == BallKind.Bomb) Excite(0.3f);
    }
    void OnCannon(Ball b, Vector3 to) => Play3D("lancer_fort", b.GlobalPosition, -2f, 0.8f);
    void OnBounced(Ball b, Vector3 at, Vector3 n, float speed)
    {
        if (speed < 2f) return;
        Play3D("rebond", at, Mathf.Clamp((speed - 12f) * 0.5f, -10f, 0f), 0.9f + Mathf.Clamp(speed / 40f, 0f, 0.3f), 0.05f);
    }
    void OnPicked(Ball b, Player p) => Play3D("ramasse", b.GlobalPosition, -4f);
    void OnHoldWarning(Ball b) => Play3D("alerte_attente", b.GlobalPosition, 0f, 1f, 0.2f);
    void OnLockChanged(Player p, Player? t)
    {
        if (t == null) return;
        if (p.IsHuman) Play2D("verrou", 0f, 1f, 0.15f);
        else Play3D("verrou", p.HeadPos, -8f, 1f, 0.15f);
    }
    void OnLockBlocked(Player p, bool blocked)
    {
        if (blocked && p.IsHuman) Play2D("verrou_bloque", -2f, 1f, 0.3f);
    }

    readonly Dictionary<Player, int> lastTier = new();
    void OnChargeTier(Player p, int tier)
    {
        lastTier.TryGetValue(p, out int prev);
        lastTier[p] = tier;
        if (tier > prev && tier >= 1)
        {
            string s = "palier_" + Mathf.Clamp(tier, 1, 3);
            if (p.IsHuman) Play2D(s, 0f, 1f, 0.1f); else Play3D(s, p.HeadPos, -6f, 1f, 0.1f);
        }
    }
    void OnOverheat(Player p)
    {
        if (p.IsHuman) Play2D("surchauffe"); else Play3D("surchauffe", p.HeadPos, -4f);
    }
    void OnThreat(Player victim, Player by)
    {
        if (victim.IsHuman) Play2D("menace", 0f, 1f, 0.5f);
    }
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass)
    {
        Vector3 at = p.HandPos(b.HolderHand);
        if (perfect) { Play3D("parfaite", at, 2f, 1f, 0.1f); Play3D("palier_3", at, -2f, 1.7f, 0.1f); Excite(0.25f); }
        else Play3D("attrape", at, 0f, 1f, 0.1f);
    }
    void OnDisarmed(Player p) => Play3D("desarme", p.HeadPos, p.IsHuman ? 0f : -4f);
    void OnStunned(Player p, float s) => Play3D("etourdi", p.HeadPos + new Vector3(0, 0.3f, 0), 0f);
    void OnParried(Player p, Ball b) => Play3D("rebond", b.GlobalPosition, 0f, 1.25f);
    void OnCounter(Player by, Player victim)
    {
        Play3D("contre", victim.HeadPos, 2f, 1f, 0.3f);
        Excite(0.7);
        Play2D("foule_cri", -3f, 1f, 0.3f);
    }
    void Excite(double a) => Excite((float)a);
    void OnHit(Player v, Player? by, Ball b, Vector3 at)
    {
        Play3D("impact_joueur", at, 3f, 0.92f + (b.Tier * 0.05f), 0.08f);
        Excite(0.12f);
    }
    void OnKo(Player v, Player? by)
    {
        Play3D("ko", v.HeadPos, 0f, 1f, 0.2f);
        Play2D("foule_ooh", -6f, 1f, 0.5f);
        Play2D("foule_cri", -5f, 1.1f, 0.5f);
        Excite(0.4f);
    }
    void OnRegen(Player p) { if (p.IsHuman) Play2D("palier_1", -6f, 1.3f, 0.5f); }
    void OnRoundEnded(int n, Team? w)
    {
        Play2D("fin_manche", 0f, 1f, 1f);
        Play2D("foule_cri", -2f, 1f, 1f);
        Excite(0.6f);
    }
    void OnMatchEnded(Team w)
    {
        Play2D("fin_manche", 0f, 0.9f, 1f);
        Excite(1f);
    }
    void OnCountdown(int s)
    {
        if (s > 0) Play2D("compte_tick", 0f, 1f, 0.3f);
        else { Play2D("compte_go", 0f, 1f, 0.3f); Excite(0.3f); }
    }
    void OnLift(string id, bool up)
    {
        lastLift = GameClock.Now;
        var h = Human;
        var at = h != null ? h.HeadPos : Vector3.Zero;
        Play3D("monte_charge", at, -4f, up ? 1f : 0.85f, 0.5f);
    }
    void OnFade(Player p, float seconds)
    {
        // Tuyau (aspiration) si ce fondu n'accompagne pas un monte-charge (qui joue déjà son moteur).
        var timer = GetTree().CreateTimer(0.1);
        timer.Timeout += () =>
        {
            if (!IsInsideTree()) return;
            if (GameClock.Now - lastLift > 0.6) Play3D("tuyau", p.HeadPos, p.IsHuman ? 0f : -3f, 1f, 0.3f);
        };
    }
    void OnItem(Player p, ItemKind k)
    {
        if (p.IsHuman) Play2D("objet_recu", 0f, 1f, 0.3f); else Play3D("objet_recu", p.HeadPos, -6f);
    }
    void OnBomb(Vector3 at, Team t)
    {
        Play3D("bombe_explosion", at, 3f, 1f, 0.1f);
        Excite(0.6f);
        Play2D("foule_ooh", -3f, 0.9f, 0.5f);
    }
    void OnShield(Player p, Ball b)
    {
        Play3D("bouclier", p.HeadPos, 2f, 1f, 0.15f);
        Play3D("bouclier_eclat", b.GlobalPosition, 0f, 1f, 0.15f);
    }
    void OnSpecial(float s) => Play2D("coup_special", -2f, 1f, 1f);
}
