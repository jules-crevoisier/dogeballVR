using Godot;
namespace EvaArene;

public partial class AudioDirector
{
    internal enum Track { Verriere, Rebond, Prise, Decisive }
    internal static readonly string[] TrackNames={"verriere","rebond","prise","decisive"};
    // Deux décodeurs au plus, uniquement pendant la transition. Les fichiers restent compressés.
    readonly AudioStreamOggVorbis?[] tracks=new AudioStreamOggVorbis?[4];
    readonly AudioStreamPlayer[] deck=new AudioStreamPlayer[2];
    int playing=-1;
    Track cue;
    float transition,practiceSeconds;

    void PrepareMusic()
    {
        for(int i=0;i<TrackNames.Length;i++)
        {
            tracks[i]=GD.Load<AudioStreamOggVorbis>($"res://assets/audio/musique/{TrackNames[i]}.ogg");
            if(tracks[i] is { } song) song.Loop=true;
        }
        for(int i=0;i<2;i++)
        {
            deck[i]=new AudioStreamPlayer{Name="Musique"+i, Bus=BusMusic};
            AddChild(deck[i]);
        }
        PlayTrack(Track.Verriere,0);
    }

    internal static Track SelectTrack(MatchPhase phase,bool practice,float left,float practiceTime)
    {
        if(phase==MatchPhase.Overtime) return Track.Decisive;
        if(phase is not (MatchPhase.Playing or MatchPhase.Countdown)) return Track.Verriere;
        // Ne pas confondre le chrono à zéro du jeu libre et la fin d'une manche.
        if(practice) return practiceTime%186f<96f ? Track.Rebond : Track.Prise;
        if(phase==MatchPhase.Playing && left<=20f) return Track.Decisive;
        return Track.Prise;
    }

    void PlayTrack(Track next,int round)
    {
        var stream=tracks[(int)next];
        if(stream==null && playing>=0) return;
        int incoming=playing==0 ? 1 : 0;
        var p=deck[incoming];
        p.Stop();
        p.Stream=(AudioStream?)stream ?? AudioBank.Get("musique_arene");
        transition=playing<0 ? 1f : 0f;
        p.VolumeDb=playing<0 ? 0f : -60f;
        // Entrée différente par manche, toujours en début de phrase de huit mesures.
        int phrase=next==Track.Prise ? Mathf.PosMod(round-1,3) : next==Track.Verriere ? Mathf.PosMod(round,4) : 0;
        p.Play(stream==null ? 0 : phrase*(next==Track.Verriere ? 20f : 15f));
        playing=incoming;
        cue=next;
    }

    float UpdateMusic(float dt)
    {
        var match=MatchDirector.Current;
        bool lesson=ShowcaseDirector.Instance?.Tuto!=null;
        bool menu=ShowcaseDirector.Instance?.Menu!=null;
        MatchPhase phase=lesson || menu ? MatchPhase.Boot : match?.Phase ?? MatchPhase.Boot;
        bool practice=match?.Practice==true && phase==MatchPhase.Playing;
        practiceSeconds=practice ? (practiceSeconds+dt)%186f : 0f;
        var next=SelectTrack(phase,practice,match?.RoundTimeLeft ?? 0f,practiceSeconds);
        if(transition<1)
        {
            transition=Mathf.Min(1,transition+dt/.84f);
            float t=transition*Mathf.Pi*.5f;
            deck[playing].VolumeDb=Mathf.LinearToDb(Mathf.Max(.001f,Mathf.Sin(t)));
            deck[1-playing].VolumeDb=Mathf.LinearToDb(Mathf.Max(.001f,Mathf.Cos(t)));
            if(transition>=1) deck[1-playing].Stop();
        }
        if(transition>=1 && cue!=next)
        {
            // Une brève pause de manche laisse jouer la fin du morceau en sourdine.
            if(phase is not (MatchPhase.RoundEnd or MatchPhase.Pause)) PlayTrack(next,match?.Round ?? 0);
        }
        if(lesson) return -9f;
        if(phase is MatchPhase.Countdown or MatchPhase.Pause or MatchPhase.RoundEnd) return -5f;
        return cue==Track.Decisive ? 1.5f : menu ? -2f : 0f;
    }
}
