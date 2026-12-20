using Godot;

namespace EvaArene;

/// <summary>
/// Colle du casque (intégration) : recalage aux deux gâchettes, pointeur laser des menus (main droite), déplacement salon
/// aux joysticks avec vignette de confort, et montre ancrée au poignet gauche du rig.
/// </summary>
public partial class VrGlue : Node3D
{
    public VrRig Rig = null!;
    public Player Wearer = null!;
    readonly SalonMove salon = new();
    readonly StepWalk steps = new();
    bool walking;
    int pointerHand = 1;
    VrPointer? pointer;
    ShaderMaterial? vignette;

    public override void _Ready()
    {
        VrDriver.CalibrationHook = (p, both, head, facing) => Calibration.TryCalibrate(p, both, head, facing);
        pointer = new VrPointer { Name = "Pointeur" };
        AddChild(pointer);
        pointer.Init(Rig.Controllers[1], () => VrDriver.RightTrigger);

        var shader = new Shader
        {
            Code = "shader_type spatial; render_mode unshaded, cull_disabled, depth_test_disabled, blend_mix;\n" +
                   "uniform float amount = 0.0;\n" +
                   "void vertex() { POSITION = vec4(VERTEX.xy * 2.0, 0.0, 1.0); }\n" +
                   "void fragment() { float r = length(UV - vec2(0.5)) * 1.41; float a = smoothstep(1.0 - 0.6 * amount, 1.0 - 0.1 * amount, r) * amount; ALBEDO = vec3(0.0); ALPHA = a; }\n",
        };
        vignette = new ShaderMaterial { Shader = shader };
        Rig.Camera.AddChild(new MeshInstance3D
        {
            Name = "Vignette", Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = vignette,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 16384f,
        });
    }

    public override void _PhysicsProcess(double delta)
    {
        int hand = ShowcaseSettings.LeftHanded ? 0 : 1;
        if (pointer != null && hand != pointerHand)
        {
            pointerHand = hand;
            pointer.Init(Rig.Controllers[hand], () => Rig.Hands[hand].TriggerValue >= Tuning.C.Vr.GrabOn);
        }
        if (pointer != null) pointer.Active = MatchDirector.Current == null || MatchDirector.Current.Phase is not (MatchPhase.Playing or MatchPhase.Overtime);
        if (Main.Salon && IsInstanceValid(Wearer) && Wearer.IsHuman &&
            Wearer.Position != PositionState.TrackingLost && ShowcaseDirector.Instance?.Menu == null)
        {
            var move = Rig.Controllers[0].GetVector2("primary");
            float turn = Rig.Controllers[1].GetVector2("primary").X;
            bool held = Rig.Controllers[0].IsButtonPressed("ax_button") && Wearer.HandTracked[0]
                && move.Length() < Tuning.C.Salon.StickDead;
            float pace = steps.Sample((float)delta, Rig.HeadLocal.Origin.Y, held);
            if (walking && pace == 0) salon.Stop();
            walking = pace > 0;
            if (walking) move = new Vector2(0, pace);
            salon.Step(delta, move, turn, Wearer.HeadPos, Wearer.Gaze, ShowcaseSettings.TurnSpeed);
            vignette?.SetShaderParameter("amount", salon.Vignette);
        }
        else
        {
            steps.Reset();
            walking = false;
            salon.Stop();
            vignette?.SetShaderParameter("amount", 0f);
        }
    }
}
