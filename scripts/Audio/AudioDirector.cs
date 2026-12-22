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
    AudioStreamPlayer crowd = null!;
    double duckUntil;
    float musicDb = MusicDb;
    float crowdIntensity = 0.25f;
    double lastLift = -10;
    double lastCheer = -10;
    // Horloge de timbre indépendante des tirages de la simulation.
    readonly System.Random timbre = new(714);
    float Variation() => .968f + (float)timbre.NextDouble() * .064f;

    /// <summary>Compteur de sons déclenchés par nom (utile aux tests : « tel événement a joué tel son »).</summary>
    public readonly Dictionary<string, int> Played = new();
    /// <summary>Intensité de la foule 0..1 (monte avec l'action, redescend vers le calme).</summary>
    public float CrowdIntensity => crowdIntensity;
    public bool MusicPlaying => playing >= 0 && deck[playing].Playing;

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
        foreach (var key in AudioBank.HalleSounds) AudioBank.Get(key);
        foreach (var key in new[] { "foule_cri", "foule_ooh", "contre", "ko", "ramasse" }) AudioBank.Get(key);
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
        PrepareMusic();
        crowd = new AudioStreamPlayer { Name = "Foule", Bus = BusCrowd, Stream = AudioBank.Get("foule_loop"), VolumeDb = CrowdMinDb };
        AddChild(crowd);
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
    public AudioStreamPlayer? Play2D(string sound, float db = 0f, float pitch = 1f, float minGap = 0.04f, string bus = BusSfx)
    {
        if (!Allowed(sound, minGap)) return null;
        var s = AudioBank.Get(sound);
        if (s == null) return null;
        AudioStreamPlayer? p = pool2D.Find(x => !x.Playing) ?? pool2D[0];
        p.Bus = bus;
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

    void Crowd(string key, float db)
    {
        // Une seule réaction si le contre donne aussi un K.O. et clôt la manche.
        if (GameClock.Now - lastCheer < 1.65) return;
        if (Play2D(key, db, Variation(), bus: BusCrowd) != null) lastCheer = GameClock.Now;
    }

    Player? recovering;
    public override void _Process(double delta)
    {
        if (recovering!=null)
        {
            if (!IsInstanceValid(recovering) || recovering.IsGhost || !recovering.IsInsideTree())
                recovering=null;
            else if (recovering.StunLeft<=0 && recovering.HandsState!=HandsState.Stunned)
            {
                if (recovering.HandsState==HandsState.Free) Play2D("h10_reprise",-2f);
                recovering=null;
            }
        }
        float dt = (float)delta;
        bool ducked = GameClock.Now < duckUntil;
        float target = (ducked ? MusicDuckedDb : MusicDb) + UpdateMusic(dt);
        musicDb = Mathf.MoveToward(musicDb, target, dt * (ducked ? 60f : 12f));
        int mi = AudioServer.GetBusIndex(BusMusic);
        if (mi >= 0) AudioServer.SetBusVolumeDb(mi, musicDb);
        // Éviter les sauts de volume et de hauteur au déclenchement de la foule.
        crowdIntensity = Mathf.MoveToward(crowdIntensity, 0.25f, dt * 0.25f);
        if (crowd != null)
        {
            float bed = Mathf.Lerp(CrowdMinDb, CrowdMaxDb, crowdIntensity);
            crowd.VolumeDb = Mathf.MoveToward(crowd.VolumeDb, bed, dt * 44f);
            crowd.PitchScale = .98f + .035f * crowdIntensity;
            int ci = AudioServer.GetBusIndex(BusCrowd);
            if (ci >= 0)
                AudioServer.SetBusVolumeDb(ci, Mathf.MoveToward(AudioServer.GetBusVolumeDb(ci),
                    ducked ? -6f : 0f, dt * (ducked ? 46f : 9f)));
        }
    }

    // ---------- Événements ----------

    static bool Local(Player p)=>p.IsHuman && !RoomHost.Wanted;
    Player? Human => Player.All.Find(p => Local(p));

    void Subscribe()
    {
        BasketHoops.Scored += OnBasket;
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
        GameEvents.LevelChanged += OnDeck;
        GameEvents.FadeRequested += OnFade;
        GameEvents.ItemGranted += OnItem;
        GameEvents.BombExploded += OnBomb;
        GameEvents.ShieldBlocked += OnShield;
        GameEvents.SpecialIncoming += OnSpecial;
    }

    void Unsubscribe()
    {
        BasketHoops.Scored -= OnBasket;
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
        GameEvents.LevelChanged -= OnDeck;
        GameEvents.FadeRequested -= OnFade;
        GameEvents.ItemGranted -= OnItem;
        GameEvents.BombExploded -= OnBomb;
        GameEvents.ShieldBlocked -= OnShield;
        GameEvents.SpecialIncoming -= OnSpecial;
    }

    // Le geste local garde la priorité, même si deux joueurs tirent au même instant.
    void Sport(string cue, Player player, Vector3 at, float db, float pitch = 1f)
    {
        if (Local(player)) Play2D(cue, db, pitch, 0f);
        else if (RoomHost.Wanted && player.IsHuman) Play2D(cue,db-2f,pitch,.034f);
        else Play3D(cue, at, db - 3f, pitch, .026f);
    }

    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        lastTier.Remove(by);
        string cue = pass ? "h10_passe" : counter || tier >= 2 ? "h10_tir2" : tier == 1 ? "h10_tir1" : "h10_tir0";
        float launchDb = b.IsLob || b.Bend!=0 ? -6f : pass ? -5.5f : -4f;
        Sport(cue, by, b.GlobalPosition, launchDb, Variation()*(.956f + Mathf.Clamp(b.Velocity.Length(),0f,24f)*.004f));
        if (b.IsLob) Sport("h10_lob",by,b.GlobalPosition,-3f);
        else if (b.Bend!=0)
            Sport("h10_effet",by,b.GlobalPosition,-3f,Mathf.Clamp(1.14f-.066f*Mathf.Abs(b.Bend),.83f,1.14f));
        if (b.Kind == BallKind.Bomb) Excite(0.3f);
    }
    void OnCannon(Ball b, Vector3 to) => Play3D("lancer_fort", b.GlobalPosition, -2f, 0.8f);
    void OnBounced(Ball b, Vector3 at, Vector3 n, float speed)
    {
        if (speed < 2f) return;
        Play3D(n.Y > .66f ? "h10_sol" : "h10_mousse", at, Mathf.Clamp((speed - 12f) * 0.65f, -13f, -2f), Variation()*(0.9f + Mathf.Clamp(speed / 40f, 0f, 0.3f)), 0.05f);
    }
    void OnPicked(Ball b, Player p)
    {
        lastTier.Remove(p);
        Play3D("ramasse", b.GlobalPosition, -4f);
    }
    void OnHoldWarning(Ball b) => Play3D("alerte_attente", b.GlobalPosition, 0f, 1f, 0.2f);
    void OnLockChanged(Player p, Player? t)
    {
        if (t == null) return;
        if (Arena.Current?.Station==true)
        {
            if (Local(p)) Play2D("h10_cible",-5f,t.Team==p.Team ? .88f : 1f,.32f);
            return;
        }
        if (Local(p)) Play2D("verrou", 0f, 1f, 0.15f);
        else Play3D("verrou", p.HeadPos, -8f, 1f, 0.15f);
    }
    void OnLockBlocked(Player p, bool blocked)
    {
        if (blocked && Local(p)) Play2D("verrou_bloque", -2f, 1f, 0.3f);
    }

    readonly Dictionary<Player, int> lastTier = new();
    void OnChargeTier(Player p, int tier)
    {
        lastTier.TryGetValue(p, out int prev);
        lastTier[p] = tier;
        if (tier >= 1 && (tier > prev || (RoomClient.Current == null && p.Charge01 < 1f && prev == tier)))
        {
            string s = "h10_charge" + Mathf.Clamp(tier, 1, 3);
            if (Local(p)) Play2D(s, 0f, 1f, 0.1f); else Play3D(s, p.HeadPos, -6f, 1f, 0.1f);
        }
    }
    void OnOverheat(Player p)
    {
        if (Local(p)) Play2D("surchauffe"); else Play3D("surchauffe", p.HeadPos, -4f);
    }
    void OnThreat(Player victim, Player by)
    {
        if (Local(victim)) Play2D("menace", 0f, 1f, 0.5f);
    }
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass)
    {
        lastTier.Remove(p);
        Vector3 at = p.HandPos(b.HolderHand);
        Sport(pass ? "h10_retour" : perfect ? "h10_contre" : "h10_gants", p, at, -1f, Variation());
        if (perfect) Excite(.25f);
    }
    void OnDisarmed(Player p) => Play3D("desarme", p.HeadPos, Local(p) ? 0f : -4f);
    void OnStunned(Player p, float s)
    {
        Sport("h10_coupure",p,p.HeadPos,-1f,s>.9f?.95f:1.04f);
        if(Local(p)) recovering=p;
    }
    void OnParried(Player p, Ball b) => Sport("h10_parade", p, b.GlobalPosition, -1f, Variation());
    void OnCounter(Player by, Player victim)
    {
        Play3D("contre", victim.HeadPos, -3f, 1f, 0.3f);
        Excite(.53f);
        Crowd("foule_cri", -8f);
    }
    internal void OnBasket(Player by, Vector3 rim, int total)
    {
        Play3D("h10_filet", rim, -1f, Variation());
        bool own = Local(by) || RoomHost.Wanted;
        Play2D("h10_panier", own ? -2.5f : -7.5f);
        Crowd("foule_cri", -6f);
        Excite(.65f);
        if (!own) return;
        if (total == 1) Announcer.Current?.Say("panier");
        else if (total == 5) Announcer.Current?.Say("cinq_paniers");
        else if (total > 5 && total % 5 == 0) Announcer.Current?.Say("filet");
    }
    void OnHit(Player v, Player? by, Ball b, Vector3 at)
    {
        Sport("h10_contact", v, at, -1f, Variation()*(.94f + b.Tier * .04f));
        if (by != null && by != v && Local(by)) Play2D("h10_touche", -1.5f, 1f, .06f);
        Excite(0.12f);
    }
    void OnKo(Player v, Player? by)
    {
        Play3D("ko", v.HeadPos, -4f, 1f, 0.2f);
        Crowd(Local(v) ? "foule_ooh" : "foule_cri", -7f);
        Excite(0.4f);
    }
    void OnRegen(Player p) { if (Local(p)) Play2D("palier_1", -6f, 1.3f, 0.5f); }
    void OnRoundEnded(int n, Team? w)
    {
        Play2D("fin_manche", 0f, 1f, 1f);
        Crowd("foule_cri", -5f);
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
    void OnDeck(Player p,int level)
    {
        if (Arena.Current?.Gallery!=true) return;
        string cue=level>0 ? "h10_montee":"h10_descente";
        if (Local(p) || RoomHost.Wanted && p.IsHuman) Play2D(cue,-2.5f,1,.20f);
        else Play3D(cue,p.HeadPos,-5f,1,.20f);
    }

    void OnFade(Player p, float seconds)
    {
        if (Arena.Current?.Gallery==true) return;
        // Tuyau (aspiration) si ce fondu n'accompagne pas un monte-charge (qui joue déjà son moteur).
        var timer = GetTree().CreateTimer(0.1);
        timer.Timeout += () =>
        {
            if (!IsInsideTree()) return;
            if (GameClock.Now - lastLift > 0.6) Play3D("tuyau", p.HeadPos, Local(p) ? 0f : -3f, 1f, 0.3f);
        };
    }
    void OnItem(Player p, ItemKind k)
    {
        if (Local(p)) Play2D("objet_recu", 0f, 1f, 0.3f); else Play3D("objet_recu", p.HeadPos, -6f);
    }
    void OnBomb(Vector3 at, Team t)
    {
        Play3D("bombe_explosion", at, 3f, 1f, 0.1f);
        Excite(0.6f);
        Crowd("foule_ooh", -7f);
    }
    void OnShield(Player p, Ball b)
    {
        Play3D("bouclier", p.HeadPos, 2f, 1f, 0.15f);
        Play3D("bouclier_eclat", b.GlobalPosition, 0f, 1f, 0.15f);
    }
    void OnSpecial(float s) => Play2D("coup_special", -2f, 1f, 1f);
}
