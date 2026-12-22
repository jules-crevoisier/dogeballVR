using Godot;

namespace EvaArene;

/// <summary>Guide de lancer dans l'arène, masqué par les obstacles réels du niveau.
/// Le point de sortie reste une estimation avant l'ouverture de la main.</summary>
public partial class CurvePreview : MeshInstance3D
{
    readonly ImmediateMesh strip = new();
    readonly ShaderMaterial tape = new();
    ShotRoute route;
    Arena? lastCourt;
    bool lastTraining;
    Vector3 lastStart,lastEnd;
    float lastInput;
    public override void _Ready()
    {
        Mesh=strip;
        TopLevel=true;
        GlobalTransform=Transform3D.Identity;
        Visible=false;
        CastShadow=ShadowCastingSetting.Off;
        tape.Shader=GD.Load<Shader>("res://shaders/trajectoire.gdshader");
        tape.RenderPriority=19;
    }

    internal bool Plot(Player p,Camera3D camera,Player? target)
    {
        Visible=false;
        var turn=p.Turn;
        if (!turn.Aiming || turn.Amount==0 || p.HeldBall==null) return false;
        Vector3 flat=turn.Forward;
        var start=p.HeldBall.HoldPosition(p,p.HeldHand);
        var end=BasketHoops.Aim(p,out var rim) ? rim :
            target!=null ? Ball.ArcEndpoint(start,target,13f) : Ball.FreeEndpoint(start,flat,flat*13);
        var court=Arena.Current;
        // Une pose stable conserve son calcul. Le tir définitif repart toujours
        // de la paume mesurée au lâcher et ne réutilise jamais ce cache.
        if (route.Attempts==0 || lastCourt!=court || lastTraining!=(court?.Training==true) ||
            lastInput!=turn.Amount || start.DistanceSquaredTo(lastStart)>.000225f ||
            end.DistanceSquaredTo(lastEnd)>.0004f)
        {
            if (!ShotRoute.TryPlan(court,start,end,turn.Amount,out route)) return false;
            lastCourt=court; lastTraining=court?.Training==true;
            lastStart=start; lastEnd=end; lastInput=turn.Amount;
        }
        var guide=route.Arc;
        float limit=route.Limit;
        if (limit<=0) return true;
        var eye=camera.GlobalPosition;
        const int steps=40;
        strip.ClearSurfaces();
        strip.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip,tape);
        for(int i=0;i<=steps;i++)
        {
            float u=(float)i/steps;
            float k=u*limit;
            Vector3 pt=guide.Point(k)+(start-guide.Start)*(1-k);
            var toward=eye-pt;
            var across=guide.Tangent(k).Cross(toward);
            float width=Mathf.Clamp(toward.Length()*.0088f,.019f,.075f);
            var side=(across.LengthSquared()<1e-6f?Vector3.Up:across.Normalized())*width;
            strip.SurfaceSetUV(new(u,-1));strip.SurfaceAddVertex(pt-side);
            strip.SurfaceSetUV(new(u, 1));strip.SurfaceAddVertex(pt+side);
        }
        strip.SurfaceEnd();
        tape.SetShaderParameter("length_m",guide.Length*limit);
        tape.SetShaderParameter("stop",limit<1);
        tape.SetShaderParameter("travel",(float)(GameClock.Now%10));
        Visible=true;
        return limit<1;
    }
}
