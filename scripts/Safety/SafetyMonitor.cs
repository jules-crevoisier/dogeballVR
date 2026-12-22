using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Sécurité et états de position de TOUS les joueurs (GDD § 1 et § States), nœud enfant d'<see cref="Arena"/> qui parcourt <see cref="Player.All"/> :
/// <list type="bullet">
/// <item><b>Hors jeu</b> : la colonne du corps (rayon 0,3 m, du sol virtuel à la tête) est dans un décor : mains coupées, touchable ; l'état tombe 0,3 s après la sortie.</item>
/// <item><b>Hors zone</b> : la tête sort de la zone jouable (carte moins 0,5 m de marge, 14 × 7 m) : mains coupées, touchable.</item>
/// <item><b>On marche !</b> (<see cref="Player.RunningCut"/>) : vitesse horizontale de la tête lissée sur 0,5 s au-dessus de 2,0 m/s.</item>
/// <item>Main à moins de 0,15 m d'un décor : <see cref="GameEvents.DecorHandNear"/> ; main dans un décor : <see cref="HandInDecor"/>.</item>
/// </list>
/// Ne touche pas aux états Ghost et TrackingLost (lot match). Priorité de la couche Position :
/// TrackingLost &gt; Ghost &gt; OutOfZone &gt; OutOfPlay &gt; Terrace/Perched/InPlay.
/// </summary>
public partial class SafetyMonitor : Node
{
    sealed class PS
    {
        public bool OutOfPlay; public double ClearSince = -1;
        public Vector3 LastPos; public bool HasLast; public float Speed;
        public readonly bool[] HandNear = new bool[2];
        public readonly bool[] HandIn = new bool[2];
    }

    Arena arena = null!;
    readonly Dictionary<Player, PS> states = new();

    public override void _Ready() => arena = GetParent<Arena>();

    /// <summary>Vrai si la main est dans un décor solide (désactivée : ni attrape, ni lancer, ni parade à travers un pan de bois).</summary>
    public bool HandInDecor(Player p, int hand) => states.TryGetValue(p, out var s) && s.HandIn[hand];

    /// <summary>Vitesse horizontale lissée de la tête (m/s), pour les tests et le HUD de debug.</summary>
    public float SmoothedSpeed(Player p) => states.TryGetValue(p, out var s) ? s.Speed : 0f;

    /// <summary>Le joueur est « hors jeu » (colonne dans un décor ou tour occupée), avec la temporisation de sortie.</summary>
    public bool IsOutOfPlay(Player p) => states.TryGetValue(p, out var s) && s.OutOfPlay;

    public override void _PhysicsProcess(double delta)
    {
        if (arena == null || RoomClient.Current!=null) return;
        float dt = (float)Mathf.Max(delta, 1e-4);
        double now = GameClock.Now;
        var players = new List<Player>(Player.All);
        var gone = new List<Player>();
        foreach (var k in states.Keys) if (!players.Contains(k)) gone.Add(k);
        foreach (var k in gone) states.Remove(k);

        var vert = arena.Vertical;
        var safety = Tuning.C.Safety;
        foreach (var p in players)
        {
            if (!states.TryGetValue(p, out var s)) states[p] = s = new PS();
            var head = p.HeadPos;

            // --- Course : vitesse horizontale de la tête, lissée (exponentielle, constante de temps RunSmoothing)
            var flat = new Vector3(head.X, 0, head.Z);
            if (s.HasLast)
            {
                float v = (flat - s.LastPos).Length() / dt;
                if (v < Tuning.C.Map.TeleportSpeed)      // un saut (téléportation, recalage) n'est pas une course
                {
                    float a = 1f - Mathf.Exp(-dt / Mathf.Max(safety.RunSmoothing, 1e-3f));
                    s.Speed += (v - s.Speed) * a;
                }
                else s.Speed = 0f;
            }
            s.LastPos = flat; s.HasLast = true;
            if (!p.RunningCut && s.Speed > safety.RunSpeedLimit) p.RunningCut = true;
            else if (p.RunningCut && s.Speed <= safety.RunSpeedLimit * 0.9f) p.RunningCut = false;

            if (p.Position is PositionState.Ghost or PositionState.TrackingLost) { s.OutOfPlay = false; s.ClearSince = -1; continue; }

            // --- Hors jeu : colonne dans un décor (ou dessus de tour pris), sortie 0,3 s après
            bool inSolid = vert != null && vert.IsBlocked(p);
            if (!inSolid && (vert == null || !vert.IsRiding(p))) inSolid = arena.ColumnInSolid(head, p.FloorY, safety.BodyColumnRadius);
            if (inSolid)
            {
                s.ClearSince = -1;
                if (!s.OutOfPlay) { s.OutOfPlay = true; GameEvents.RaiseOutOfPlay(p, true); }
            }
            else if (s.OutOfPlay)
            {
                if (s.ClearSince < 0) s.ClearSince = now;
                if (now - s.ClearSince + 1e-6 >= safety.OutOfPlayExitDelay) { s.OutOfPlay = false; s.ClearSince = -1; GameEvents.RaiseOutOfPlay(p, false); }
            }

            // --- Position composée
            bool outOfZone = !arena.InPlayZone(head);
            p.Position = outOfZone ? PositionState.OutOfZone : s.OutOfPlay ? PositionState.OutOfPlay : VerticalSystem.BasePosition(p);

            // --- Mains près ou dans un décor
            for (int h = 0; h < 2; h++)
            {
                float d = arena.DistanceToSolid(p.Hands[h].Origin);
                bool near = d <= safety.DecorHandGlow;
                s.HandIn[h] = d <= 0.001f;
                if (near && !s.HandNear[h]) GameEvents.RaiseDecorHandNear(p, h);
                s.HandNear[h] = near;
            }
        }
    }
}
