using Godot;
using System.Collections.Generic;
namespace EvaArene;

/// <summary>Repères d'équipe dans la scène et état de la balle sous le regard. Le poignet reste réservé aux vies.</summary>
public partial class AimDisplay : Node3D
{
    readonly Dictionary<Player, Label3D> tags = new();
    Node3D meter = null!;
    Label3D status = null!, help = null!;
    MeshInstance3D fill = null!, reticle = null!;
    ShaderMaterial ink = null!, sight = null!;
    static readonly Color Friend = new("5cffd5"), Hostile = new("ff835c"), Gold = new("ffd562");
    static Label3D Word(Node3D parent, Vector3 pos, float size, int order)
    {
        var label = ArenaUi.Text(parent, "", pos, size, Colors.White, true, order);
        label.Font = GD.Load<Font>("res://assets/fonts/Anton-Regular.ttf");
        label.OutlineModulate = ArenaUi.Ink;
        label.OutlineSize = 15;
        label.OutlineRenderPriority = order-1;
        return label;
    }

    public override void _Ready()
    {
        meter = new Node3D { Position = new(0, -.412f, -1.55f) };
        AddChild(meter);
        status = Word(meter,new(0,.064f,0), .063f, 104);
        help = Word(meter,new(0,-.069f,0), .052f, 104);
        ArenaUi.Plate(meter, new(.546f,.04f), new(0,0,-.002f), ArenaUi.Ink, 0, 100);
        fill = ArenaUi.Plate(meter, new(.52f,.021f), Vector3.Zero, ArenaUi.Lime, 4, 101);
        ink = (ShaderMaterial)fill.MaterialOverride;
        ArenaUi.Plate(meter,new(.012f,.026f), new(0,0,.001f), ArenaUi.Ink, 4, 102);
        sight = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lock.gdshader"), RenderPriority = 32 };
        reticle = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = sight, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(reticle);
        Visible = false;
    }

    internal void Refresh(Player p, Camera3D cam)
    {
        bool held = p.HeldBall != null && p.HandsActive;
        bool counter = held && p.CounterTarget != null && !p.CounterTarget.IsGhost;
        Player? target = counter ? p.CounterTarget : p.LockTarget;
        bool blocked = !counter && p.LockBlocked;
        bool lesson = ShowcaseDirector.Instance?.Tuto != null;
        Player? mate = null;
        foreach (var other in Player.All)
        {
            if (other == p) continue;
            bool ally = other.Team == p.Team;
            if (ally) mate = other;
            if (!tags.TryGetValue(other, out var label))
            {
                label = Word(this, Vector3.Zero, .135f, 28);
                label.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
                tags.Add(other, label);
            }
            Vector3 at = other.HeadPos + Vector3.Up*.295f;
            float d = cam.GlobalPosition.DistanceTo(at);
            label.Visible = other.IsVisibleInTree() && !other.IsGhost && !cam.IsPositionBehind(at) && d > .7f;
            if (!label.Visible) continue;
            label.GlobalPosition = at;
            label.GlobalBasis = Basis.Identity.Scaled(Vector3.One * Mathf.Clamp(d*.245f,.65f,2.6f));
            bool human = other.IsHuman || other.RemoteHuman;
            string name = ally ? "ALLIÉ" : "RIVAL";
            string suffix = !lesson ? human ? "  J"+(other.Id+1) : "  BOT "+(other.Id+1) : "";
            string caption = ally && held && p.PassPossible(other) ? (Main.VrActive ? "A   PASSE" : "F   PASSE") :
                name + suffix + (other.HeldBall != null ? "   ●" : "");
            if (label.Text != caption) label.Text = caption;
            label.Modulate = ally ? Friend : held && target == other && !blocked ? ArenaUi.Lime : Hostile;
        }
        meter.Visible = held && (!lesson || ShowcaseDirector.Instance?.Tuto?.Step is 1 or 3);
        reticle.Visible = held && target != null;
        if (!held) return;
        float charge = p.Charge01;
        bool full = charge > .995f;
        Color color = blocked ? Hostile : full ? ArenaUi.Lime : Gold;
        if (target != null)
        {
            reticle.GlobalPosition = target.Torso + Vector3.Up*.09f;
            float d = cam.GlobalPosition.DistanceTo(reticle.GlobalPosition);
            reticle.GlobalBasis = cam.GlobalBasis.Scaled(Vector3.One * Mathf.Clamp(d*.174f,.68f,1.56f));
            sight.SetShaderParameter("accent", blocked ? Hostile : full ? ArenaUi.Lime : Gold);
            sight.SetShaderParameter("progress", charge);
            sight.SetShaderParameter("blocked", blocked);
        }
        if (!meter.Visible) return;
        ink.SetShaderParameter("accent", color);
        fill.Scale = new(Mathf.Max(.001f,charge),1,1);
        fill.Position = new(-.26f*(1-charge),0,0);
        string aim = blocked ? "OBSTACLE" : counter ? "CONTRE" : target == null ? "VISÉE LIBRE" :
            target.Team == p.Team ? "PASSE" : "VERROUILLÉ";
        string text = aim + (full ? "   /   MAX" : p.Armed ? "   /   CHARGE" : "   /   PRÊT");
        if (status.Text != text) status.Text = text;
        status.Modulate = color;
        help.Visible = !lesson && mate != null;
        bool quick = p.Compact && p.HeldBall?.Kind == BallKind.Normal && p.Driver is VrDriver { TriggerReady: true };
        if (help.Visible)
        {
            string hint = !p.HandTracked[(int)p.HeldHand] ? "MAIN HORS CHAMP" :
                quick ? (p.HeldHand == HandSide.Right ? "GÂCHETTE D.   /   TIR" : "GÂCHETTE G.   /   TIR") +
                    (p.PassPossible(mate!) ? "      A   /   PASSE" : "") :
                Main.VrActive && p.Compact && p.HeldBall?.Kind == BallKind.Normal ? "RELÂCHE LA POIGNÉE POUR TIRER" :
                mate!.IsGhost ? "ALLIÉ K.O." : mate.HeldBall != null ? "ALLIÉ AVEC BALLE" :
                !p.PassPossible(mate) ? "PASSE BLOQUÉE" : Main.VrActive ? "A   /   PASSE À L’ALLIÉ" : "F   /   PASSE À L’ALLIÉ";
            if (help.Text != hint) help.Text = hint;
            help.Modulate = Friend;
        }
    }
}
