using Godot;

namespace EvaArene;

/// <summary>La même plaque de score est dessinée sur le moniteur et sur une
/// surface stéréo. Les barres sous chaque équipe indiquent les manches gagnées.</summary>
public partial class ScoreRail : Control
{
    internal static readonly Vector2I Canvas=new(960,512);
    internal static readonly Color Ink=ArenaUi.Carbon, Slate=ArenaUi.Slate, Orange=ArenaUi.Amber,
        Blue=ArenaUi.Teal, Line=new("bccbd5"), Frost=new(ArenaUi.Milk,.95f);
    internal static Color Tint(Team team)=>team==Team.Orange ? Orange : Blue;
    internal static string ClubName(Team team)=>team==Team.Orange?"Orange":"Bleu";

    internal static Texture2D HeartIcon()
    {
        using var img=new Image();
        img.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='96' height='96' viewBox='0 0 24 24'>"+
            "<path fill='white' d='M12 22C10 20 1 14 1 8C1 2 8 0 12 5C16 0 23 2 23 8C23 14 14 20 12 22Z'/></svg>");
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    internal static StyleBoxFlat Panel(int radius)
    {
        var glass=ArenaUi.Glass(radius);
        glass.BgColor=Frost;
        glass.BorderColor=new Color("ffffffea");
        glass.ShadowColor=new Color("1a1e242e");
        glass.ShadowOffset=new(0,radius*.14f);
        glass.ShadowSize=Mathf.Max(2,radius/3);
        return glass;
    }
    readonly StyleBoxFlat glass=Panel(25), notice=Panel(22);
    Texture2D? heart;
    Font type=null!;
    MatchReadout value;
    int o=-1,b=-1,m1,m2,sets,fill;
    int localLife=-1;
    int basketsLeft=-1, basketsRight=-1;
    Team? home;
    public override void _Ready()
    {
        Size=Canvas;
        MouseFilter=MouseFilterEnum.Ignore;
        TextureFilter=TextureFilterEnum.LinearWithMipmaps;
        type=ArenaUi.Heading;
    }

    internal bool UpdateFace(MatchDirector m,Player? p=null)
    {
        var next=MatchReadout.Read(m,p);
        int tick=Mathf.RoundToInt(next.Progress*(next.Large?45:14));
        int life=!Main.HeadsetView && p?.Driver is PcDriver ? p.Hearts : -1;
        int left=m.Hoops?.Total(Team.Orange) ?? -1, right=m.Hoops?.Total(Team.Bleu) ?? -1;
        if (next.Clock==value.Clock && next.Stage==value.Stage && next.Title==value.Title &&
            left==basketsLeft && right==basketsRight &&
            next.Detail==value.Detail && next.TeamMark==value.TeamMark && tick==fill && life==localLife &&
            m.RoundKo[0]==o && m.RoundKo[1]==b && m.RoundsWon[0]==m1 && m.RoundsWon[1]==m2 &&
            home==p?.Team && sets==Tuning.C.Match.RoundsToWin) return false;
        localLife=life; home=p?.Team; sets=Tuning.C.Match.RoundsToWin;
        basketsLeft=left; basketsRight=right;
        value=next; fill=tick;
        o=m.RoundKo[0]; b=m.RoundKo[1];m1=m.RoundsWon[0];m2=m.RoundsWon[1];
        QueueRedraw();
        return true;
    }

    // La lecture de match reste identique pour l'annonceur et les tests.
    // Seule la mise en forme de l'écran varie avec la place disponible.
    static string Sentence(string message)
    {
        var s=string.Join(' ',message.Split(' ',System.StringSplitOptions.RemoveEmptyEntries));
        if(s.Length==0) return s;
        s=s.ToLowerInvariant().Replace(" / ","  ·  ").Replace("k.o.","K.O.")
            .Replace("orange","Orange").Replace("bleu","Bleu").Replace("x pour","X pour");
        return char.ToUpperInvariant(s[0])+s.Substring(1);
    }

    internal static string StageName(string stage) => stage.StartsWith("FIN   /")
        ? $"Fin · Manche {stage.Substring(stage.LastIndexOf(' ')+1)}" : Sentence(stage);

    void Caption(string label,float x,float y,int size,Color color,int max=1000,bool regular=false)
    {
        var font=regular?ThemeDB.FallbackFont:type;
        float width=font.GetStringSize(label,fontSize:size).X;
        if (width>max)
        {
            size=Mathf.Max(16,Mathf.FloorToInt(size*max/width));
            width=font.GetStringSize(label,fontSize:size).X;
        }
        var baseline=y+(font.GetAscent(size)-font.GetDescent(size))*.5f;
        DrawString(font,new(Mathf.Round(x-width*.5f),Mathf.Round(baseline)),label,fontSize:size,modulate:color);
    }

    void TeamScore(int side,int won,int points,Color color)
    {
        float name=480+side*288;
        bool practice=value.Stage=="ENTRAÎNEMENT";
        int n=Mathf.Clamp(sets,1,5);
        // Une seule encre pour les chiffres. La couleur appartient à l'équipe.
        float edge=480+side*384;
        DrawLine(new(edge,46),new(edge,106),color,12,true);
        DrawCircle(new(edge,46),6,color);
        DrawCircle(new(edge,106),6,color);
        bool hoops=basketsLeft>=0;
        Caption(hoops ? (side<0?"J1":"J2") : ClubName(side<0?Team.Orange:Team.Bleu),name,practice?74:60,hoops?49:37,Ink,140);
        if(hoops)
        {
            Caption((side<0?basketsLeft:basketsRight).ToString(),480+side*168,51,48,Ink,92);
            Caption(points.ToString(),480+side*168,102,39,Slate,92);
        }
        else Caption(points.ToString(),480+side*168,74,74,Ink,94);
        float span=Mathf.Min(46,125f/n);
        for(int i=0;!practice && i<n;i++)
        {
            var c=i<won?color:Line;
            DrawRect(new Rect2(name+(i-n*.5f)*span+4,95,span-8,9),c);
        }
        DrawRect(new Rect2(480+side*112-1,39,2,74),Line);
    }

    void Lives()
    {
        float center=home==Team.Orange?192:768;
        var col=home==Team.Orange?Orange:Blue;
        int n=Mathf.Clamp(Tuning.C.Match.Hearts,1,3);
        DrawStyleBox(notice,new(center-62,147,124,46));
        for(int i=0;i<n;i++)
        {
            var x=center+(i-(n-1)*.5f)*36;
            var c=i<localLife?col:Line;
            DrawTextureRect(heart??=HeartIcon(),new(x-16,154,32,32),false,c);
        }
    }

    void Announcement()
    {
        bool large=value.Large;
        bool start=large && !value.Break;
        var tone=value.TeamMark is Team club?Tint(club):value.Title=="ÉTOURDI"?Orange:Blue;
        string title=Sentence(value.Title);
        string detail=Sentence(value.Detail);
        // Les K.O. sont déjà aux extrémités du chrono. Pendant les pauses,
        // on précise le résultat en manches et l'échéance suivante.
        if (value.Title.StartsWith("+1") && detail.EndsWith("K.O.")) detail="";
        if (value.Title=="PROLONGATION") { title=detail; detail=""; }
        if (value.Stage.StartsWith("FIN   /") || value.Detail.StartsWith("MANCHES   "))
            detail=$"Score du match   {m1} – {m2}";
        if (value.Stage=="FIN DU MATCH")
        {
            title=value.TeamMark==Team.Bleu?"Victoire de l’équipe bleue":"Victoire de l’équipe orange";
            int after=value.Detail.IndexOf('/');
            detail=after<0?"":Sentence(value.Detail.Substring(after+1));
        }
        bool compact=detail.Length==0;
        int w=large?(start?550:664):compact?(title.Length>11?420:322):477;
        int h=large?(compact?108:168):compact?74:112;
        int y=large?182:compact?155:191;
        float left=480-w*.5f;
        DrawStyleBox(notice,new Rect2(left,y,w,h));
        if(start)
        {
            float mid=y+h*.5f;
            DrawArc(new(left+89,mid),58,0,Mathf.Tau,72,Line,7,true);
            if(value.Progress>.001f)
                DrawArc(new(left+89,mid),58,-Mathf.Pi/2,-Mathf.Pi/2+Mathf.Tau*value.Progress,72,tone,8,true);
            Caption(title,left+89,mid-2,76,Ink,93);
            Caption("Départ imminent",left+342,mid-26,46,Ink,340);
            Caption(detail,left+342,mid+28,32,Slate,344,true);
            return;
        }
        int size=large?52:39;
        float center=y+(compact?h*.5f:large?56:35);
        Caption(title,480,center,size,Ink,w-48);
        if(!compact) Caption(detail,480,y+(large?111:77),large?33:29,Slate,w-42,true);
        if(value.Progress>0)
        {
            float span=w-64;
            DrawRect(new Rect2(left+32,y+h-10,span,5),new Color("d6dfe7"));
            DrawRect(new Rect2(left+32,y+h-10,span*Mathf.Clamp(value.Progress,0,1),5),tone);
        }
    }

    public override void _Draw()
    {
        if(o<0)return;
        DrawStyleBox(glass,new Rect2(65,14,830,122));
        TeamScore(-1,m1,o,Orange);
        TeamScore(1,m2,b,Blue);
        bool final=value.Stage=="FIN DU MATCH";
        string stage=final?"Manches":StageName(value.Stage);
        if(basketsLeft>=0)
        {
            Caption("Paniers",480,51,38,Ink,198);
            Caption("K.O.",480,102,34,Slate,196);
        }
        else
        {
            Caption(stage,480,45,30,Slate,196,true);
            Caption(final?$"{m1} – {m2}":value.Clock,480,93,56,Ink,196);
        }
        if(localLife>=0 && value.Playing) Lives();
        if(!string.IsNullOrEmpty(value.Title)) Announcement();
    }
}

/// <summary>Une seule surface en VR, redessinée uniquement sur changement
/// de texte, de score ou de progression, sans 2D plaquée sur un seul œil.</summary>
public partial class HeadsetScore : MeshInstance3D
{
    readonly ScoreRail face=new(){Name="Marqueur"};
    readonly SubViewport buffer=new()
    {
        Name="Impression",Size=ScoreRail.Canvas,TransparentBg=true,Disable3D=true,
        RenderTargetUpdateMode=SubViewport.UpdateMode.Once
    };
    public override void _Ready()
    {
        AddChild(buffer);buffer.AddChild(face);
        float width=Main.HeadsetView?1.235f:1.55f;
        float height=width*ScoreRail.Canvas.Y/ScoreRail.Canvas.X;
        Position=new(0,(Main.HeadsetView?1.03f:1.457f)-height*.5f,-1.7f);
        Mesh=new QuadMesh { Size=new(width,height) };
        MaterialOverride=new StandardMaterial3D
        {
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture=buffer.GetTexture(),
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest=true,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled, RenderPriority=102,
            TextureFilter=BaseMaterial3D.TextureFilterEnum.Linear,
            DisableFog=true
        };
        CastShadow=ShadowCastingSetting.Off;
    }

    internal void UpdateScore(MatchDirector m,Player? p)
    {
        if(face.UpdateFace(m,p)) buffer.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }
}
