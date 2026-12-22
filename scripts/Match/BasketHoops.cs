using System;
using Godot;

namespace EvaArene;

public partial class MatchDirector
{
    internal BasketHoops? Hoops { get; private set; }

    // Aucune collision derrière les joueurs lors d'un passage au match.
    // La régie peut également masquer les paniers pour un ancien casque.
    internal void SyncHoops(bool supported)
    {
        bool show = Binome && supported && arena?.Gallery == true;
        if (show && Hoops == null)
        {
            Hoops = new BasketHoops { Name = "Paniers" };
            AddChild(Hoops);
        }
        else if (!show && Hoops != null)
        {
            RemoveChild(Hoops);
            Hoops.QueueFree();
            Hoops = null;
        }
    }
}

/// <summary>Atelier binôme. Seule la simulation du PC valide le passage
/// descendant. L'état du filet et les points sont indépendants des K.O.</summary>
internal partial class BasketHoops : Node3D
{
    internal static event Action<Player, Vector3, int>? Scored;
    internal const float Radius = .4f, Tube = .023f;
    internal static Vector3 Centre(int side) => new(side*6.66f,3.05f,0f);
    readonly int[] totals = new int[2];
    internal int Total(Team team) => totals[(int)team];
    internal void ResetScores()
    {
        if (totals[0]==0 && totals[1]==0) return;
        Array.Clear(totals);
        UpdateTotals();
    }

    // Seules les deux poignées autorisent l'aide au panier. Le regard règle
    // la visée latérale et le lâcher ajoute une part de l'écart de la main.
    internal static bool Aim(Player who, out Vector3 end, bool requireLob = true)
    {
        end = default;
        if (requireLob && !who.Turn.IsLob || who.HeldBall==null || !who.IsHuman ||
            MatchDirector.Current?.Hoops == null) return false;
        var rim = Centre(who.Gaze.X < 0 ? -1 : 1);
        var line = rim - who.HeadPos;
        float distance = line.Length();
        if (distance < 2.5f || who.Gaze.Dot(line.Normalized()) < .9962f) return false;
        var right = line.Cross(Vector3.Up).Normalized();
        end = rim + right * (.46f * distance * who.Gaze.Dot(right));
        return true;
    }

    internal static bool Crosses(Vector3 start, Vector3 end, Vector3 centre, float ballRadius)
    {
        if (start.Y <= centre.Y || end.Y > centre.Y) return false;
        float t = (start.Y - centre.Y) / (start.Y - end.Y);
        float clearance = Radius - Tube - ballRadius;
        return clearance > 0 && start.Lerp(end,t).DistanceSquaredTo(centre) < clearance * clearance;
    }

    internal bool TryScore(Ball ball, Vector3 start, Vector3 end)
    {
        if (RoomClient.Current != null || ball.Kind != BallKind.Normal || ball.State != BallState.Flying ||
            ball.IsPass || ball.LastThrower is not { IsHuman:true } who ||
            MatchDirector.Current is not { Binome:true, Phase:MatchPhase.Playing }) return false;
        var rim = Centre(end.X < 0 ? -1 : 1);
        if (!Crosses(start,end,rim,ball.Radius)) return false;
        // Le filet enlève l'énergie latérale. Une balle passée ne peut ni
        // blesser le partenaire en dessous ni compter deux fois au rebond.
        ball.GlobalPosition = end;
        ball.State = BallState.Loose;
        ball.Target = null;
        ball.EndThreat();
        ball.Velocity = Vector3.Down * 3.2f + ((rim-end) * new Vector3(1,0,1)) * 2.6f;
        ball.Spin = Vector3.Zero;
        Apply(who, rim, Total(who.Team) + 1, true);
        return true;
    }

    internal void Apply(Player who, Vector3 rim, int score, bool celebrate)
    {
        if (score <= Total(who.Team)) return;
        totals[(int)who.Team] = score;
        UpdateTotals();
        if (!celebrate) return;
        Celebrate(rim,who.Team);
        if (who.IsHuman && !RoomHost.Wanted) MatchOverlay.Message("Panier  +1",ArenaUi.Gold);
        if (Main.Flags.Contains("room-test")) GD.Print($"[Panier] J{who.SeatNumber} total {score}");
        Scored?.Invoke(who,rim,score);
    }
}

public partial class Player
{
    bool TryBasketShot(Ball ball, Vector3 dir, float gesture, Vector3 spin)
    {
        if (!BasketHoops.Aim(this,out var end) || dir.Dot(Gaze)<-.1f) return false;
        var line = end - ball.GlobalPosition;
        var right = line.Cross(Vector3.Up).Normalized();
        float miss = dir.Dot(right) * Mathf.Min(.87f, .09f * line.Length());
        end += right * miss;
        float speed = Mathf.Clamp(7.5f + .8f*gesture, 8.5f, 15.5f);
        ball.Velocity = (end - ball.GlobalPosition).Normalized() * speed;
        ball.Spin = spin;
        LaunchBall(ball, null, 0, false, false, speed, TurnShot.Lob, end);
        return true;
    }
}
