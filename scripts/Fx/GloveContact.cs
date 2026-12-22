using Godot;

namespace EvaArene;

/// <summary>Retour visuel local commun au PC et au casque, prêt avant le premier ballon.</summary>
public partial class GloveContact : MeshInstance3D
{
    readonly ShaderMaterial face=new();
    double began=double.NegativeInfinity;
    bool parry, primed;
    Ball? caught;
    Vector3 point;
    static readonly StringName TimeKey="t", ParryKey="parry", PerfectKey="perfect", GainKey="gain";

    public override void _Ready()
    {
        face.Shader=GD.Load<Shader>("res://shaders/contact.gdshader");
        face.RenderPriority=11;
        MaterialOverride=face;
        Mesh=new QuadMesh { Size = Vector2.One * .52f };
        CastShadow=ShadowCastingSetting.Off;
        // Passe transparente pour que le premier catch n'initialise aucun shader.
        Position=new Vector3(0,0,-1);
        Visible=true;
    }

    public void ShowAt(Ball ball, bool deflect, bool perfect=false)
    {
        if (!IsInstanceValid(ball) || !ball.IsInsideTree()) return;
        point=ball.GlobalPosition;
        began=GameClock.Now;
        parry=deflect;
        caught=deflect ? null : ball;
        face.SetShaderParameter(ParryKey,deflect);
        face.SetShaderParameter(PerfectKey,perfect);
    }

    public void Draw(Camera3D camera,bool active)
    {
        if(!primed) { primed=true;return; }
        float t=(float)(GameClock.Now-began)/(parry?.231f:.26f);
        if (!active || t is < 0 or >= 1)
        {
            Visible=false;
            caught=null;
            return;
        }
        if(IsInstanceValid(caught) && caught!.State==BallState.Held)
            point=caught.MatchShell?.GlobalPosition ?? caught.GlobalPosition;
        float depth=-camera.ToLocal(point).Z;
        Visible=depth>.23f;
        if(!Visible)return;
        // Le repère parent suit la caméra, le point d'impact reste dans le monde.
        GlobalPosition=point;
        float gain=Mathf.SmoothStep(.23f,.47f,depth)*(Tuning.C.Feel.ReduceFlashes?.35f:.89f);
        face.SetShaderParameter(GainKey,gain);
        face.SetShaderParameter(TimeKey,t);
    }
}
