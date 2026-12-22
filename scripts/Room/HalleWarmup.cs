using Godot;
namespace EvaArene;

/// <summary>Échauffement sur l'écran d'accueil de la salle. Ni joueur réseau ni balle de simulation.</summary>
public partial class HalleWarmup : Node3D
{
    const float Period = 2.45f;
    const float Release = 1.77f;
    float clock;
    Camera3D lens = null!;
    StudioBall ball = null!;
    Basis ballRest;
    TrailRibbon trail = null!;
    Athlete relais = null!, sillage = null!;
    Vector3 launch;
    bool thrown;

    sealed class Athlete
    {
        readonly int side;
        readonly Node3D body;
        readonly Skeleton3D rig;
        readonly InterceptorHands glove;
        readonly SoleContact frontMark,backMark;
        readonly Joint chest, head, nearArm, nearElbow, hand, farArm, farElbow, front, frontKnee, back, backKnee, frontFoot, backFoot;
        readonly struct Joint
        {
            readonly Skeleton3D skeleton;
            public readonly int Index;
            readonly Basis local, world;
            public Joint(Skeleton3D sk, string key)
            {
                skeleton=sk;
                Index=sk.FindBone(key);
                local=sk.GetBoneRest(Index).Basis.Orthonormalized();
                world=(Halle.StudioFront.Basis*sk.GetBoneGlobalRest(Index).Basis).Orthonormalized();
            }
            public void Rotate(float x, float y, float z)
            {
                var rot = Basis.FromEuler(new(x,y,z));
                skeleton.SetBonePoseRotation(Index,(local * world.Transposed() * rot * world).Orthonormalized().GetRotationQuaternion().Normalized());
            }
        }
        public Athlete(Node3D root, int s)
        {
            side=s;
            var team=s<0 ? Team.Orange : Team.Bleu;
            body=Halle.Presenter(root,team);
            body.Position=new(s*1.35f,0,s*.14f);
            body.Rotation=new(0,Mathf.Pi-s*.99f,0);
            Halle.Shadow(body,1);
            rig=(Skeleton3D)body.FindChildren("*","Skeleton3D",true,false)[0];
            glove = new InterceptorHands(rig);
            glove.Apply(s<0?0:1,0,.19f,.17f);
            string a=s<0 ? "_r" : "_l", b=s<0 ? "_l" : "_r";
            chest=new(rig,"chest"); head=new(rig,"Head");
            nearArm=new(rig,"upperarm"+a); nearElbow=new(rig,"lowerarm"+a); hand=new(rig,"hand"+a);
            farArm=new(rig,"upperarm"+b); farElbow=new(rig,"lowerarm"+b);
            front=new(rig,"thigh"+a); frontKnee=new(rig,"calf"+a);
            frontFoot=new(rig,"foot"+a); backFoot=new(rig,"foot"+b);
            frontMark = new SoleContact(root,rig,frontFoot.Index,1);
            backMark = new SoleContact(root,rig,backFoot.Index,1);
            back=new(rig,"thigh"+b); backKnee=new(rig,"calf"+b);
        }
        void Ground(Joint foot, float yaw, float roll)
        {
            var parent = rig.GetBoneGlobalPose(rig.GetBoneParent(foot.Index)).Basis.Orthonormalized();
            var target = new Basis(Vector3.Up,yaw) * new Basis(Vector3.Right,-roll) * rig.GetBoneGlobalRest(foot.Index).Basis.Orthonormalized();
            rig.SetBonePoseRotation(foot.Index,(parent.Transposed()*target).Orthonormalized().GetRotationQuaternion().Normalized());
        }
        public Vector3 Pose(float t)
        {
            float load = Mathf.SmoothStep(0,.64f,t)*(1-Mathf.SmoothStep(1.37f,Release,t));
            float follow = Mathf.SmoothStep(1.37f,Release,t)*(1-Mathf.SmoothStep(Release,2.77f,t));
            float wait = Mathf.SmoothStep(2.42f,3.15f,t)*(1-Mathf.SmoothStep(3.55f,4.78f,t));
            float breathe = .027f*Mathf.Sin(2*Mathf.Pi*t/(2*Period));
            float lean = .085f+.147f*follow+.062f*wait;
            chest.Rotate(-lean,side*(.29f*load-.255f*follow),side*(.07f*load-.05f*follow));
            head.Rotate(lean-.04f+breathe,side*(-.412f-.29f*load+.255f*follow),-.045f*side);
            nearArm.Rotate(1.02f-1.26f*load+.363f*follow-.71f*wait+breathe,side*.30f,-side*(-.06f+.22f*load));
            nearElbow.Rotate(.716f+1.288f*load-.532f*follow+.07f*wait,side*.04f,side*.14f);
            hand.Rotate(-.10f,side*1.30f,side*.065f);
            float gripAmount = 1 - Mathf.SmoothStep(Release - .04f,Release + .073f,t)
                + Mathf.SmoothStep(2*Period-.15f,2*Period-.01f,t);
            glove.Apply(side<0?1:0,gripAmount,0,0);
            farArm.Rotate(.29f+.63f*load-.77f*follow+.55f*wait,-side*.33f,side*.02f);
            farElbow.Rotate(1.04f-.56f*load-.59f*follow,-side*.14f,-side*.25f);
            front.Rotate(.484f-.082f*load,0,-side*.095f);
            frontKnee.Rotate(-.655f+.08f*load,0,0);
            back.Rotate(-.184f+.117f*load,0,side*.13f);
            backKnee.Rotate(-.219f-.154f*load,0,0);
            // Les chevilles compensent la flexion du genou. Le pied avant porte
            // le poids à l'envoi, la semelle arrière bascule sur la pointe.
            float height = .103f-rig.GetBoneGlobalPose(frontFoot.Index).Origin.Y;
            Ground(frontFoot,side*.134f,0f);
            float lift = height + rig.GetBoneGlobalPose(backFoot.Index).Origin.Y - .103f;
            Ground(backFoot,-side*.286f,-Mathf.Clamp(lift / .142f,-.21f,.31f));
            body.Position=new(side*(1.35f+.052f*load-.057f*follow),height,side*.14f);
            var toRoot=body.Transform*Halle.StudioFront;
            frontMark.Update(true,1,toRoot);
            backMark.Update(true,1,toRoot);
            var grip=rig.GlobalTransform*rig.GetBoneGlobalPose(hand.Index);
            return grip * GlovePose.Centre(-side,.09f);
        }
    }

    public override void _Ready()
    {
        relais=new Athlete(this,-1);
        sillage=new Athlete(this,1);
        ball=StudioBall.Mount(this,Tuning.C.Throw.BallRadius,0);
        ballRest=ball.Basis;
        trail=new TrailRibbon { Family=0, Color=ball.Accent, Width=.166f, Heat=.64f, Lifetime=.43f };
        AddChild(trail);
        lens=new Camera3D { Name="Echauffement", Fov=56 };
        AddChild(lens);
        lens.MakeCurrent();
        _Process(0);
    }
    public override void _Process(double delta)
    {
        clock+=(float)delta;
        float a=clock%(Period*2), b=(clock+Period)%(Period*2);
        var left=relais.Pose(a);
        var right=sillage.Pose(b);
        float time=clock%Period;
        bool flying=time>Release;
        if(!thrown && flying) launch=a<Period ? left : right;
        float f=Mathf.Clamp((time-Release)/(Period-Release),0,1);
        Vector3 p=flying ? launch.Lerp(a<Period?right:left,f) + Vector3.Up*(.55f*f*(1-f)) : a<Period?left:right;
        if(flying) trail.Push(p);
        if(thrown && !flying) { trail.Clear(); ball.Kick(); }
        thrown=flying;
        ball.GlobalPosition=p;
        // Une révolution complète par passe, sans saut d'orientation à la réception.
        var spin = new Basis(Vector3.Right, Mathf.Tau*f);
        ball.Basis = spin * Basis.FromEuler(new Vector3(-.25f + .11f*Mathf.Sin(clock*2.35f),
            .32f*Mathf.Cos(clock*Mathf.Pi/Period), .11f))*ballRest;
        ball.Preview(Mathf.SmoothStep(.35f,Release,time),(float)delta,flying?1:0);
        float pan=clock*.236f;
        lens.Position=new(.37f*Mathf.Sin(pan),.86f+.12f*Mathf.Cos(pan),2.37f+.16f*Mathf.Sin(pan));
        lens.LookAt(new(0,.871f,0));
    }
}
