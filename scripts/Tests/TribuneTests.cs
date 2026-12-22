using System.Collections;
using Godot;

namespace EvaArene;

static class TribuneFixture
{
    internal static Arena Court(TestContext t, string name = "halle10")
    {
        var court = new Arena();
        t.Root.AddChild(court);
        court.Build(MapLayout.Load($"res://maps/{name}.json"));
        return court;
    }
}

public sealed class ThrowContinuity : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"deux_mains_armement_sortie_et_accompagnement";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        foreach (var side in new[]{HandSide.Left, HandSide.Right})
        {
            var d=new PcDriver { Manual=true };
            t.Root.AddChild(d);
            var p=t.AddPlayer(Team.Orange,new(-4,0,0),d);
            p.IsHuman=true;
            var avatar=AvatarBody.Create(p)!;
            var b=Ball.Spawn(t.Root,p.HandPos(side));
            p.GiveBall(b,side);
            yield return .12f;
            d.AimHeld=true;
            yield return .43f;
            t.Check(p.Armed,"armé "+side);
            float peak=0, step=0;
            var prev=p.HandPos(side);
            d.AimHeld=false;
            int launches=0;
            float error=1;
            void Shot(Ball ball,Player by,Player? target,int tier,bool pass,bool counter)
            {
                if (ball!=b) return;
                launches++;
                error=b.HoldPosition(p,side).DistanceTo(b.ThrowOrigin);
            }
            GameEvents.BallThrown+=Shot;
            for (int i=0;i<20;i++)
            {
                yield return null;
                peak=Mathf.Max(peak,p.HandPos(side).Y);
                step=Mathf.Max(step,prev.DistanceTo(p.HandPos(side)));
                prev=p.HandPos(side);
            }
            t.Check(peak>p.HeadPos.Y+.075f && step<.26f,$"pas de saut de main, pic {peak:F3}, écart {step:F3}");
            t.Check(launches==1 && error<.002f,$"un lâcher à la paume {side}, erreur {error:F3}");
            float crossed=(prev-p.HeadPos).Dot(p.Head.Basis.X)*(side==HandSide.Right?1:-1);
            t.Check(crossed<-.07f,"la main accompagne de l'autre côté du buste");
            t.Check(avatar.ElbowPosition((int)side).IsFinite(),"coude stable");
            GameEvents.BallThrown-=Shot;
            p.QueueFree();d.QueueFree();b.QueueFree();
            yield return null;
        }
    }
}

public sealed class TrackedPoseAnchors : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"suivi_casque_mains_genoux_et_pivots";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        var p=t.AddPlayer(Team.Bleu,new(2,0,0));
        var av=AvatarBody.Create(p)!;
        float eyeError=0, handError=0, jump=0;
        var last=Vector3.Zero;
        for(int i=0;i<216;i++)
        {
            float angle=i*Mathf.Tau/216;
            float duck=.5f-.5f*Mathf.Cos(angle);
            var yaw=new Basis(Vector3.Up,.59f*Mathf.Sin(angle));
            var h=new Transform3D(yaw*new Basis(Vector3.Right,-.35f*duck),
                new Vector3(2,.97f+.73f*(1-duck),-.2f));
            var l=new Transform3D(yaw,h.Origin+yaw*new Vector3(-.25f,-.41f,-.247f));
            var r=new Transform3D(yaw*new Basis(Vector3.Right,.6f*Mathf.Sin(angle)),h.Origin+
                   yaw*new Vector3(.291f,-.22f+.325f*Mathf.Sin(angle),-.305f*Mathf.Cos(angle)));
            p.SetPose(h,l,r,GameClock.Dt);
            av.Refresh(GameClock.Dt);
            eyeError=Mathf.Max(eyeError,(av.HeadBonePosition()+h.Basis*new Vector3(0,.1f,-.075f)).DistanceTo(h.Origin));
            foreach (var side in new[]{HandSide.Left,HandSide.Right})
                handError=Mathf.Max(handError,av.PalmPosition(side).DistanceTo(p.HandPos(side)));
            var elbow=av.ElbowPosition(1);
            if(i>2) jump=Mathf.Max(jump,elbow.DistanceTo(last));
            last=elbow;
            if(i==108) t.Check(av.AnklePosition(0).Y<.17f && av.AnklePosition(1).Y<.17f,"pieds au sol en flexion");
        }
        GD.Print($"[Gestes] Ecart maximal oeil {eyeError*1000:F1} mm, paume {handError*1000:F1} mm, pas de coude {jump*1000:F1} mm");
        t.Check(eyeError<.003f && handError<.025f && jump<.06f, "pas de glissement des ancrages ni d'inversion de coude");
        yield break;
    }
}

public sealed class CoverPlay : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"baisse_derriere_caisse_bloque_tir_et_verrou";
    public IEnumerable Run(TestContext t)
    {
        var arena=TribuneFixture.Court(t);
        var d=new PcDriver { Manual=true };
        t.Root.AddChild(d);
        var a=t.AddPlayer(Team.Bleu,new(-1.3f,0,-1.03f));
        var b=t.AddPlayer(Team.Orange,new(-5.45f,0,-1.03f),d);
        a.IsHuman=a.Compact=true;
        var ball=Ball.Spawn(t.Root,a.HandPos(HandSide.Right));
        a.GiveBall(ball,HandSide.Right);
        yield return .19f;
        t.Check(a.Sees(b) && a.LockTarget==b,"joueur debout visible");
        d.CrouchHeld=true;
        d.MoveInput=Vector2.Down;
        yield return .43f;
        t.Check(b.IsCrouched && !a.Sees(b) && a.LockTarget==null,"ni vue ni verrou à travers la caisse");
        t.Check(!arena.ColumnInSolid(b.HeadPos,0,Tuning.C.Safety.BodyColumnRadius),"déplacement clavier bloqué avant le décor");
        int hits=0, bounces=0;
        GameEvents.Hit+=(victim,_,_,_)=>{if(victim==b) hits++;};
        GameEvents.BallBounced+=(shot,_,_,_)=>{if(shot==ball)bounces++;};
        a.Release(a.HeldHand,(b.Torso-ball.GlobalPosition).Normalized()*13,Vector3.Zero);
        yield return .65f;
        t.Check(hits==0 && bounces>0,"la balle touche la caisse");
        d.CrouchHeld=false;
        yield return .31f;
        t.Check(a.Sees(b) && !b.IsCrouched,"ressortir de couverture");
    }
}

public sealed class SideArcMath : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"arc_cercle_bilateral_vitesse_et_cap";
    public IEnumerable Run(TestContext t)
    {
        var a=new Vector3(1,.77f,2);
        var b=new Vector3(1,2.4f,-7);
        foreach (int side in new[]{-1,1})
        {
            t.Check(ShotArc.TryMake(a,b,side,out var arc),"construction de l'arc");
            t.Check(arc.Point(0).IsEqualApprox(a) && arc.Point(1).IsEqualApprox(b),"extrémités");
            t.Near(arc.Point(.5f).X-a.X,arc.Bend,.001f,"écart à mi-course");
            t.Check(Mathf.Sign(arc.Bend)==side && Mathf.Abs(arc.Bend)>2 && arc.Length>a.DistanceTo(b),"sens et longueur");
            float step=arc.Length/90;
            for(int i=1;i<=90;i++)
                t.Near(arc.Point(i/90f).DistanceTo(arc.Point((i-1)/90f)),step,.0002f,"vitesse constante");
            t.Check(arc.Tangent(1).Dot((arc.Point(1.02f)-b).Normalized())>.999f,"sortie tangentielle");
        }
        t.Check(!ShotArc.TryMake(a,a,.96f,out _) && !ShotArc.TryMake(a,b,.12f,out _) &&
            !ShotArc.TryMake(a,b,float.NaN,out _),"pas d'arc de trop près ou sans pivot");
        yield break;
    }
}

public sealed class SideArcPlay : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"pivot_et_tir_par_les_deux_mains";
    public IEnumerable Run(TestContext t)
    {
        foreach (int side in new[]{-1,1})
        {
            var p=t.AddPlayer(Team.Orange,new(-4,0,0));
            p.Compact=p.IsHuman=true;
            var target=t.AddPlayer(Team.Bleu,new(4,0,0));
            var h=side<0 ? HandSide.Left:HandSide.Right;
            var b=Ball.Spawn(t.Root,p.HandPos(h));
            p.GiveBall(b,h);
            var head=p.Head;
            yield return .12f;
            void Move(float degrees)
            {
                p.SetPose(new Transform3D(head.Basis.Rotated(Vector3.Up,-Mathf.DegToRad(degrees)),head.Origin),
                     p.Hands[0],p.Hands[1],GameClock.Dt);
            }
            p.Turn.Sample(p,true,GameClock.Now);
            Move(6*side);
            t.Check(!p.Turn.Sample(p,true,GameClock.Now) && p.Turn.Amount==0,"pas d'effet involontaire");
            Move(31*side);
            t.Check(p.Turn.Sample(p,true,GameClock.Now),"une impulsion");
            t.Check(!p.Turn.Sample(p,true,GameClock.Now) && p.Turn.Focus==target,"cible conservée");
            yield return .25f;
            t.Check(p.LockTarget==target,"le pivot ne perd pas le joueur");
            Move(2*side);
            p.Turn.Sample(p,false,GameClock.Now);
            int hits=0;
            void Hit(Player v,Player? from,Ball shot,Vector3 at) { if(v==target && shot==b)hits++; }
            GameEvents.Hit+=Hit;
            p.Release(h,Vector3.Right*11,Vector3.Zero);
            t.Check(b.Target==target && Mathf.Sign(b.Bend)==side && !p.Turn.Aiming,"départ");
            float max=0;
            for(int i=0;i<100 && b.State==BallState.Flying;i++)
            {
                yield return null;
                max=Mathf.Max(max,b.GlobalPosition.Z*side);
            }
            t.Check(max>1.55f && hits==1,$"contournement {side} de {max:F2} m puis touche");
            GameEvents.Hit-=Hit;
            p.QueueFree();target.QueueFree();b.QueueFree();
            yield return null;
        }
    }
}

public sealed class ArcWallTest : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"arc_tour_contournement_et_fin_deffet";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        var p=t.AddPlayer(Team.Orange,new(-6,0,0));
        p.Compact=p.IsHuman=true;
        var target=t.AddPlayer(Team.Bleu,new(1,0,0));
        var b=Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
        p.GiveBall(b,HandSide.Right);
        yield return .12f;
        p.Turn.Sample(p,true,GameClock.Now);
        var turn=new Transform3D(p.Head.Basis.Rotated(Vector3.Up,-.5f),p.HeadPos);
        p.SetPose(turn,p.Hands[0],p.Hands[1],GameClock.Dt);
        p.Turn.Sample(p,true,GameClock.Now);
        int hit=0,bounce=0;
        GameEvents.Hit+=(victim,_,_,_)=>{if(victim==target)hit++;};
        GameEvents.BallBounced+=(shot,_,_,_)=>{if(shot==b)bounce++;};
        p.Release(HandSide.Right,Vector3.Right*12,Vector3.Zero);
        t.Check(b.Bend>0 && b.Target==target,"arc vers la tour");
        yield return 1f;
        t.Check(hit==1 && bounce==0 && b.Bend==0 && b.Target==null,
            $"la courbe adapte sa largeur à la tour puis finit à la cible, touches {hit}, rebonds {bounce}");
    }
}

public sealed class GripTurnInRig : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"casque_poignee_pivot_gauche_droite_annulation_et_lacher";
    public IEnumerable Run(TestContext t)
    {
        bool old=Main.Salon, physical=ShowcaseSettings.Physical;
        Main.Salon=ShowcaseSettings.Physical=true;
        try
        {
            var rig=VrTestData.NewRig(t);
            var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman=true;
            rig.Camera.Position=new(0,1.66f,0);
            rig.Controllers[0].Position=new(-.21f,.82f,-.2f);
            rig.Controllers[1].Position=new(.21f,.82f,-.2f);
            yield return .12f;
            var target=t.AddPlayer(Team.Bleu,p.HeadPos+p.Gaze*7.4f-Vector3.Up*1.66f);
            for (int h=0;h<2;h++)
            {
                var controller=rig.Controllers[h];
                var hand=rig.Hands[h];
                var b=CT.Hold(t,p,(HandSide)h);
                yield return .12f;
                int s=h==0?-1:1;
                void Look(float degrees)=>rig.Camera.Rotation=new(0,-s*Mathf.DegToRad(degrees),0);
                hand.SimTrigger=1;
                yield return .12f;
                Look(36);
                yield return .09f;
                t.Check(!p.Turn.Aiming && p.HeldBall==b,"tourner avec l’index seul reste un tir droit");
                Look(0);
                controller.Position=new(.24f*s,1.42f,-.18f);
                yield return .18f;
                hand.SimGrip=1;
                yield return .06f;
                Look(11);
                yield return .09f;
                t.Check(p.Turn.Amount*(h==0?-1:1)>.7f,"courbe de la main dès l'appui, sans pivot");
                Look(30);
                yield return .08f;
                t.Check(Mathf.Sign(p.Turn.Amount)==s && p.Turn.Focus==target,"la poignée porte le pivot");
                Look(0);
                yield return .55f;
                t.Check(Mathf.Sign(p.Turn.Amount)==s,"conserver l'effet en revenant face à la cible");
                hand.SimGrip=0;
                yield return .06f;
                t.Check(p.HeldBall==b && p.Turn.Aiming,"deux boutons ouverts à 60 ms d'écart");
                yield return .12f;
                t.Check(p.Turn.Aiming,"ouverture enregistrée avec 160 ms de décalage");
                yield return .10f;
                t.Check(p.HeldBall==b && !p.Turn.Aiming,"relâcher le majeur annule sans tirer");
                hand.SimGrip=1;
                yield return .06f;
                Look(32);
                yield return .09f;
                for (int i=0;i<5;i++)
                {
                    controller.Position+=Vector3.Forward*.068f;
                    if(i==4) hand.SimTrigger=0;
                    yield return null;
                }
                yield return .04f;
                t.Check(b.State==BallState.Flying && Mathf.Sign(b.Bend)==s && b.Target==target,
                    $"manette {h} état {b.State} flèche {b.Bend} cible {b.Target?.Id}");
                hand.SimGrip=0;
                b.QueueFree();
                Look(0);
                yield return .16f;
            }
        }
        finally { Main.Salon=old; ShowcaseSettings.Physical=physical; }
    }
}

public sealed class GateDwell : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"aller_retour_sans_boucle_ni_faux_lancer";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        var gate=court.Layout.Balconies[0];
        var (p,d)=ArenaTestKit.Spawn(t,Team.Orange,gate.Pad);
        p.IsHuman=p.Compact=true;
        yield return .12f;
        t.Check(!court.ColumnInSolid(p.HeadPos,0,.3f) && !BotDriver.Map.Blocked(p.HeadPos.X,p.HeadPos.Z,.31f),"cabine libre au sol");
        var ball=CT.Hold(t,p);
        int transitions=0;
        GameEvents.LevelChanged+=(a,b)=>{if(a==p)transitions++;};
        d.Pos=gate.Pad+Vector3.Left*.87f;
        yield return .41f;
        t.Check(transitions==0 && p.GateCharge==0 && p.Level==0,"traversée trop brève annulée");
        d.Pos=gate.Pad;
        yield return .31f;
        t.Check(p.GateCharge>.48f && p.Level==0,"activation visible");
        var eyes=p.Head;
        var hands=p.Hands[1].Origin;
        yield return .36f;
        t.Check(p.Level==1 && p.GateLatched && p.Position==PositionState.Terrace,"arrivée en haut");
        t.Check((p.HeadPos-eyes.Origin).IsEqualApprox(Vector3.Up*gate.Height) &&
            p.Head.Basis.IsEqualApprox(eyes.Basis) && p.Hands[1].Origin.IsEqualApprox(hands+Vector3.Up*gate.Height),
            "conservation de la pose");
        t.Check(p.HeadVelocity.Length()<.01f && p.HandVelocity[1].Length()<.01f && p.HeldBall==ball,
            "pas d'impulsion ni de lancer");
        yield return 1f;
        t.Check(transitions==1,"aucun aller-retour parasite");
        d.Pos=gate.Lookout;
        yield return .16f;
        t.Check(!p.GateLatched && p.HandsActive && p.Level==1,"poste de tir accessible");
        d.Pos=gate.Lookout+Vector3.Right*1.1f;
        yield return .16f;
        t.Check(p.OffDeck && !p.HandsActive && p.Level==1,"pas de chute automatique");
        d.Pos=gate.Pad;
        yield return .67f;
        t.Check(p.Level==0 && transitions==2 && !p.OffDeck && p.HandsActive,"redescente");
    }
}

public sealed class BotYieldsGate : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"un_bot_en_bord_de_cabine_libere_la_descente";
    public IEnumerable Run(TestContext t)
    {
        var court=TribuneFixture.Court(t,"tribune");
        var gate=court.Layout.Balconies[1];
        var (p,d)=ArenaTestKit.Spawn(t,Team.Bleu,gate.Lookout,1);
        p.IsHuman=true;
        p.ChangeDeck(1,gate.Height);
        // À 64 cm du centre, la présence du bot interdit l'arrivée mais
        // lui-même ne charge pas la cabine. Même à l'arrêt, il doit s'écarter.
        var (bot,driver)=BotTestKit.AddBot(t,Team.Bleu,gate.Pad+Vector3.Back*.64f);
        driver.PhaseOverride=MatchPhase.MatchEnd;
        yield return .12f;
        t.Check(!VerticalSystem.FreeGate(p,gate),"arrivée initialement occupée");
        d.Pos=gate.Pad;
        yield return 1.50f;
        t.Check(p.Level==0 && !p.GateBusy,"descente du joueur sans manœuvre supplémentaire");
        t.Check(gate.PadDistance(bot.HeadPos)>.82f && bot.Level==0,"le bot a quitté la cabine");
        t.Check(gate.PadDistance(p.HeadPos)<.002f,"le casque n'a pas été déplacé");
    }
}

public sealed class GalleryBlocks : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"passage_sous_plancher_couverture_et_trajets_2m";
    public IEnumerable Run(TestContext t)
    {
        var arena=TribuneFixture.Court(t,"tribune");
        var map=new MapQuery(arena.Layout);
        yield return .04f;
        foreach (var b in arena.Layout.Balconies)
        {
            var low=b.Pad+Vector3.Up*1.52f;
            var high=low+Vector3.Up*b.Height;
            var to=low+Vector3.Forward*Mathf.Sign(low.Z)*2;
            t.Check(arena.LineOfSight(low,to)&&!map.SegmentBlocked(low,to),"accès depuis le terrain");
            t.Check(!arena.LineOfSight(low,high)&&map.SegmentBlocked(low,high),"le plancher masque l'étage");
            t.Check(arena.WalkableOnDeck(b.Lookout,.31f)&&arena.WalkableOnDeck(b.Pad,.31f),"postes hauts");
            t.Check(arena.ColumnInSolid(b.Lookout-Vector3.Up,.0f,.3f),"la base de la cabine protège au sol");
            var shot=Ball.Spawn(t.Root,low);
            shot.State=BallState.Flying;shot.Velocity=Vector3.Up*11;
            int rebounds=0;
            GameEvents.BallBounced+=(s,_,n,_)=>{if(s==shot && n.Y<-.9f)rebounds++;};
            yield return .14f;
            t.Check(rebounds==1 && shot.GlobalPosition.Y<2.32f && shot.Velocity.Y<0,"la balle rebondit sous la tribune");
            shot.Despawn();
        }
        foreach(var m in VrGlue.GalleryStations)
        {
            foreach(var pos in new[]{m,-m})
                t.Check(arena.InPlayZone(pos)&&!arena.ColumnInSolid(pos,0,.31f),"poste 2 m valide "+pos);
        }
        var gate=arena.Layout.Balconies[1];
        var (p,d)=ArenaTestKit.Spawn(t,Team.Bleu,gate.Pad);
        var (q,e)=ArenaTestKit.Spawn(t,Team.Orange,gate.Pad+Vector3.Right*.44f);
        yield return .67f;
        t.Check(p.GateBusy && q.GateBusy && p.Level==0 && q.Level==0,"poste partagé bloqué");
        e.Pos=Vector3.Zero;
        yield return .67f;
        t.Check(p.Level==1 && !p.GateBusy,"reprise quand le poste se libère");
    }
}

public sealed class KickoffCharge : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"pas_de_charge_avant_top_ni_de_retour_apres_manche";
    public IEnumerable Run(TestContext t)
    {
        var scene=MT.Make(t);
        var p=scene.P[0];
        p.Compact=p.IsHuman=true;
        yield return 2.45f;
        t.Check(scene.Dir.Phase==MatchPhase.Countdown && p.HeldBall!=null,"balle de service");
        t.Check(!p.Armed && p.Charge01==0 && p.LockTarget==null,"charge à zéro");
        p.Release(p.HeldHand,Vector3.Right*9,Vector3.Zero);
        yield return .12f;
        t.Check(p.HeldBall!=null && p.ChargeTier==0,"interception d'un top anticipé");
        yield return .82f;
        t.Check(p.Armed && p.Charge01>0 && p.Charge01<1,"montée après l'annonce");
        Tuning.C.Match.KoToWinRound=1;
        MT.Ko(scene.P[2],p);
        yield return .05f;
        t.Check(scene.Dir.Phase==MatchPhase.RoundEnd && scene.Dir.RespawnIn(scene.P[2])==0,
            "plus de minuterie de retour entre deux manches");
        var view=MatchReadout.Read(scene.Dir,scene.P[2]);
        t.Check(view.Large && view.Title.Contains("ORANGE") && view.Detail.Contains("K.O."),"résultat de la manche");
    }
}

public sealed class CurvePass : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"priorite_passe_sur_courbe";
    public IEnumerable Run(TestContext t)
    {
        var me=t.AddPlayer(Team.Orange,new(-4,0,0));
        me.IsHuman=me.Compact=true;
        var mate=t.AddPlayer(Team.Orange,new(-2,0,2),null,1);
        var enemy=t.AddPlayer(Team.Bleu,new(4,0,0));
        var b=Ball.Spawn(t.Root,me.HandPos(HandSide.Right));
        me.GiveBall(b,HandSide.Right);
        yield return .2f;
        me.Turn.Sample(me,true,GameClock.Now);
        var look=me.Head.Basis.Rotated(Vector3.Up,-.55f);
        me.SetPose(new Transform3D(look,me.HeadPos),me.Hands[0],me.Hands[1],GameClock.Dt);
        me.Turn.Sample(me,true,GameClock.Now);
        yield return .1f;
        t.Check(me.Turn.Amount>.5f && me.Turn.Focus==enemy,"effet préparé");
        t.Check(me.PassToMate(),"passe prioritaire");
        t.Check(b.Target==mate && b.IsPass && b.Bend==0 && !me.Turn.Aiming,"aucun effet résiduel");
    }
}

public sealed class GripReversal : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"pas_de_lacher_au_retour_ou_a_mi_course";
    public IEnumerable Run(TestContext t)
    {
        var rig=VrTestData.NewRig(t);
        var hand=rig.Hands[1];
        hand.Holding=true;
        hand.Gaze=Vector3.Forward;
        int n=0;var shot=Vector3.Zero;
        hand.Released+=(h,v,s)=>{ n++;shot=v; };
        double now=0;
        var pos=new Vector3(.3f,1.3f,-.2f);
        void Step(float grip,float speed)
        {
            pos+=Vector3.Forward*speed/72f;
            rig.Controllers[1].Position=pos;
            hand.SimTrigger=grip;
            hand.Tick(now,1/72f);
            now+=1/72.0;
        }
        for(int i=0;i<9;i++) Step(1,-4);
        Step(.42f,-4);
        t.Check(n==0 && hand.Closed,"retour rapide sans ouverture complète");
        for(int i=0;i<7;i++) Step(1,5.6f);
        Step(.65f,6);
        Step(.52f,7);
        t.Check(n==0 && hand.Closed,"pas de tir en conservant plus de la moitié de la pression");
        Step(.39f,7);
        t.Check(n==1 && !hand.Closed && shot.Z<0,"libération dès l'intention franche vers l'avant");
        Step(.12f,4);
        Step(0,0);
        t.Check(n==1,"aucun deuxième départ");
        yield break;
    }
}

public sealed class PrecisionTraceTest : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"trace_du_lacher_et_de_la_pose_au_meme_pas";
    public IEnumerable Run(TestContext t)
    {
        var rig=VrTestData.NewRig(t);
        var p=t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
        p.IsHuman=true;
        rig.Camera.Position=new(0,1.66f,0);
        rig.Controllers[1].Position=new(.3f,1.45f,.11f);
        rig.Controllers[0].Position=new(-.25f,1.1f,-.2f);
        yield return .12f;
        var trace=new PlayTrace { Rig=rig,Human=p };
        t.Root.AddChild(trace);
        trace.Start();
        var ball=CT.Hold(t,p,HandSide.Right);
        rig.Hands[1].SimTrigger=1;
        yield return .25f;
        for(int i=0;i<8;i++)
        {
            rig.Controllers[1].Position+=Vector3.Forward*.065f;
            if (i==7) rig.Hands[1].SimTrigger=0;
            yield return null;
        }
        var actual=p.HandPos(HandSide.Right);
        yield return .14f;
        trace.Stop();
        int opened=0;
        var ticks=new System.Collections.Generic.HashSet<string>();
        var rows=FileAccess.GetFileAsString(trace.TracePath).Trim().Split('\n');
        t.Check(rows[0].TrimEnd().EndsWith(",court,renderCpuMs,renderGpuMs,draws,primitives,meshLod,standingHeight,heightOffset"),
            "la taille et le décalage sont ajoutés après le profil de rendu");
        foreach(var line in rows)
        {
            var fields=line.Split(',');
            if(fields.Length!=51){t.Check(false,$"{fields.Length} colonnes");break;}
            if(fields[1] is "pose" or "input")ticks.Add(fields[34]);
            if(!fields[1].StartsWith("release:Right:"))continue;
            opened++;
            t.Check(fields[49]==System.FormattableString.Invariant($"{p.StandingHeight:F3}") &&
                fields[50].TrimEnd()=="0.000","stature transmise et décalage au lâcher");
            t.Check(fields[41]=="simulation" && fields[42]=="False","rôle du casque simulé distinct du public");
            string value=System.FormattableString.Invariant($"{actual.X:F3} {actual.Y:F3} {actual.Z:F3}");
            t.Check(fields[18]==value && fields[14]=="0.00","pose du lâcher sur la bonne image");
            t.Check(fields[37].Split(' ').Length==4,"orientation de la main au lâcher");
        }
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(trace.TracePath));
        t.Check(opened==1 && ticks.Count>=30 && ball.State==BallState.Flying,"geste et fin de mouvement échantillonnés");
    }
}

public sealed class PublicTrace : IAreneTest
{
    public string Suite=>"tribune";
    public string Name=>"loge_hors_terrain_trace_du_casque_et_non_du_bot";
    public IEnumerable Run(TestContext t)
    {
        var rig=VrTestData.NewRig(t);
        var bot=t.AddPlayer(Team.Orange,new Vector3(-5.4f,0,-2.1f));
        bot.Teleport(new(-5.4f,1.58f,-2.1f));
        rig.Camera.Position=new(.16f,1.73f,-.21f);
        rig.Controllers[0].Position=new(-.31f,1.49f,-.16f);
        rig.Hands[0].SimGrip=.75f;
        rig.Hands[0].Tick(GameClock.Now,1f/72);
        var trace=new PlayTrace { Rig=rig };
        t.Root.AddChild(trace);
        trace.Start();
        yield return .12f;
        trace.Stop();
        var rows=FileAccess.GetFileAsString(trace.TracePath).Trim().Split('\n');
        t.Check(rows.Length>2,"échantillons de la loge");
        var eye=rig.Camera.GlobalPosition;
        string pos=System.FormattableString.Invariant($"{eye.X:F3} {eye.Y:F3} {eye.Z:F3}");
        foreach(var line in rows)
        {
            var fields=line.Split(',');
            if(fields.Length!=51){t.Check(false,$"{fields.Length} colonnes"); break;}
            if(fields[0]=="ms") continue;
            t.Check(fields[41]=="public" && fields[2]=="spectateur" && fields[15]==pos &&
                    fields[11]=="0.75" && fields[21]=="" && fields[22]=="" &&
                    fields[49]=="" && fields[50].TrimEnd()=="","le public n'a ni balle, ni siège de bot, ni stature de joueur");
        }
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(trace.TracePath));
    }
}
