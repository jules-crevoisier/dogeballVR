using Godot;
using System.Collections;
using System.Collections.Generic;

namespace EvaArene;

public sealed class PartnerPassCueTest : IAreneTest
{
    public string Suite=>"vr2";
    public string Name=>"partenaire_passe_cote_hors_champ_et_indisponible";
    public IEnumerable Run(TestContext t)
    {
        var (p,_)=CT.Mk(t,Team.Orange,new(0,1.66f,0),Vector3.Forward);
        var (mate,d)=CT.Mk(t,Team.Orange,new(1,1.66f,-3),Vector3.Back,1);
        p.IsHuman=p.Compact=true;
        var cam=new Camera3D{ Transform=p.Head };
        t.Root.AddChild(cam);
        var aim=new AimDisplay();
        cam.AddChild(aim);
        aim.Visible=true;
        var badge=aim.GetNode<Node3D>("Passe");
        var arrow=badge.GetNode<Sprite3D>("Direction");
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"aucune invite sans ballon");
        var b=CT.Hold(t,p);
        yield return .06f;
        aim.Refresh(p,cam);
        t.Check(badge.Visible && !arrow.Visible && badge.GlobalPosition.Y>mate.HeadPos.Y,
            "le repère de passe remplace l'étiquette au-dessus du partenaire");
        foreach (float x in new[]{-2f,2f})
        {
            d.Head=new(x,1.66f,1.5f);
            d.Apply(mate,CT.Dt);
            aim.Refresh(p,cam);
            t.Check(badge.Visible && arrow.Visible && badge.Position.X*x>0 && badge.Position.Z<0,
                "derrière le joueur, retour dans le champ du bon côté");
        }
        mate.HandsState=HandsState.Stunned;
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"un joueur étourdi ne peut pas recevoir");
        mate.HandsState=HandsState.Free;
        mate.HandTracked[0]=mate.HandTracked[1]=false;
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"pas de mains suivies");
        mate.HandTracked[0]=mate.HandTracked[1]=true;
        p.HandTracked[1]=false;
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"pas de passe sans suivi de la main porteuse");
        p.HandTracked[1]=true;
        CT.Hold(t,mate);
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"ballon déjà en main");
        mate.DropBall();
        var wall=CT.Panel(t,new(1,1.4f,.82f),new(2,3,.18f));
        yield return .07f;
        aim.Refresh(p,cam);
        t.Check(!badge.Visible && !p.PassPossible(mate),"pas de promesse à travers un obstacle");
        wall.QueueFree();
        yield return .07f;
        aim.Refresh(p,cam);
        t.Check(badge.Visible && p.PassToMate() && b.IsPass && b.Target==mate,"passe hors champ réellement exécutable");
        aim.Refresh(p,cam);
        t.Check(!badge.Visible,"fin de l'invite au lâcher");
        var court=TribuneFixture.Court(t,"tribune");
        var a=new Vector3(-5.18f,1.79f,2.24f);
        var c=new Vector3(-4.18f,1.79f,2.24f);
        t.Check(court.LineOfSight(a,c) && !PassIndicator.ClearPass(court,a,c,b.Radius),
            "sous le balcon, le plafond peut couper une passe même si le rayon direct est libre");
        t.Check(PassIndicator.ClearPass(court,a+Vector3.Down*.49f,c+Vector3.Down*.49f,b.Radius),
            "les mêmes mains abaissées permettent la passe");
    }
}

public sealed class CombatPulseTest : IAreneTest
{
    public string Suite=>"vr";
    public string Name=>"vibrations_paliers_parade_reception_double_et_silence";
    public IEnumerable Run(TestContext t)
    {
        var (p,_)=CT.Mk(t,Team.Orange,new(0,1.66f,0),Vector3.Forward);
        var (rival,_)=CT.Mk(t,Team.Bleu,new(0,1.66f,-5),Vector3.Back);
        var b=CT.Hold(t,p,HandSide.Left);
        var other=Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
        var log=new List<(int hand,float strength,float length,double when)>();
        Haptics.Bind(p,null);
        Haptics.Sink=(h,a,s)=>log.Add((h,a,s,GameClock.Now));
        try
        {
            GameEvents.RaiseChargeTier(rival,1);
            GameEvents.RaiseParried(rival,other);
            GameEvents.RaiseCaught(rival,p,b,true,false);
            t.Check(log.Count==0,"aucune vibration d'un autre joueur");
            GameEvents.RaiseChargeTier(p,1);
            GameEvents.RaiseChargeTier(p,1);
            yield return .2f;
            GameEvents.RaiseChargeTier(p,2);
            GameEvents.RaiseChargeTier(p,0);
            t.Check(log.Count==2 && log[0].hand==0 && log[1].strength>log[0].strength &&
                log[1].length<.05f,"un seul cran par palier, sur la main gauche");
            GameEvents.RaiseParried(p,other);
            GameEvents.RaiseParried(p,other);
            t.Check(log.Count==3 && log[2].hand==1 && log[2].strength>.7f && log[2].length>.10f,
                "parade franche sur la main libre uniquement");
            log.Clear();
            GameEvents.RaiseCaught(p,rival,b,true,false);
            GameEvents.RaiseCaught(p,rival,b,true,false);
            yield return .19f;
            t.Check(log.Count==2 && log[0].hand==0 && log[1].hand==0 && log[0].strength>log[1].strength &&
                log[1].when-log[0].when is >=.09 and <.15,"double impulsion de la réception parfaite");
            log.Clear();
            GameEvents.RaiseCaught(p,rival,b,false,false);
            yield return .19f;
            t.Check(log.Count==1 && log[0].length<.08f,"réception simple sans écho");
            log.Clear();
            GameEvents.RaiseCaught(p,rival,b,true,false);
            Haptics.Unbind();
            yield return .19f;
            t.Check(log.Count==1,"aucun écho après changement de scène");
        }
        finally { Haptics.Unbind(); Haptics.Sink=null; }
    }
}
