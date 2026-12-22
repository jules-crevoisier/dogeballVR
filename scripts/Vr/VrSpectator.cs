using Godot;

namespace EvaArene;

/// <summary>Loge fixe en bord de piste. Le casque n'a aucun siège dans la simulation.</summary>
public partial class VrSpectator : Node3D
{
    const float StageHeight=3.91f;
    static readonly Vector3 Station=new(0,0,10.06f);
    readonly HeadsetScore score=new() { Name="MarqueurLoge" };
    VrRig rig=null!;
    bool placed,previousY=true;

    internal static void Create(Main game)
    {
        var rig=new VrRig { Name="VrRig",Simulated=!Main.VrActive };
        game.AddChild(rig);
        game.AddChild(new VrSpectator { Name="Loge",rig=rig });
    }

    public override void _Ready()
    {
        Position=Station+Vector3.Up*StageHeight;
        // La rambarde se place une fois à l'entrée, assez près du point de
        // vue pour libérer aussi la ligne de touche du premier plan.
        var box=Halle.Model(this,"loge");
        box.Position=Vector3.Back*.266f;
        var plate=Halle.Mark(this,"Y     RETOUR AU LOBBY",new(0,.801f,-.698f),0,.072f,new Color("ffe6aa"));
        plate.Rotation=new(-1.0608f,0,0);
        AddChild(score);
        score.AddToGroup("BandeauxMatch");
        // Panneau ancré à la loge, jamais à la tête ou à la caméra de télévision.
        score.Position=new(0,1.892f,-3.18f);
        score.Scale=Vector3.One*1.93f;
        rig.Camera.MakeCurrent();
        AddChild(new PlayTrace { Name="SuiviPublic",Rig=rig,AutoStart=Main.VrActive });
    }

    public override void _PhysicsProcess(double delta)
    {
        var local=rig.HeadLocal;
        if (!placed && local.Origin.Y>.35f && Mathf.Abs(local.Basis.Z.Y)<.98f)
        {
            PlayArea.Calibrate(local.Origin,-local.Basis.Z,Station,Vector3.Forward);
            rig.BeginPlay();
            rig.PlaceOrigin(StageHeight);
            placed=true;
        }
        foreach(var hand in rig.Hands)
        {
            hand.Holding=false;
            hand.Tick(GameClock.Now,(float)delta);
        }
        if (MatchDirector.Current is { } m) score.UpdateScore(m,null);
        var left=rig.Controllers[0];
        bool y=left.IsButtonPressed("by_button");
        if (y && !previousY && !MatchOverlay.BlockShortcuts && (rig.Simulated || left.GetHasTrackingData()))
            Main.Instance?.BackToLobby();
        previousY=y;
    }
}
