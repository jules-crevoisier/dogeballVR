using Godot;
using System.Collections.Generic;
namespace EvaArene;

/// <summary>Repères d'équipe dans la scène et état de la balle sous le regard. Le poignet reste réservé aux vies.</summary>
public partial class AimDisplay : Node3D
{
    readonly Dictionary<Player, Label3D> tags = new();
    readonly CurvePreview preview=new() { Name="Trajectoire" };
    PassIndicator partner=null!;
    Node3D meter = null!;
    Label3D status = null!;
    MeshInstance3D reticle = null!;
    ShaderMaterial ink = null!, sight = null!;
    static readonly Color Teal=new("3bb2b8"), Amber=new("e69a45"), Ink=new("1a1e24"), Paper=new("f4f5f7");
    static Label3D Word(Node3D parent, Vector3 pos, float size, int order)
    {
        var label = ArenaUi.Text(parent, "", pos, size, Colors.White, true, order);
        label.OutlineModulate = new Color(Ink,.82f);
        label.OutlineSize = order>=100 ? 11 : 9;
        label.OutlineRenderPriority = order-1;
        return label;
    }

    public override void _Ready()
    {
        meter=new Node3D { Name="Charge", Position=new(0,Main.HeadsetView ? -.752f : -1.085f,-1.55f) };
        AddChild(meter);
        status=Word(meter,new(0,-.084f,0),.046f,106);
        ink=new ShaderMaterial {Shader=GD.Load<Shader>("res://shaders/jauge.gdshader"), RenderPriority=101};
        meter.AddChild(new MeshInstance3D{Mesh=new QuadMesh{Size=new Vector2(.66f,.132f)},
            Position=new(0,0,-.005f),MaterialOverride=ink,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        sight = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lock.gdshader"), RenderPriority = 32 };
        reticle = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = sight, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(reticle);
        AddChild(preview);
        partner=new PassIndicator(this);
        Visible = false;
    }

    internal void Refresh(Player p, Camera3D cam)
    {
        bool held = p.HeldBall != null && p.HandsActive;
        bool turning=held && p.Turn.Aiming;
        bool counter = held && !turning && p.CounterTarget != null && !p.CounterTarget.IsGhost;
        Player? target = counter ? p.CounterTarget : p.LockTarget;
        if (target != null && target.Team != p.Team && !p.Sees(target)) target = null;
        if (turning && target?.Team==p.Team) target=null;
        if (turning && p.Turn.Focus is { } focus && p.Sees(focus)) target=focus;
        bool basket = BasketHoops.Aim(p,out _);
        if (basket) target=null;
        bool obstruction=preview.Plot(p,cam,target);
        bool blocked = turning && p.Turn.Amount!=0 ? obstruction : target != null && !counter && p.LockBlocked;
        bool lesson = ShowcaseDirector.Instance?.Tuto != null;
        bool showPass=false;
        foreach (var other in Player.All)
        {
            if (other == p) continue;
            bool ally = other.Team == p.Team;
            if (!tags.TryGetValue(other, out var label))
            {
                label = Word(this, Vector3.Zero, .108f, 28);
                label.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
                tags.Add(other, label);
            }
            if (basket) { label.Visible=false; continue; }
            float range=cam.GlobalPosition.DistanceTo(other.HeadPos);
            Vector3 at = other.HeadPos + Vector3.Up*(Mathf.Clamp(Gags.StackTop(other) + .06f, .27f, .7f) + range*.025f);   // au-dessus des canards-trophées
            if (other.HandsState==HandsState.Stunned) at+=Vector3.Up*.20f;
            if ((ally || MatchDirector.Current?.Binome==true) && held && !lesson && partner.Available(p,other))
            {
                partner.Show(cam,at);
                label.Visible=false;
                showPass=true;
                continue;
            }
            float d = cam.GlobalPosition.DistanceTo(at);
            label.Visible = (other!=target || ally || other.HandsState==HandsState.Stunned) && (!lesson || (ally && !held)) && other.IsVisibleInTree() && !other.IsGhost && !cam.IsPositionBehind(at) && d > .7f && (ally || p.Sees(other));
            if (!label.Visible) continue;
            label.GlobalPosition = at;
            label.GlobalBasis = Basis.Identity.Scaled(Vector3.One * Mathf.Clamp(d*.245f,.65f,2.6f));
            bool human = other.IsHuman || other.RemoteHuman;
            string caption = ally ? "Allié" : (human ? "Joueur " : "Bot ")+other.SeatNumber;
            if (other.HandsState==HandsState.Stunned) caption="Étourdi";
            if (label.Text != caption) label.Text = caption;
            label.Modulate = ally ? Teal.Lightened(.5f) : Paper;
        }
        if (!showPass) partner.Hide();
        bool tracking=held && !p.HandTracked[(int)p.HeldHand];
        meter.Visible = held && (!lesson || ShowcaseDirector.Instance?.Tuto?.Step is 1 or 3 or 7);
        reticle.Visible = meter.Visible && !tracking;
        if (!held) return;
        bool relay = p.RelayReady;
        float charge = relay ? Mathf.Clamp((float)(p.AssistUntil - GameClock.Now) / Mathf.Max(.001f,Tuning.C.Throw.AssistWindow),0f,1f) : p.Charge01;
        bool noArc=turning && p.Turn.Amount!=0 && !preview.Visible && !blocked;
        Color color = blocked || noArc ? Amber : Teal;
        if (target != null)
        {
            reticle.GlobalPosition = target.Torso + Vector3.Up*.09f;
            float d = cam.GlobalPosition.DistanceTo(reticle.GlobalPosition);
            reticle.GlobalBasis = cam.GlobalBasis.Scaled(Vector3.One * Mathf.Clamp(d*.157f,.23f,1.82f));
        }
        if (!meter.Visible) return;
        if (target==null)
            reticle.GlobalTransform=cam.GlobalTransform*new Transform3D(Basis.Identity.Scaled(Vector3.One*.245f),new(0,0,-1.55f));
        sight.SetShaderParameter("accent",color);
        sight.SetShaderParameter("progress",charge);
        sight.SetShaderParameter("blocked",blocked || noArc);
        sight.SetShaderParameter("locked",target!=null);
        ink.SetShaderParameter("accent",relay ? Teal : Amber);
        ink.SetShaderParameter("charge",charge);
        ink.SetShaderParameter("turning",turning);
        ink.SetShaderParameter("steer",p.Turn.Progress);
        ink.SetShaderParameter("lob",turning && p.Turn.IsLob);
        ink.SetShaderParameter("blocked",blocked || noArc || tracking);
        // Une seule consigne à la fois. La leçon conserve son propre guidage vocal et mural.
        string text = tracking ? "Main hors champ" : blocked ? "Obstacle · change de trajectoire" :
            noArc ? "Cible trop proche · tir droit" : counter ? "Contre" :
            basket ? "Panier · vise le cercle" :
            !turning && BasketHoops.Aim(p,out _,false) ? "Panier · serre les deux poignées" :
            turning ? p.Turn.IsLob ? "Lob" : p.Turn.Amount<0 ? "Courbe gauche" :
                p.Turn.Amount>0 ? "Courbe droite" : "Pivote pour courber" :
            relay ? "Reprise +1" : lesson ? LessonHint(p) : "";
        status.Visible=text.Length>0;
        if (status.Text != text) status.Text = text;
        status.Modulate=blocked || tracking || noArc ? Amber.Lightened(.34f) : Paper;
    }

    static string LessonHint(Player p) => ShowcaseDirector.Instance?.Tuto?.Step switch {
        7=>Main.HeadsetView ? "Une poignée pour courber · deux pour lober" : "Maj + pivot",
        3=>Main.HeadsetView ? "Relâche l’index pour contrer" : "Relâche le clic pour contrer",
        1 when Main.HeadsetView && !p.Grab[(int)p.HeldHand]=>"Maintiens l’index",
        1 when p.Armed && p.Charge01>=.995f=>Main.HeadsetView ? "Lance en relâchant l’index" : "Relâche le clic",
        _=>""
    };
}
