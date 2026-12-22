using Godot;
using System.Collections;

namespace EvaArene;

public sealed class GripAndTriggerAreIndependent : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"gachette_pour_saisir_poignee_seulement_pour_courber";
    public IEnumerable Run(TestContext t)
    {
        bool was=Main.Salon, physical=ShowcaseSettings.Physical;
        Main.Salon=ShowcaseSettings.Physical=true;
        try
        {
            var rig=VrTestData.NewRig(t);
            var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman=true;
            rig.Camera.Position=new(0,1.58f,0);
            rig.Controllers[0].Position=new(-.38f,1.27f,-.41f);
            rig.Controllers[1].Position=new(.38f,1.27f,-.41f);
            var watch=new WatchHud { Wearer=p };
            p.AddChild(watch);
            yield return .12f;
            foreach(float roll in new[]{Mathf.Pi,.5f*Mathf.Pi,0f})
            {
                rig.Controllers[0].Rotation=new(0,0,roll);
                yield return .08f;
                var pivot=GlovePose.TrackedWrist(p.Hands[0],-1).Origin;
                t.Check(watch.GlobalPosition.Y>pivot.Y+.07f &&
                    watch.GlobalBasis.Z.Dot((p.HeadPos-watch.GlobalPosition).Normalized())>.99f,
                    "vies au-dessus du poignet et face aux yeux quelle que soit la rotation");
            }
            for (int h=0;h<2;h++)
            {
                var hand=rig.Hands[h];
                var other=rig.Hands[1-h];
                int sign=h==0?1:-1; // Courber du côté opposé à la manette.
                var ball=Ball.Spawn(t.Root,p.Hands[h].Origin);
                ball.PlaceOnPad(p.Hands[h].Origin);
                hand.SimGrip=1;
                yield return .12f;
                t.Check(!p.GuardOpen && p.HeldBall==null && !hand.Closed,"le majeur seul ne prend rien et n'ouvre pas la garde");
                hand.SimGrip=0;
                hand.SimTrigger=1;
                yield return .22f;
                t.Check(p.HeldBall==ball && (int)p.HeldHand==h && hand.Closed && p.Armed,"prise et charge par l’index");
                other.SimGrip=1;
                yield return .08f;
                rig.Camera.Rotation=new(0,-sign*.57f,0);
                yield return .06f;
                t.Check(!p.Turn.IsLob && p.Turn.Amount*sign>.7f,"la poignée de l’autre main choisit son côté");
                other.SimGrip=0;
                rig.Camera.Rotation=Vector3.Zero;
                hand.SimGrip=1;
                yield return .08f;
                t.Check(p.Turn.Aiming && p.Turn.Amount*sign<-.7f,"effet dès la poignée, sans tourner la tête");
                rig.Camera.Rotation=new(0,-sign*.165f,0);
                yield return .04f;
                t.Check(p.Turn.Progress*sign<0 && p.Turn.Amount*sign<-.7f,"effet immédiat côté main, petit mouvement ignoré");
                rig.Camera.Rotation=new(0,-sign*.51f,0);
                yield return .08f;
                t.Check(p.Turn.Amount*sign<-.7f,"le regard ne change pas le sens");
                hand.SimGrip=0;
                yield return .05f;
                t.Check(p.HeldBall==ball && p.Turn.Amount*sign<-.7f,"un léger décalage d'ouverture préserve l'effet");
                yield return .21f;
                t.Check(p.HeldBall==ball && p.Turn.Amount==0,"lâcher le majeur seul conserve la balle");
                rig.Camera.Rotation=Vector3.Zero;
                other.SimGrip=1;
                yield return .07f;
                rig.Camera.Rotation=new(0,-sign*.47f,0);
                yield return .07f;
                rig.Camera.Rotation=Vector3.Zero;
                yield return .81f;
                t.Check(p.Turn.Amount*sign>.5f,"pas de perte de courbe en revenant face à la cible");
                other.SimGrip=hand.SimTrigger=0;
                yield return .04f;
                t.Check(p.HeldBall==null && ball.State==BallState.Flying && ball.Bend*sign>0,"ouverture simultanée sans cible, petit espace");
                ball.Despawn();
                yield return .06f;
                // Rejouer l'ouverture décalée des deux boutons mesurée sur Quest.
                ball=CT.Hold(t,p,(HandSide)h);
                hand.SimTrigger=1;
                yield return .18f;
                hand.SimGrip=1;
                yield return .09f;
                hand.SimGrip=0;
                yield return .082f;
                hand.SimTrigger=0;
                yield return .045f;
                t.Check(ball.State==BallState.Flying && ball.Bend*sign<-.3f,
                    $"sans pivot, ouverture décalée de 82 ms, main {h}, flèche {ball.Bend}");
                ball.Despawn();
                yield return .1f;
                ball=CT.Hold(t,p,(HandSide)h);
                hand.SimTrigger=1;
                yield return .2f;
                hand.SimGrip=other.SimGrip=1;
                yield return .1f;
                t.Check(p.Turn.IsLob && p.HeldBall==ball,"deux poignées donnent un lob, index maintenu");
                hand.SimGrip=0;
                yield return .055f;
                other.SimGrip=hand.SimTrigger=0;
                yield return .04f;
                t.Check(ball.IsLob && ball.Velocity.Y>0 && Mathf.IsZeroApprox(ball.Bend),"lob même à l’ouverture décalée des mains");
                ball.Despawn();
                yield return .1f;
            }
        }
        finally { Main.Salon=was; ShowcaseSettings.Physical=physical; }
    }
}

public sealed class TestPostureOnce : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"position_assise_conserve_distance_main_tete_et_flexion";
    public IEnumerable Run(TestContext t)
    {
        bool was=Main.Salon, physical=ShowcaseSettings.Physical;
        var mode=ShowcaseSettings.Posture;
        Main.Salon=ShowcaseSettings.Physical=true;
        ShowcaseSettings.Posture=TestPosture.Auto;
        try
        {
            t.Check(VrRig.HeightOffset(1.14f,false,TestPosture.Seated)==0,"EVA sans correction");
            t.Check(VrRig.HeightOffset(1.14f,true,TestPosture.Standing)==0,"debout forcé");
            t.Check(VrRig.HeightOffset(1.55f,true,TestPosture.Auto)==0,"taille habituelle");
            t.Check(VrRig.HeightOffset(1.39f,true,TestPosture.Seated)>.25f,"assis explicite");
            t.Check(VrRig.HeightOffset(float.NaN,true,TestPosture.Seated)==0,"pose invalide ignorée");
            var rig=VrTestData.NewRig(t);
            rig.Camera.Position=new(0,1.14f,0);
            rig.Controllers[0].Position=new(-.21f,.94f,-.24f);
            rig.Controllers[1].Position=new(.21f,.94f,-.24f);
            var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman=true;
            yield return .54f;
            float offset=rig.TestHeightOffset;
            t.Check(Mathf.Abs(p.HeadPos.Y-1.65f)<.001f && Mathf.Abs(offset-.51f)<.001f,"hauteur de départ");
            var span=p.Hands[0].Origin-p.HeadPos;
            rig.Camera.Position-=Vector3.Up*.53f;
            foreach (var hand in rig.Controllers) hand.Position-=Vector3.Up*.53f;
            yield return .2f;
            t.Check(p.IsCrouched && Mathf.Abs(p.HeadPos.Y-1.12f)<.001f,"se baisser derrière une caisse reste possible");
            p.ChangeDeck(1,2.45f);
            yield return .08f;
            t.Check(Mathf.Abs(p.HeadPos.Y-p.FloorY-1.12f)<.001f && rig.TestHeightOffset==offset,"téléporteur superposé à la hauteur");
            t.Check((p.Hands[0].Origin-p.HeadPos).DistanceTo(span)<.001f,"aucun allongement des bras");
            Main.Salon=false;
            rig.BeginPlay();
            t.Check(rig.TestHeightOffset==0,"retour à l'échelle de la salle");
        }
        finally { Main.Salon=was; ShowcaseSettings.Physical=physical; ShowcaseSettings.Posture=mode; }
    }
}

public sealed class RoomHeightTransferTest : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"taille_stable_de_la_salle_au_terrain";
    public IEnumerable Run(TestContext t)
    {
        var sample=new StableEyes();
        const float dt=1f/72;
        sample.Observe(1.95f,1f);
        for(int i=0;i<24;i++) sample.Observe(1.15f,dt);
        sample.Observe(float.NaN,dt);
        t.Check(sample.Reference==0,"une image longue et une prise interrompue sont insuffisantes");
        for(int i=0;i<40;i++) sample.Observe(1.14f,dt);
        t.Near(sample.Reference,1.14f,.003f,"posture stable avant la découverte");
        for(int i=0;i<40;i++) sample.Observe(1.665f+.003f*Mathf.Sin(i),dt);
        for(int i=0;i<40;i++) sample.Observe(1.24f,dt);
        t.Near(sample.Reference,1.665f,.003f,"la flexion pendant la connexion conserve la mesure debout");
        float Auto(float y)=>y+VrRig.HeightOffset(y,true,TestPosture.Auto);
        t.Check(Mathf.Abs(Auto(1.265f)-Auto(1.275f))<.012f,"pas de saut de hauteur près de 1,27 m");
        bool salon=Main.Salon, physical=ShowcaseSettings.Physical;
        var posture=ShowcaseSettings.Posture;
        try
        {
            Main.Salon=ShowcaseSettings.Physical=true;
            ShowcaseSettings.Posture=TestPosture.Auto;
            var rig=VrTestData.NewRig(t);
            rig.SetStartHeight(sample.Reference);
            var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman=true;
            rig.Camera.Position=new(0,1.14f,0);
            yield return .61f;
            t.Check(p.IsCrouched && rig.TestHeightOffset==0 && Mathf.Abs(p.HeadPos.Y-1.14f)<.001f,
                "arrivée fléchie sans relèvement arbitraire");
            t.Near(p.StandingHeight,1.665f,.003f,"référence acquise avant le chargement");
            rig.Camera.Position=new(0,1.665f,0);
            yield return .24f;
            t.Check(!p.IsCrouched && rig.TestHeightOffset==0,"retour à la hauteur de départ");
        }
        finally { Main.Salon=salon; ShowcaseSettings.Physical=physical; ShowcaseSettings.Posture=posture; }
    }
}

public sealed class AutoStandAfterJoinTest : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"passage_assis_debout_sans_glissement";
    public IEnumerable Run(TestContext t)
    {
        bool salon=Main.Salon, physical=ShowcaseSettings.Physical;
        var posture=ShowcaseSettings.Posture;
        int fades=0;
        void Blink(Player who,float duration)=>fades++;
        GameEvents.FadeRequested+=Blink;
        try
        {
            Main.Salon=ShowcaseSettings.Physical=true;
            ShowcaseSettings.Posture=TestPosture.Auto;
            var rig=VrTestData.NewRig(t);
            var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman=true;
            void At(float eyes)
            {
                rig.Camera.Position=new(0,eyes,0);
                rig.Controllers[0].Position=new(-.31f,eyes-.48f,-.2f);
                rig.Controllers[1].Position=new(.31f,eyes-.48f,-.2f);
            }
            At(1.14f);
            rig.SetStartHeight(1.14f);
            yield return .48f;
            var span=p.Hands[0].Origin-p.HeadPos;
            At(1.70f);
            yield return .25f;
            At(1.17f);
            yield return .12f;
            t.Check(fades==0 && Mathf.Abs(rig.TestHeightOffset-.51f)<.001f,"un pic ne recale pas la vue");
            At(1.62f);
            bool fixedOffset=true;
            for(int i=0;i<86;i++)
            {
                yield return null;
                fixedOffset&=rig.TestHeightOffset==0 || Mathf.Abs(rig.TestHeightOffset-.51f)<.001f;
            }
            t.Check(fades==1 && fixedOffset && rig.TestHeightOffset==0,"recalage unique pendant le fondu");
            t.Near(p.HeadPos.Y,1.62f,.001f,"position debout après l'assise");
            t.Near(p.StandingHeight,1.62f,.003f,"l'ancienne compensation est retirée de la stature");
            t.Check((p.Hands[0].Origin-p.HeadPos).DistanceTo(span)<.001f &&
                rig.Camera.GlobalBasis.Scale.DistanceTo(Vector3.One)<.001f,"écart tête-main et échelle caméra inchangés");
            At(1.03f);
            yield return .93f;
            t.Check(p.IsCrouched && rig.TestHeightOffset==0 && fades==1,"la flexion reste un mouvement physique");
            ShowcaseSettings.Posture=TestPosture.Seated;
            rig.SetStartHeight(1.26f);
            At(1.55f);
            yield return .95f;
            t.Check(Mathf.Abs(rig.TestHeightOffset-.39f)<.001f && fades==1,"le mode Assis explicite reste fixe");
        }
        finally
        {
            GameEvents.FadeRequested-=Blink;
            Main.Salon=salon; ShowcaseSettings.Physical=physical; ShowcaseSettings.Posture=posture;
        }
    }
}

public sealed class GripAfterCatch : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"contre_courbe_et_guide_apres_reception";
    public IEnumerable Run(TestContext t)
    {
        var (p,driver)=CT.Mk(t,Team.Orange,new(0,1.58f,0),Vector3.Right);
        var (enemy,_)=CT.Mk(t,Team.Bleu,new(5,1.58f,0),Vector3.Left);
        p.Compact=p.IsHuman=true;
        var cam=new Camera3D();
        var display=new AimDisplay();
        t.Root.AddChild(cam);
        cam.AddChild(display);
        var path=display.GetNode<CurvePreview>("Trajectoire");
        foreach (bool grip in new[]{true,false})
        {
            var b=Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
            b.LastThrower=enemy;
            p.ApplyCatch(b,HandSide.Right,true);
            driver.GripR=true;
            yield return .9f;
            t.Check(p.Armed && p.CounterTarget==enemy,"charge en cours pendant le contre");
            p.SetButtons(false,true,false,grip);
            p.Turn.UpdateGrip(p,GameClock.Now);
            display.Refresh(p,cam);
            t.Check(path.Visible==grip && p.Turn.Aiming==grip,"la poignée seule active le guide de courbe");
            p.SetButtons(false,false,false,false);
            p.Turn.UpdateGrip(p,GameClock.Now);
            p.Release(HandSide.Right,Vector3.Right*10,Vector3.Zero);
            t.Check(b.State==BallState.Flying && b.Target==enemy && b.IsCounter!=grip &&
                (grip ? b.Bend>.5f : b.Bend==0) && p.CounterTarget==null,"poignée courbe, index seul contre");
            b.Despawn();
            yield return null;
        }
    }
}

public sealed class GripFrameTest : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"courbe_reseau_pivot_groupe_et_reprise_de_la_poignee";
    public IEnumerable Run(TestContext t)
    {
        var (p,driver)=CT.Mk(t,Team.Orange,new(0,1.6f,0),Vector3.Forward);
        p.IsHuman=p.Compact=true;
        var b=CT.Hold(t,p);
        yield return .1f;
        var batch=new RoomHost.GripFrames();
        void Sample(float yaw,bool grip)
        {
            driver.Look(Vector3.Forward.Rotated(Vector3.Up,yaw));
            driver.Apply(p,CT.Dt);
            p.SetButtons(false,true,grip,false);
            batch.Add(RoomHost.PoseFrame.Capture(p));
        }
        Sample(0,true);
        Sample(.41f,true);
        Sample(0,false);
        batch.Apply(p,true,1);
        t.Check(p.Turn.Amount<-.7f,"la poignée gauche arrive dans le même lot que l'ouverture");
        Sample(0,true);
        batch.Apply(p,true,1.04);
        t.Check(p.Turn.Amount<-.7f,"la reprise du majeur conserve le sens");
        Sample(0,false);
        batch.Apply(p,true,1.08);
        batch.Apply(p,true,1.24);
        t.Check(p.Turn.Amount<-.7f,"160 ms entre majeur et index");
        p.Release(HandSide.Right,Vector3.Forward*10,Vector3.Zero);
        t.Check(b.Bend<-.5f,"comportement identique après envoi groupé");
        t.Check(ShotArc.TryMake(Vector3.Zero,1.5f*Vector3.Forward,.78f,out var arc) &&
            arc.Bend>.2f && arc.Bend<.3f,"un arc court garde une flèche proportionnelle");
    }
}

public sealed partial class LessonAfterFinal : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"atelier_apres_match_rend_charge_lancer_et_contre";
    private partial class EndedMatch : MatchDirector
    {
        internal void Win() => Phase=MatchPhase.MatchEnd;
    }
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t);
        var p=t.AddPlayer(Team.Orange,new(-4,0,-1.7f));
        var target=t.AddPlayer(Team.Bleu,new(2,0,-1.7f));
        var match=new EndedMatch();
        t.Root.AddChild(match);
        match.Setup(court,new[]{p,target});
        match.Win();
        target.Position=PositionState.Ghost;
        p.IsHuman=p.Compact=true;
        var b=CT.Hold(t,p);
        yield return .22f;
        p.Release(p.HeldHand,Vector3.Right*11,Vector3.Zero);
        t.Check(!p.Armed && p.HeldBall==b,"service bloqué en fin de match");
        match.AbsentPlayers.Add(p);
        p.ApplyStun(2);
        match.BeginTraining();
        t.Check(match.Phase==MatchPhase.Tutorial && p.HandsActive && !target.IsGhost && p.HeldBall==null,
            "règles de la finale effacées avant la première prise");
        var shot=CT.Hold(t,p);
        yield return .3f;
        t.Check(p.Armed,"charge de l'exercice");
        p.Release(p.HeldHand,Vector3.Right*11,Vector3.Zero);
        t.Check(shot.State==BallState.Flying,"lancer autorisé");
        shot.Despawn();
        var reply=Ball.Spawn(t.Root,p.Torso);
        reply.LastThrower=target;
        p.ApplyCatch(reply,HandSide.Right,true);
        yield return .2f;
        t.Check(p.CounterTarget==target,"cible de contre valide");
        p.Release(HandSide.Right,Vector3.Right*11,Vector3.Zero);
        t.Check(reply.State==BallState.Flying && reply.IsCounter,"contre dans la fenêtre");
        match.EndTraining();
        t.Check(match.Phase==MatchPhase.Boot,"retour au lobby");
    }
}
