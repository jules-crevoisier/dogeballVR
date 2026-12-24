using Godot;
using static EvaArene.ScoreRail;
namespace EvaArene;

/// <summary>Habillage de la sortie spectateur du PC, sans couche d'interface dans les casques.</summary>
public partial class BroadcastPanel : Control
{
    internal Main Game = null!;
    internal string Connection = "";
    internal int Count;
    internal bool Wide, ShowAddress, Local, Duo;
    internal string Recording = "";
    Font title=null!,body=null!;
    readonly Vector2[] labels = new Vector2[4];
    readonly Texture2D heart=HeartIcon();
    readonly StyleBoxFlat glass=Panel(12), tagPane=Panel(8), key=Panel(5);
    readonly ScoreRail rail=new() {Name="Marqueur"};
    string action="",actor="";
    Color actionColor;
    double until;
    BroadcastReplay? replay;
    public bool ShowingReplay => replay?.Showing==true;

    public override void _Ready()
    {
        if (Local) ProcessMode = ProcessModeEnum.Always;
        title=ArenaUi.Heading;
        body=ThemeDB.FallbackFont;
        key.BgColor=new Color("e2e8f0");
        key.ShadowSize=0;
        key.BorderColor=Line;
        TextureFilter=TextureFilterEnum.LinearWithMipmaps;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter=MouseFilterEnum.Ignore;
        AddChild(rail);
        if(!Main.HeadsetView && !HeadsetCam.Wanted && RoomClient.Current==null &&
            (Local || RoomHost.Wanted) && OS.HasFeature("pc") &&
            DisplayServer.GetName()!="headless" && !Main.Flags.Contains("no-replay"))
        {
            replay=new BroadcastReplay(this);
            GameEvents.KnockedOut+=replay.Knockout;
        }
        GameEvents.BallThrown+=Shot;
        GameEvents.Caught+=Catch;
        GameEvents.Parried+=Parry;
        GameEvents.Hit+=Hit;
        BasketHoops.Scored+=Basket;
    }

    public override void _ExitTree()
    {
        if(replay!=null) GameEvents.KnockedOut-=replay.Knockout;
        GameEvents.BallThrown-=Shot;
        GameEvents.Caught-=Catch;
        GameEvents.Parried-=Parry;
        GameEvents.Hit-=Hit;
        BasketHoops.Scored-=Basket;
    }

    static string NameOf(Player p)=> (p.IsHuman || p.RemoteHuman ? "Joueur " : "Bot ")+p.SeatNumber;

    void Flash(Player p,string what)
    {
        actor=NameOf(p);
        action=what;
        actionColor=Tint(p.Team);
        until=GameClock.Now+1.29;
    }
    void Shot(Ball b,Player p,Player? target,int tier,bool pass,bool counter)
    {
        replay?.Shot(b,p,tier,pass,counter);
        if (b.IsLob) Flash(p,"Lob");
        else if (b.Bend!=0) Flash(p,b.Bend<0?"Courbe gauche":"Courbe droite");
    }
    void Catch(Player p,Player? from,Ball b,bool perfect,bool pass) =>
        Flash(p,pass?"Passe reçue":perfect?"Attrape parfaite":"Attrape");
    void Parry(Player p,Ball b)=>Flash(p,"Parade");
    void Basket(Player p,Vector3 centre,int total)=>Flash(p,"Panier +1");
    void Hit(Player victim,Player? from,Ball b,Vector3 pos)
    {
        if(from==null)return;
        Flash(from,victim.Hearts<=0?"K.O.":"Touché");
        replay?.Hit(victim,from,b,pos);
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
        var m=Game.Match;
        rail.Visible=m!=null && m.Phase!=MatchPhase.Boot && !GetTree().Paused;
        if(replay!=null)
        {
            bool enabled=rail.Visible && m?.Practice!=true && (Local || Count>0) && !ShowAddress && Size.X>1 && Size.Y>1;
            replay.Update(enabled ? m!.Phase : MatchPhase.Boot,delta,Size);
        }
        if (!rail.Visible || m==null) return;
        float s=Mathf.Min(Size.X/1280,Size.Y/720);
        rail.Position=new Vector2(Size.X*.5f-222*s,(Size.Y-720*s)*.5f+14*s);
        rail.Scale=Vector2.One*(444*s/960);
        rail.UpdateFace(m);
    }

    void Word(string text,float x,float y,int size,Color color,bool plain=false,bool left=false,int max=1000)
    {
        var font=plain?body:title;
        float width=font.GetStringSize(text,fontSize:size).X;
        if(width>max)
        {
            size=Mathf.Max(11,Mathf.FloorToInt(size*max/width));
            width=font.GetStringSize(text,fontSize:size).X;
        }
        float baseline=y+(font.GetAscent(size)-font.GetDescent(size))*.5f;
        DrawString(font,new(Mathf.Round(left?x:x-width*.5f),Mathf.Round(baseline)),text,fontSize:size,modulate:color);
    }

    void Shortcut(string label,int x,int y,int width=24)
    {
        DrawStyleBox(key,new(x-width*.5f,y-11,width,22));
        Word(label,x,y,13,Ink);
    }

    void Heart(float x,float y,Color c)=>DrawTextureRect(heart,new(x-10,y-10,20,20),false,c);

    // Deux tracés décalés comme les coutures et les deux couleurs d'une balle.
    void Emblem(Vector2 center,float r)
    {
        DrawArc(center,r,-2.14f,.92f,32,Orange,r*.24f,true);
        DrawArc(center,r,1.04f,4.04f,32,Blue,r*.24f,true);
        DrawArc(center+new Vector2(-.64f,-.79f)*r,r,-.09f,1.44f,24,Ink,r*.165f,true);
        DrawArc(center+new Vector2(.64f,.79f)*r,r,Mathf.Pi-.09f,Mathf.Pi+1.44f,24,Ink,r*.165f,true);
    }

    void LiveMark()
    {
        DrawStyleBox(glass,new(26,21,181,42));
        Emblem(new(50,42),11);
        Word("Dogeball",115,41,20,Ink);
        Word("VR",180,42,16,Slate);
        if (!Local && Connection!="DÉMO")
        {
            DrawStyleBox(glass,new(1079,21,175,42));
            DrawCircle(new(1099,42),4.5f,Count>0?Blue:Orange);
            Word("Casques",1148,42,16,Ink,true);
            DrawRect(new Rect2(1191,31,1,22),Line);
            Word(Count+(Game.Match?.Binome==true?" / 2":" / 4"),1222,41,18,Ink);
            if(Recording!="")
            {
                string status=Recording switch { "REC"=>"REC","FIN"=>"Export","ERREUR"=>"Erreur",_=>"Arrêt" };
                DrawStyleBox(tagPane,new(1079,70,175,32));
                DrawCircle(new(1096,86),4,Recording=="REC"?Orange:Slate);
                Word(status,1129,86,13,Ink);
                Shortcut("F9",1179,86,29);
                Word("Vidéos",1222,86,14,Slate,true);
            }
        }
        else
        {
            DrawStyleBox(glass,new(1060,21,194,42));
            DrawCircle(new(1080,42),4.5f,Blue);
            Word(Local?(ShowingReplay?"Pause":"Direct"):"Démonstration",Local?1117:1166,42,16,Ink);
            if (Local)
            {
                Shortcut("L",1171,42);
                Word("Accueil",1217,42,15,Slate,true);
            }
        }
    }

    // Les quatre premiers et le dernier sont les terrains (Le Quartier ajouté au bout pour garder les index des modes).
    static readonly Key[] Options={ Key.H, Key.T, Key.E, Key.F, Key.L, Key.M, Key.V, Key.D, Key.B, Key.Q };
    static readonly string[] Modes={"Libre avec bots","Match","Face à face","Ensemble contre les bots","À deux sans bots"};
    static int MapOption(int court)=>court<4 ? court : 9;
    static Rect2 OptionRect(int i)=>i<4 || i==9 ? new(294+144*(i<4 ? i : 4),19,140,54) : i==8 ? new(275,529,238,49)
            : i<6 ? new(521+(i-4)*246,529,238,49)
            : new(398+(i-6)*246,473,238,46);
    static readonly Rect2 StartMatchRect=new(26,77,204,44);
    static readonly Rect2 PairRect=new(26,130,204,44);
    static readonly Rect2 HeightRect=new(1079,110,175,35);
    double heightsUntil;
    bool CanPair => Game.Match is {Practice:true,Binome:false} && !Duo &&
        Count<=2 && !Game.Players[1].IsHuman && !Game.Players[3].IsHuman;
    Key requested;
    internal Key TakeChoice()
    {
        Key action=requested;
        requested=Key.None;
        return action;
    }
    public override void _Input(InputEvent e)
    {
        if(Local || !RoomHost.Wanted || Game.Match==null || Connection=="DÉMO")return;
        if (Count>0 && e is InputEventKey { Pressed:true,Echo:false,Keycode:Key.F6 })
        {
            Recalibrate();
            return;
        }
        if(e is InputEventKey { Pressed:true,Echo:false } k && System.Array.IndexOf(Options,k.Keycode)>=0)
        {
            requested=k.Keycode;
            return;
        }
        if(e is not InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Left } mouse)return;
        float ratio=Mathf.Min(Size.X/1280,Size.Y/720);
        if(ratio<=.01f)return;
        var point=(mouse.Position-(Size-new Vector2(1280,720)*ratio)*.5f)/ratio;
        if (Count>0 && HeightRect.HasPoint(point)) { Recalibrate(); return; }
        if(Game.Match.Phase==MatchPhase.Boot && Count==0)
        {
            for(int i=0;i<Options.Length;i++)
                if((i is not (6 or 7) || Game.Match.Practice && !Game.Match.Binome) &&
                    OptionRect(i).HasPoint(point))requested=Options[i];
        }
        else if(Game.Match.Practice && Count>0 && StartMatchRect.HasPoint(point))requested=Key.M;
        else if(CanPair && PairRect.HasPoint(point))requested=Key.B;
    }

    void Recalibrate()
    {
        requested=Key.F6;
        heightsUntil=GameClock.Now+6;
    }

    void Heights()
    {
        if (Local || Count<=0) return;
        DrawStyleBox(tagPane,HeightRect);
        Shortcut("F6",1105,127,33);
        Word("Recaler la taille",1186,127,15,Ink,true,max:123);
        if (heightsUntil<=GameClock.Now) return;
        int row=0;
        DrawStyleBox(glass,new(1050,151,204,39+Count*26));
        Word("Hauteur des yeux",1152,171,15,Ink);
        foreach (var p in Game.Players)
        {
            if (!p.IsHuman || row>=Count) continue;
            int y=198+26*row++;
            Word("J"+p.SeatNumber,1071,y,16,Ink,left:true);
            Word(RoomHost.Measuring(p)?"Reste droit…":$"{p.StandingHeight*100:F0} cm",1172,y,16,Ink,true);
        }
    }

    void PickButton(Rect2 rect,Key shortcut,string label,bool active)
    {
        DrawStyleBox(glass,rect);
        var center=rect.GetCenter();
        Shortcut(shortcut.ToString(),(int)rect.Position.X+24,(int)center.Y);
        Word(label,center.X+14,center.Y,17,active?Ink:Slate,!active,max:(int)rect.Size.X-42);
        if(active) DrawRect(new Rect2(rect.Position.X+12,rect.End.Y-5,rect.Size.X-24,4),Blue);
    }

    void Waiting()
    {
        bool preview=Connection=="DÉMO", offline=Connection=="SALLE INDISPONIBLE";
        if (!preview && !offline && Game.Arena is { Station:true } court)
        {
            if(Count==0)
            {
                // Cinq cases de terrain sur la régie (touches H, T, E, F, Q).
                for(int i=0;i<Mathf.Min(Courts.Count,5);i++)
                    PickButton(OptionRect(MapOption(i)),Options[MapOption(i)],Courts.Titles[i],Courts.From(court)==(CourtId)i);
                bool free=Game.Match!.Practice;
                PickButton(OptionRect(8),Key.B,Modes[4],Game.Match.Binome);
                for(int i=4;i<6;i++)PickButton(OptionRect(i),Options[i],Modes[i-4],!Game.Match.Binome && free==(i==4));
                if(free && !Game.Match.Binome)for(int i=6;i<8;i++)PickButton(OptionRect(i),Options[i],Modes[i-4],Duo==(i==7));
            }
            else
            {
                DrawStyleBox(glass,new(430,21,420,48));
                Word(court.Layout.Name+"    ·    "+Modes[Game.Match!.Binome?4:Game.Match.Practice?0:1],640,44,19,Ink);
                if(CanPair) PickButton(PairRect,Key.B,Modes[4],false);
            }
        }
        DrawStyleBox(glass,new(348,595,584,98));
        Emblem(new(400,644),22);
        DrawRect(new Rect2(449,617,1,54),Line);
        string titleText=preview?"Échauffement":offline?"Salle indisponible":Game.Match!.Binome ?
            Count==1?"Un casque sur deux":"Passes et tirs à deux":
            Count>0?"Prêts à jouer":Game.Match.Practice ? Duo?"Deux joueurs contre les bots":"Un joueur par équipe" : "Salle ouverte";
        Word(titleText,474,626,25,Ink,left:true,max:438);
        string connect = Connection=="USB" ? "Choisis Salle PC puis USB dans le casque." :
            "Sur le même Wi-Fi, choisis Salle PC dans le casque.";
        string message = preview ? "Intercepteur    ·    Orange contre Bleu" : offline ? "Vérifie le réseau du PC." :
            ShowAddress ? Connection : Game.Match!.Binome && Count==1 ? "Sur le deuxième Quest, choisis Salle PC." :
            Count>0 ? "La partie va commencer." : connect;
        Word(message,474,661,16,Slate,true,true,436);
        if(!preview && !offline)
        {
            DrawStyleBox(glass,new(26,655,170,38));
            Shortcut("I",48,674);
            Word("Adresse du PC",125,674,15,Ink,true);
        }
    }

    void BallMark(Player p,float x,float y)
    {
        if(p.HeldBall==null) return;
        DrawCircle(new(x,y),5,Ink);
        DrawArc(new(x,y),8,0,Mathf.Tau,26,Line,2,true);
        if(p.Charge01>.02f)DrawArc(new(x,y),8,-Mathf.Pi/2,p.Charge01*Mathf.Tau-Mathf.Pi/2,26,Tint(p.Team),3,true);
    }

    void Tags(Camera3D camera,float ratio)
    {
        int used=0;
        foreach(var p in Game.Players)
        {
            var point=p.HeadPos+Vector3.Up*Mathf.Clamp(Gags.StackTop(p)+.07f,.316f,.9f);   // au-dessus des canards-trophées
            if(p.IsGhost || camera.IsPositionBehind(point))continue;
            if (!Sight.Clear(camera,camera.GlobalPosition,p.HeadPos) && !Sight.Clear(camera,camera.GlobalPosition,p.Torso)) continue;
            var screen=(camera.UnprojectPosition(point)-(Size-new Vector2(1280,720)*ratio)*.5f)/ratio;
            if(screen.Y<120 || screen.Y>597 || screen.X<68 || screen.X>1212)continue;
            var tint=Tint(p.Team);
            bool stunned=p.HandsState==HandsState.Stunned;
            float x=screen.X,y=screen.Y-(stunned?30:11);
            for(int i=0;i<used;i++)
                if(Mathf.Abs(labels[i].X-x)<127 && Mathf.Abs(labels[i].Y-y)<34)
                {y=labels[i].Y-34;i=-1;}
            if(y<107 || (y<173 && Mathf.Abs(x-640)<198) || used>=labels.Length)continue;
            labels[used++]=new(x,y);
            string tag=stunned?"Étourdi":NameOf(p);
            float extra=p.HeldBall==null?0:24;
            float width=title.GetStringSize(tag,fontSize:15).X+34+extra;
            if(y<screen.Y-15)DrawLine(new(x,y+13),new(x,screen.Y),tint,2,true);
            DrawStyleBox(tagPane,new(x-width/2,y-14,width,28));
            DrawCircle(new(x-width/2+13,y),5,tint);
            Word(tag,x+7-extra/2,y,15,Ink);
            BallMark(p,x+width/2-16,y);
        }
    }

    void Roster()
    {
        bool pair=Game.Match!.Binome;
        for(int i=0;i<2;i++)
        {
            int x=i==0?26:1042;
            var tint=i==0?Orange:Blue;
            DrawStyleBox(glass,new(x,pair?645:598,212,pair?48:95));
            if(!pair) DrawRect(new Rect2(x+24,645,171,1),Line);
            DrawRect(new Rect2(x+9,pair?655:612,5,pair?28:67),tint);
            foreach(var p in Game.Players)
            {
                if ((int)p.Team!=i || pair && p.Slot!=0) continue;
                int y=pair?669:622+p.Slot*47;
                if(pair && !p.IsHuman) { Word("Place libre",x+27,y,17,Slate,left:true); continue; }
                bool outOfPlay=p.IsGhost;
                Word(NameOf(p),x+27,y,17,outOfPlay?Slate:Ink,left:true);
                BallMark(p,x+114,y);
                if(outOfPlay)
                {
                    int sec=Mathf.CeilToInt(Game.Match?.RespawnIn(p)??0);
                    Word(sec>0?$"K.O.  {sec} s":"K.O.",x+165,y,16,Slate);
                    continue;
                }
                int count=Mathf.Clamp(Tuning.C.Match.Hearts,1,3);
                for(int j=0;j<count;j++)Heart(x+186-(count-j-1)*22,y+1,j<p.Hearts?tint:Line);
                if(p.HandsState==HandsState.Stunned)
                    DrawRect(new Rect2(x+27,y+14,160*p.StunLeft/Mathf.Max(.1f,p.StunDuration),2),tint);
            }
        }
    }

    void SlowMotion(BroadcastReplay clip)
    {
        var best=clip.Best;
        DrawRect(new Rect2(-1280,-720,3840,2160),new Color("1a1e24bd"));
        DrawStyleBox(glass,new(72,185,1136,494));
        clip.Draw(this,new(80,193,1120,420));
        Word("Ralenti",145,643,22,Ink);
        Word("× 0,5",226,644,19,Slate,true);
        DrawRect(new Rect2(283,632,1,25),Line);
        DrawCircle(new(322,644),7,Tint(best.Team));
        Word(best.Actor,345,643,21,Ink,left:true);
        Word(best.Label,490,643,21,Ink,left:true);
        Word("Retour au direct",1066,643,17,Slate,true);
        Word($"{clip.Remaining:0.0} s".Replace('.',','),1164,643,16,Ink);
        DrawRect(new Rect2(86,667,1108,4),Line);
        DrawRect(new Rect2(86,667,1108*clip.Progress,4),Tint(best.Team));
    }

    public override void _Draw()
    {
        if (Game.Match is not { } m || GetTree().Paused) return;
        float ratio=Mathf.Min(Size.X/1280,Size.Y/720);
        if(ratio<=.01f)return;
        DrawSetTransform(new Vector2((Size.X-1280*ratio)/2,(Size.Y-720*ratio)/2),0,Vector2.One*ratio);
        if(replay is { Showing:true } clip)
        {
            SlowMotion(clip);
            LiveMark();
            return;
        }
        LiveMark();
        Heights();
        if(m.Phase==MatchPhase.Boot){Waiting();return;}
        if(m.Phase is MatchPhase.Playing or MatchPhase.Overtime && GetViewport().GetCamera3D() is { } camera)Tags(camera,ratio);
        Roster();
        if (m.Practice && !Local && Count>0) PickButton(StartMatchRect,Key.M,m.Binome?"Match avec bots":"Lancer le match",false);
        if (!Local && CanPair) PickButton(PairRect,Key.B,Modes[4],false);
        if (!Local && m.Binome && Count>0)
        {
            DrawStyleBox(glass,new(26,131,259,63));
            Word(Count==1?"En attente du 2ᵉ casque":"À deux sans bots",42,149,17,Ink,left:true);
            Word(Count==1?"Choisis Salle PC sur l’autre Quest.":"A pour passer, geste pour tirer",42,175,14,Slate,true,true,228);
        }
        if (ShowAddress && !Local)
        {
            DrawStyleBox(glass,new(340,539,600,42));
            Word(Connection,640,560,19,Ink,true,max:568);
        }
        if(GameClock.Now<until && m.Phase is MatchPhase.Playing or MatchPhase.Overtime)
        {
            float w=title.GetStringSize(action,fontSize:18).X+153;
            float left=640-w*.5f;
            DrawStyleBox(glass,new(left,642,w,45));
            DrawCircle(new(left+19,665),5,actionColor);
            Word(actor,left+69,664,16,Slate);
            DrawRect(new Rect2(left+116,653,1,23),Line);
            Word(action,left+134,664,18,Ink,left:true);
        }
        else if (!Local)
        {
            DrawStyleBox(glass,new(533,651,214,36));
            Shortcut("Espace",577,669,68);
            Word(Wide ? "Caméra auto" : "Vue large",675,669,15,Ink,true);
        }
    }
}
