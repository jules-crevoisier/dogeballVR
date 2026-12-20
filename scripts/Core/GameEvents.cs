using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Bus d'événements du jeu : le gameplay (Player, Ball, MatchDirector, Arena) les déclenche, la présentation
/// (Fx, Hud, Audio, annonceur, caméra TV) et les bots s'y abonnent. Jamais de logique de règle chez les abonnés.
/// Tout se joue sur l'appareil hôte ; en réseau plus tard, ces événements seront rejoués chez les clients.
/// </summary>
public static class GameEvents
{
    // --- Balles ---
    public static event Action<Ball>? BallSpawned;
    public static event Action<Ball>? BallDespawned;
    /// <summary>Balle réservée 2 s pour un joueur (cadenas gris hachuré pour les autres).</summary>
    public static event Action<Ball, Player>? BallReserved;
    public static event Action<Ball, Player>? BallPicked;
    /// <summary>Lancer : balle, lanceur, cible verrouillée (null = physique pure), palier, passe ?, contre ?</summary>
    public static event Action<Ball, Player, Player?, int, bool, bool>? BallThrown;
    /// <summary>Rebond sur un décor ou le sol : balle, point, normale, vitesse.</summary>
    public static event Action<Ball, Vector3, Vector3, float>? BallBounced;
    public static event Action<Ball>? BallHoldWarning;     // 6 s en main : clignote et bipe
    public static event Action<Ball, Vector3>? CannonFired; // lanceur central : balle, destination

    // --- Lancer ---
    public static event Action<Player, Player?>? LockChanged;      // nouvelle cible (null = aucune)
    public static event Action<Player, bool>? LockBlocked;         // vrai = obstacle entre main et cible
    public static event Action<Player, int>? ChargeTier;           // palier atteint (0..2), aussi à la surchauffe
    public static event Action<Player>? Overheat;
    public static event Action<Player, Player>? ThreatStarted;     // (menacé, lanceur) : alerte de menace chez le menacé
    public static event Action<Player, Player>? ThreatEnded;

    // --- Défense ---
    public static event Action<Player, bool>? GuardOpened;         // vrai = deux mains
    /// <summary>Attrape réussie : receveur, lanceur, balle, parfaite ?, passe reçue ?</summary>
    public static event Action<Player, Player?, Ball, bool, bool>? Caught;
    public static event Action<Player>? Disarmed;
    public static event Action<Player, float>? Stunned;            // durée
    public static event Action<Player, Ball>? Parried;
    public static event Action<Player, Player>? CounterReady;      // (receveur, lanceur étourdi) : fenêtre de contre ouverte
    public static event Action<Player, Player>? CounterHit;        // « CONTRE ! »

    // --- Touches ---
    /// <summary>Touche : victime, lanceur, balle, point d'impact.</summary>
    public static event Action<Player, Player?, Ball, Vector3>? Hit;
    public static event Action<Player, Player?>? KnockedOut;       // victime, auteur
    public static event Action<Player>? Respawned;
    public static event Action<Player>? HeartRegen;

    // --- Match ---
    public static event Action<MatchPhase>? PhaseChanged;
    public static event Action<int>? RoundStarted;                  // numéro (1..5)
    public static event Action<int, Team?>? RoundEnded;             // numéro, gagnant
    public static event Action<Team>? MatchEnded;
    public static event Action<int>? CountdownTick;                 // 3, 2, 1, 0 = GO
    public static event Action<string>? Announce;                   // annonceur (clé : "contre", "double", "parfait", "bombe", "manche3", "balle_speciale", "go", "victoire"...)
    public static event Action<float>? SpecialIncoming;             // secondes avant la balle spéciale

    // --- Arène ---
    public static event Action<Player, int>? LevelChanged;          // nouveau niveau 0/1/2
    public static event Action<Player, float>? FadeRequested;       // fondu à 50 % (durée)
    public static event Action<string, bool>? LiftMoved;            // id, vers le haut ?
    public static event Action<Player, bool>? OutOfPlay;            // entré/sorti d'un décor
    public static event Action<Player, int>? BoundaryWarning;       // 0 = rien, 1 = douce, 2 = forte
    public static event Action<Player, int>? DecorHandNear;         // main proche d'un décor (index de main)

    // --- Objets ---
    public static event Action<Vector3, string>? CrateSpawned;      // position, id de tour
    public static event Action<Player, ItemKind>? ItemGranted;
    public static event Action<Player, ItemKind>? ItemActivated;
    public static event Action<Vector3, Team>? BombExploded;
    public static event Action<Player, Ball>? ShieldBlocked;

    // Déclencheurs (appelés par le gameplay uniquement)
    public static void RaiseBallSpawned(Ball b) => BallSpawned?.Invoke(b);
    public static void RaiseBallDespawned(Ball b) => BallDespawned?.Invoke(b);
    public static void RaiseBallReserved(Ball b, Player p) => BallReserved?.Invoke(b, p);
    public static void RaiseBallPicked(Ball b, Player p) => BallPicked?.Invoke(b, p);
    public static void RaiseBallThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter) => BallThrown?.Invoke(b, by, target, tier, pass, counter);
    public static void RaiseBallBounced(Ball b, Vector3 at, Vector3 n, float speed) => BallBounced?.Invoke(b, at, n, speed);
    public static void RaiseBallHoldWarning(Ball b) => BallHoldWarning?.Invoke(b);
    public static void RaiseCannonFired(Ball b, Vector3 to) => CannonFired?.Invoke(b, to);
    public static void RaiseLockChanged(Player p, Player? t) => LockChanged?.Invoke(p, t);
    public static void RaiseLockBlocked(Player p, bool blocked) => LockBlocked?.Invoke(p, blocked);
    public static void RaiseChargeTier(Player p, int tier) => ChargeTier?.Invoke(p, tier);
    public static void RaiseOverheat(Player p) => Overheat?.Invoke(p);
    public static void RaiseThreatStarted(Player victim, Player by) => ThreatStarted?.Invoke(victim, by);
    public static void RaiseThreatEnded(Player victim, Player by) => ThreatEnded?.Invoke(victim, by);
    public static void RaiseGuardOpened(Player p, bool twoHands) => GuardOpened?.Invoke(p, twoHands);
    public static void RaiseCaught(Player p, Player? from, Ball b, bool perfect, bool pass) => Caught?.Invoke(p, from, b, perfect, pass);
    public static void RaiseDisarmed(Player p) => Disarmed?.Invoke(p);
    public static void RaiseStunned(Player p, float s) => Stunned?.Invoke(p, s);
    public static void RaiseParried(Player p, Ball b) => Parried?.Invoke(p, b);
    public static void RaiseCounterReady(Player p, Player t) => CounterReady?.Invoke(p, t);
    public static void RaiseCounterHit(Player by, Player victim) => CounterHit?.Invoke(by, victim);
    public static void RaiseHit(Player v, Player? by, Ball b, Vector3 at) => Hit?.Invoke(v, by, b, at);
    public static void RaiseKnockedOut(Player v, Player? by) => KnockedOut?.Invoke(v, by);
    public static void RaiseRespawned(Player p) => Respawned?.Invoke(p);
    public static void RaiseHeartRegen(Player p) => HeartRegen?.Invoke(p);
    public static void RaisePhaseChanged(MatchPhase ph) => PhaseChanged?.Invoke(ph);
    public static void RaiseRoundStarted(int n) => RoundStarted?.Invoke(n);
    public static void RaiseRoundEnded(int n, Team? w) => RoundEnded?.Invoke(n, w);
    public static void RaiseMatchEnded(Team w) => MatchEnded?.Invoke(w);
    public static void RaiseCountdownTick(int s) => CountdownTick?.Invoke(s);
    public static void RaiseAnnounce(string key) => Announce?.Invoke(key);
    public static void RaiseSpecialIncoming(float s) => SpecialIncoming?.Invoke(s);
    public static void RaiseLevelChanged(Player p, int lvl) => LevelChanged?.Invoke(p, lvl);
    public static void RaiseFadeRequested(Player p, float s) => FadeRequested?.Invoke(p, s);
    public static void RaiseLiftMoved(string id, bool up) => LiftMoved?.Invoke(id, up);
    public static void RaiseOutOfPlay(Player p, bool inside) => OutOfPlay?.Invoke(p, inside);
    public static void RaiseBoundaryWarning(Player p, int level) => BoundaryWarning?.Invoke(p, level);
    public static void RaiseDecorHandNear(Player p, int hand) => DecorHandNear?.Invoke(p, hand);
    public static void RaiseCrateSpawned(Vector3 at, string tower) => CrateSpawned?.Invoke(at, tower);
    public static void RaiseItemGranted(Player p, ItemKind k) => ItemGranted?.Invoke(p, k);
    public static void RaiseItemActivated(Player p, ItemKind k) => ItemActivated?.Invoke(p, k);
    public static void RaiseBombExploded(Vector3 at, Team t) => BombExploded?.Invoke(at, t);
    public static void RaiseShieldBlocked(Player p, Ball b) => ShieldBlocked?.Invoke(p, b);

    /// <summary>Débranche tous les abonnés (changement de scène, tests isolés).</summary>
    public static void ClearAll()
    {
        BallSpawned = null; BallDespawned = null; BallReserved = null; BallPicked = null; BallThrown = null; BallBounced = null;
        BallHoldWarning = null; CannonFired = null; LockChanged = null; LockBlocked = null; ChargeTier = null; Overheat = null;
        ThreatStarted = null; ThreatEnded = null; GuardOpened = null; Caught = null; Disarmed = null; Stunned = null; Parried = null;
        CounterReady = null; CounterHit = null; Hit = null; KnockedOut = null; Respawned = null; HeartRegen = null;
        PhaseChanged = null; RoundStarted = null; RoundEnded = null; MatchEnded = null; CountdownTick = null; Announce = null;
        SpecialIncoming = null; LevelChanged = null; FadeRequested = null; LiftMoved = null; OutOfPlay = null; BoundaryWarning = null;
        DecorHandNear = null; CrateSpawned = null; ItemGranted = null; ItemActivated = null; BombExploded = null; ShieldBlocked = null;
    }
}
