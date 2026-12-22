using Godot;

namespace EvaArene;

/// <summary>Échauffement au centre de la halle. Les pieds et la caméra restent fixes.</summary>
public partial class GalleryIdle : Node
{
    Skeleton3D rig = null!;
    int side;
    Bone face, chest, arm, elbow, freeElbow, freeArm;
    float clock;
    InterceptorHands hands = null!;
    readonly struct Bone
    {
        readonly int id;
        readonly Basis bind, inverse;
        public Bone(Skeleton3D sk, string key)
        {
            id=sk.FindBone(key);
            inverse=(Halle.StudioFront.Basis*sk.GetBoneGlobalRest(id).Basis).Orthonormalized().Transposed();
            bind=sk.GetBonePose(id).Basis.Orthonormalized();
        }
        public void Add(Skeleton3D sk,Vector3 r)
        {
            var b=bind*inverse*Basis.FromEuler(r)*inverse.Transposed();
            sk.SetBonePoseRotation(id,b.Orthonormalized().GetRotationQuaternion().Normalized());
        }
    }

    internal void Fit(Skeleton3D sk, int s)
    {
        rig=sk;
        side=s;
        string near=s<0?"_r":"_l", far=s<0?"_l":"_r";
        face=new(sk,"Head");
        chest=new(sk,"chest");
        hands=new InterceptorHands(sk);
        hands.Apply(s<0?1:0,0,.12f,.1f);
        arm=new(sk,"upperarm"+near);
        elbow=new(sk,"lowerarm"+near);
        freeArm=new(sk,"upperarm"+far);
        freeElbow=new(sk,"lowerarm"+far);
        _Process(0);
    }

    public override void _Process(double delta)
    {
        if (delta > 0 && (Tuning.C.Feel.ReduceFlashes || !rig.IsVisibleInTree())) return;
        clock+=(float)delta;
        float t=clock+side*2.1f;
        float breathe=Mathf.Sin(t*1.72f);
        float glance=Mathf.SmoothStep(.36f,.93f,Mathf.Sin(t*.85f-.41f));
        float check=Mathf.SmoothStep(.52f,.96f,Mathf.Cos(t*1.074f));
        chest.Add(rig,new((side<0?.045f:-.035f)+.021f*breathe,side*(.068f+.028f*breathe),side*.019f*breathe-.031f));
        face.Add(rig,new(-.14f*check,side*(.14f*glance-.185f*check),side*.058f*breathe));
        arm.Add(rig,new((side<0?-.21f:.123f)+.04f*breathe,side*.141f,-side*.049f));
        elbow.Add(rig,new((side<0?.29f:-.378f)+.046f*breathe+.153f*check,side*.175f,0));
        freeArm.Add(rig,new((side<0?-.151f:-.61f)-.048f*breathe,0,side*.062f));
        freeElbow.Add(rig,new(side<0?.049f+.044f*breathe:.917f,side*.103f,side>0?.11f:0));
        float bend=side<0?.24f:.69f+.065f*breathe;
        hands.Apply(side<0?0:1,0,bend,bend);
    }
}
