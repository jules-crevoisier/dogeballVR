using System.Collections;
using System.Collections.Generic;
using Godot;
using Track=EvaArene.AudioDirector.Track;

namespace EvaArene;

public sealed class ArenaMusicTest : IAreneTest
{
    public string Suite=>"fx";
    public string Name=>"musique_duo_chrono_et_prolongation";
    public IEnumerable Run(TestContext t)
    {
        int i=0;
        var lengths=new[]{80,96,90,48};
        foreach(var file in AudioDirector.TrackNames)
        {
            var song=GD.Load<AudioStreamOggVorbis>($"res://assets/audio/musique/{file}.ogg");
            t.Check(song!=null && song.Loop && Mathf.Abs((float)song.GetLength()-lengths[i])<.1f,"durée et boucle "+file);
            i++;
        }
        t.Check(AudioDirector.SelectTrack(MatchPhase.Playing,true,0,14)==Track.Rebond,"duo sans chrono");
        t.Check(AudioDirector.SelectTrack(MatchPhase.Playing,true,0,102)==Track.Prise,"seconde piste entraînement");
        t.Check(AudioDirector.SelectTrack(MatchPhase.Playing,true,0,188)==Track.Rebond,"retour à la première");
        t.Check(AudioDirector.SelectTrack(MatchPhase.Playing,false,55,0)==Track.Prise,"manche");
        t.Check(AudioDirector.SelectTrack(MatchPhase.Playing,false,16,0)==Track.Decisive,"fin de manche");
        t.Check(AudioDirector.SelectTrack(MatchPhase.Overtime,false,0,0)==Track.Decisive,"prolongation");
        t.Check(AudioDirector.SelectTrack(MatchPhase.MatchEnd,false,0,0)==Track.Verriere,"résultats");
        var mixer=new AudioDirector();
        t.Root.AddChild(mixer);
        yield return null;
        t.Check(mixer.MusicPlaying,"musique audible au démarrage");
    }
}

public sealed class ConfirmedShotTest : IAreneTest
{
    public string Suite=>"fx";
    public string Name=>"impact_tireur_profondeur_et_vibration";
    public IEnumerable Run(TestContext t)
    {
        var a=t.AddPlayer(Team.Orange,Vector3.Zero);
        var b=t.AddPlayer(Team.Bleu,new(0,0,-6));
        var ball=Ball.Spawn(t.Root,b.Torso);
        ball.HolderHand=HandSide.Left;
        var cam=new Camera3D{Position=a.HeadPos};
        t.Root.AddChild(cam);
        var marker=new HitMarker(t.Root);
        marker.Confirm(a,b,null,b.Torso);
        marker.Confirm(a,a,b,a.Torso);
        marker.Draw(cam,true);
        t.Check(!marker.Visible,"aucune croix chez la victime ou lors d'une action neutre");
        Haptics.Bind(a,null);
        var pulses=new List<(int hand,float amp)>();
        Haptics.Sink=(h,amp,seconds)=>pulses.Add((h,amp));
        try
        {
            b.Hearts=1;
            marker.Confirm(a,b,a,b.Torso);
            marker.Draw(cam,true);
            GameEvents.RaiseHit(b,a,ball,b.Torso);
            t.Check(marker.Visible && !marker.Knockout,"marqueur de touche");
            t.Check(pulses.Count==1 && pulses[0].hand==0,"seule la main du tir vibre");
            yield return .35f;
            marker.Draw(cam,true);
            t.Check(!marker.Visible,"extinction du marqueur");
            b.Hearts=0;
            ball.HolderHand=HandSide.Right;
            marker.Confirm(a,b,a,b.Torso);
            marker.Draw(cam,true);
            GameEvents.RaiseHit(b,a,ball,b.Torso);
            t.Check(marker.Visible && marker.Knockout,"K.O. distinct");
            t.Check(pulses.Count==2 && pulses[1].hand==1 && pulses[1].amp>pulses[0].amp,"K.O. plus net à droite");
            a.HandTracked[1]=false;
            GameEvents.RaiseHit(b,a,ball,b.Torso);
            t.Check(pulses.Count==2,"aucun retour sur la manette perdue");
            marker.Draw(cam,false);
            marker.Draw(cam,true);
            t.Check(!marker.Visible,"pas de résidu après pause");
        }
        finally { Haptics.Unbind(); Haptics.Sink=null; }
    }
}
