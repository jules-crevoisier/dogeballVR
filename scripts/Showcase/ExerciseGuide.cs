using Godot;

namespace EvaArene;

/// <summary>Signaux du moniteur, ancrés dans le couloir d'échauffement.</summary>
public partial class ExerciseGuide : Node3D
{
    public const int Count = 8;
    readonly string[] names = {
        "Prends le ballon", "Vise le joueur bleu", "Attrape le ballon", "Attrape et renvoie",
        "Dévie le tir", "Change de main", "Fais une passe", "Courbe ou lob"
    };
    public Label3D Hint { get; private set; } = null!;
    public Label3D Signal { get; private set; } = null!;
    Label3D title = null!, number = null!, choices = null!;
    Sprite3D[] inputs = null!;
    int step = -1;
    double help;
    int previousKey=-1;
    string previousHint="", fraction="";

    public override void _Ready()
    {
        ArenaUi.Plate(this,new(2.615f,.725f),new(0,.582f,-.013f),ArenaUi.Milk,13,7);
        number=ArenaUi.Caption(this,"",0,.811f,.063f,ArenaUi.DeepTeal,true,order:9);
        title=ArenaUi.Caption(this,"",0,.673f,.112f,ArenaUi.Carbon,true,order:9);
        Hint=ArenaUi.Caption(this,"",0,.49f,.068f,ArenaUi.Carbon,order:9);
        Hint.Name="Consigne";
        choices=ArenaUi.Caption(this,"",0,.341f,.048f,ArenaUi.Slate,order:9);
        Signal=ArenaUi.Caption(this,"",0,.355f,.077f,ArenaUi.DeepTeal,true,order:10);
        Signal.Name="Signal";
        // Un exemplaire par commande. Aucune conversion SVG dans la boucle de jeu.
        string[] keys=Main.HeadsetView ? new[]{"gachette","poignee","paume","passe-a"} :
            new[]{"clic-droit","clic-gauche","espace","passe-f"};
        inputs=new Sprite3D[keys.Length];
        for(int i=0;i<keys.Length;i++)
        {
            inputs[i]=ArenaUi.Icon(this,keys[i],new(0,.49f,0),.111f,Colors.White,9);
            inputs[i].Visible=false;
        }
        UpdateStep(0,false);
    }

    public void UpdateStep(int index,bool held,bool useSide=false)
    {
        if(step!=index)
        {
            step=index;
            title.Text=names[step];
            fraction=$"{step+1:00}   /   {Count:00}";
            choices.Text=Main.HeadsetView ? "Y   Refaire         X   Suivant         Clic stick gauche   Pause" :
                "R   Refaire         Entrée   Suivant         P   Pause";
            choices.Visible=false;
            help=GameClock.Now+.55;
        }
        int key = step switch {
            7 when held && useSide => 1,
            1 or 3 or 7 when held => Main.HeadsetView ? 0 : 1,
            4 => 2,
            5 when held && !Main.HeadsetView => 3,
            6 when held => 3,
            _ => 0
        };
        bool success=Signal.Text=="RÉUSSI";
        bool empty=string.IsNullOrEmpty(Hint.Text);
        bool show=!empty && Signal.Text.Length==0;
        if (step==7 && Main.HeadsetView)
        {
            string detail=!held ? "Y   Refaire         X   Suivant         Clic stick gauche   Pause" :
                useSide ? "Poignée gauche ou droite pour courber. Les deux pour lober." :
                "Vise, puis relâche l’index. Garde la ou les poignées serrées.";
            if (choices.Text!=detail) choices.Text=detail;
        }
        Signal.Visible=!success && Signal.Text.Length>0;
        Hint.Modulate=success ? ArenaUi.DeepTeal : ArenaUi.Carbon;
        string mark = success ? "RÉUSSI" : fraction;
        if(number.Text!=mark) number.Text=mark;
        choices.Visible=show && GameClock.Now>=help;
        if (!show) key=-1;
        if (previousHint==Hint.Text && previousKey==key) return;
        previousHint=Hint.Text;
        previousKey=key;
        ArenaUi.Fit(Hint,2.218f,.068f);
        ArenaUi.Fit(choices,2.315f,.049f);
        var font=Hint.Font ?? ThemeDB.FallbackFont;
        float width=font.GetStringSize(previousHint,HorizontalAlignment.Left,-1,Hint.FontSize).X;
        float left=width*Hint.PixelSize*.5f+.026f;
        Hint.Position=new(show?.067f:0,.49f,0);
        for(int i=0;i<inputs.Length;i++)
        {
            inputs[i].Visible=i==key && show;
            if(inputs[i].Visible) inputs[i].Position=new(-left,.494f,0);
        }
    }
}
