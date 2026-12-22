using Godot;
using System.Collections.Generic;

namespace EvaArene;

/// <summary>Le poignet suit le capteur. Les carters reprennent les deux segments
/// réellement calculés sur l'avatar, avec la même peinture et les mêmes doigts.</summary>
internal sealed class FirstPersonGlove
{
    internal readonly Node3D Model;
    readonly Transform3D modelFromWrist;
    readonly Node3D root;
    readonly MeshInstance3D upper, lower;
    readonly InterceptorHands fingers;
    readonly int sign, side;
    readonly List<MeshInstance3D> meshes = new();
    readonly List<(StandardMaterial3D Mat, Color Albedo, Color Light, float Power)> paint = new();
    Skeleton3D? bodyRig;
    int shoulderBone, elbowBone;
    Team team;
    int slot = -1;
    bool grey;
    float proximity;

    internal FirstPersonGlove(Node3D root, bool left, Team team)
    {
        this.root=root;
        side=left ? 0 : 1;
        sign=left ? -1 : 1;
        string asset=left ? "res://assets/studio/Paume-L.glb" : "res://assets/studio/Paume-R.glb";
        Model=GD.Load<PackedScene>(asset).Instantiate<Node3D>();
        Model.Name=left ? "GantGauche" : "GantDroit";
        root.AddChild(Model);
        var rig=(Skeleton3D)Model.FindChildren("*","Skeleton3D",true,false)[0];
        var wrist=rig.FindBone(left ? "hand_l" : "hand_r");
        fingers=new InterceptorHands(rig,side);
        modelFromWrist=(Model.GlobalTransform.AffineInverse()*rig.GlobalTransform*rig.GetBoneGlobalRest(wrist)).AffineInverse();
        upper=(MeshInstance3D)Model.FindChild("Bras",true,false);
        lower=(MeshInstance3D)Model.FindChild("AvantBras",true,false);
        upper.Visible=lower.Visible=false;
        foreach (var node in Model.FindChildren("*","MeshInstance3D",true,false))
        {
            var mesh=(MeshInstance3D)node;
            mesh.ExtraCullMargin=.25f;
            if (Halle.Mobile) mesh.LodBias=QuestFrameBudget.Busy;
            mesh.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            meshes.Add(mesh);
        }
        SetTeam(team);
    }

    internal void SetTeam(Team value, int number=0)
    {
        if (value==team && slot==number) return;
        team=value;
        slot=number;
        paint.Clear();
        var palette=new Dictionary<StandardMaterial3D,StandardMaterial3D>();
        foreach (var mesh in meshes)
        {
            for (int i=0;i<mesh.Mesh.GetSurfaceCount();i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D src) continue;
                if (!palette.TryGetValue(src,out var mat))
                {
                    mat=AvatarBody.RobotMaterial(src,team,slot);
                    mat.DistanceFadeMode=BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
                    mat.DistanceFadeMinDistance=.067f;
                    mat.DistanceFadeMaxDistance=.112f;
                    palette.Add(src,mat);
                    paint.Add((mat,mat.AlbedoColor,mat.Emission,mat.EmissionEnabled ? mat.EmissionEnergyMultiplier : 0f));
                }
                mesh.SetSurfaceOverrideMaterial(i,mat);
            }
        }
        RefreshPaint();
    }

    void RefreshPaint()
    {
        foreach (var p in paint)
        {
            p.Mat.AlbedoColor=grey ? p.Albedo.Lerp(new Color(.29f,.31f,.34f),.82f) : p.Albedo;
            // Garder le même shader lors du passage en zone de prise.
            p.Mat.EmissionEnabled=true;
            p.Mat.Emission=proximity>0 ? new Color(.21f,.78f,1f) : p.Light;
            p.Mat.EmissionEnergyMultiplier=proximity>0 ? proximity*.82f : p.Power;
        }
    }

    internal void SetGreyed(bool value)
    {
        if (grey==value) return;
        grey=value;
        RefreshPaint();
    }

    internal void Curl(float held,float grip=0,float index=0,float near=0)
    {
        fingers.Apply(side,held,grip,index);
        if (Mathf.IsEqualApprox(proximity,near)) return;
        proximity=near;
        RefreshPaint();
    }

    internal void Mount(Transform3D contact)
    {
        Model.Transform=GlovePose.TrackedWrist(contact,sign)*modelFromWrist;
    }

    internal void Place(Vector3 centre, Basis basis)
    {
        var palm=GlovePose.Centre(sign,Tuning.C.Throw.BallRadius);
        Model.Transform=new Transform3D(basis,centre - basis*palm)*modelFromWrist;
    }

    // Les maillages sont déjà exprimés dans le repère local des os.
    // Adapter uniquement leur longueur à la distance entre les pivots.
    static void Segment(MeshInstance3D mesh, Vector3 start, Vector3 end, Basis frame, float rest)
    {
        Vector3 span=end-start;
        float len=span.Length();
        mesh.Visible=span.IsFinite() && len>.07f && len<.56f;
        if (!mesh.Visible) return;
        var y=span/len;
        var x=frame.X.Slide(y);
        if (x.LengthSquared()<.0001f) x=y.Cross(frame.Z);
        x=x.Normalized();
        mesh.GlobalTransform=new Transform3D(new Basis(x,y*(len/rest),x.Cross(y)),start);
    }

    internal void Fit(AvatarBody body)
    {
        if (body.Skel is not Skeleton3D rig) return;
        if (bodyRig!=rig)
        {
            bodyRig=rig;
            shoulderBone=rig.FindBone(side==0 ? "upperarm_l" : "upperarm_r");
            elbowBone=rig.FindBone(side==0 ? "lowerarm_l" : "lowerarm_r");
        }
        if (shoulderBone<0 || elbowBone<0) return;
        if (body.Subject is Player player) SetTeam(player.Team,player.Slot);
        var shoulder=rig.GlobalTransform*rig.GetBoneGlobalPose(shoulderBone);
        var elbow=rig.GlobalTransform*rig.GetBoneGlobalPose(elbowBone);
        Segment(upper,shoulder.Origin,elbow.Origin,shoulder.Basis,.290f);
        Segment(lower,elbow.Origin,Model.GlobalPosition,elbow.Basis,.255f);
    }

    internal void Sleeve(Vector3 elbow,Vector3 shoulder)
    {
        var pivot=root.ToGlobal(elbow);
        Segment(upper,root.ToGlobal(shoulder),pivot,root.GlobalBasis,.290f);
        Segment(lower,pivot,Model.GlobalPosition,root.GlobalBasis,.255f);
    }
}
