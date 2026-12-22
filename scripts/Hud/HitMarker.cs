using Godot;
namespace EvaArene;

/// <summary>Une seule croix en relief au point d'impact confirmé par le jeu.
/// Deux yeux voient la même position. Pas d'animation de la caméra ni de flash plein écran.</summary>
internal sealed class HitMarker
{
    readonly ShaderMaterial face=new() {Shader=GD.Load<Shader>("res://shaders/touche.gdshader"), RenderPriority=96};
    readonly MeshInstance3D mark;
    Vector3 point;
    double start=double.NegativeInfinity;
    float duration;
    internal bool Visible => mark.Visible;
    internal bool Knockout {get; private set;}

    internal HitMarker(Node3D owner)
    {
        mark=new MeshInstance3D {
            Name="ImpactConfirme", Visible=false, Mesh=new QuadMesh {Size=Vector2.One},
            MaterialOverride=face, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        owner.AddChild(mark);
        mark.TopLevel=true;
    }

    internal void Confirm(Player? viewer,Player victim,Player? shooter,Vector3 at)
    {
        if(viewer==null || shooter!=viewer || victim==viewer || viewer.Team==victim.Team || !at.IsFinite()) return;
        Knockout=victim.Hearts<=0;
        point=at;
        start=GameClock.Now;
        duration=Knockout ? .43f : .285f;
        face.SetShaderParameter("knockout",Knockout);
        face.SetShaderParameter("strength",Mathf.Lerp(.54f,1f,FxKit.Flash));
    }

    internal void Draw(Camera3D camera,bool active)
    {
        float elapsed=(float)(GameClock.Now-start);
        if(!active || elapsed>=duration || elapsed<0)
        {
            if(mark.Visible) mark.Visible=false;
            start=double.NegativeInfinity;
            return;
        }
        var ray=point-camera.GlobalPosition;
        float range=ray.Length();
        mark.Visible=range>.001f && !camera.IsPositionBehind(point);
        if(!mark.Visible) return;
        // À bout portant, reculer le signe sur le même rayon pour limiter la convergence.
        float depth=Mathf.Max(range,1.3f);
        mark.GlobalTransform=new Transform3D(camera.GlobalBasis.Scaled(Vector3.One*(depth*.086f)),
            camera.GlobalPosition+ray*(depth/range));
        face.SetShaderParameter("age",elapsed/duration);
    }
}
