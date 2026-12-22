using Godot;

namespace EvaArene;

internal partial class BasketHoops
{
    readonly MeshInstance3D[] nets = new MeshInstance3D[2];
    readonly Label3D[] counters = new Label3D[2];
    readonly float[] elapsed = { 1, 1 };

    public override void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://assets/models/halle/panier.glb");
        var enamel = Halle.Finish();
        for (int i=0;i<2;i++)
        {
            int side = i*2-1;
            var root = new Node3D {
                Name = side<0 ? "Ouest" : "Est",
                Position = Centre(side), Rotation = new(0,-side*Mathf.Pi*.5f,0)
            };
            AddChild(root);
            var assembly = scene.Instantiate<Node3D>();
            root.AddChild(assembly);
            foreach (MeshInstance3D part in assembly.FindChildren("*","MeshInstance3D",true,false))
            {
                part.MaterialOverride = enamel;
                part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if (part.Name == "Filet") nets[i]=part;
            }
            counters[i] = Halle.Mark(root,"",new(0,.744f,-.51f),0,.154f,ArenaUi.Paper);
            counters[i].Name="Compteur";
            if (RoomClient.Current==null) AddColliders(root);
        }
        UpdateTotals();
        SetProcess(false);
    }

    // Le même balayage de sphère que pour les obstacles de la halle traite
    // la planche et le métal. Le filet en dessous n'est jamais un mur.
    static void AddColliders(Node3D root)
    {
        var body = new StaticBody3D { CollisionLayer=Layers.Decor, CollisionMask=0 };
        root.AddChild(body);
        body.AddChild(new CollisionShape3D {
            Shape=new BoxShape3D { Size=new(2.1f,1.26f,.15f) }, Position=new(0,.4f,-.63f)
        });
        const int steps=20;
        var hoop = new CapsuleShape3D {
            Radius=Tube, Height=2f*(Radius*Mathf.Sin(Mathf.Pi/steps)+Tube)
        };
        for (int j=0;j<steps;j++)
        {
            var axis = new Basis(Vector3.Up,Mathf.Tau*j/steps);
            body.AddChild(new CollisionShape3D {
                Shape=hoop, Position=axis.Z * (Radius*Mathf.Cos(Mathf.Pi/steps)),
                Basis=axis * new Basis(Vector3.Forward,Mathf.Pi*.5f)
            });
        }
    }

    void UpdateTotals()
    {
        foreach (var label in counters)
        {
            label.Text = $"J1  {totals[0]:00}     {totals[1]:00}  J2";
            ArenaUi.Fit(label,1.18f,.155f);
        }
    }

    void Celebrate(Vector3 rim, Team team)
    {
        elapsed[rim.X<0 ? 0 : 1] = 0f;
        FxDirector.Current?.HoopBurst(rim,team);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        bool moving = false;
        for (int i=0;i<2;i++)
        {
            if (elapsed[i]>=1) continue;
            float t=elapsed[i]=Mathf.Min(1,elapsed[i]+(float)delta/.82f);
            // Étirement vers le bas puis oscillation amortie au retour.
            float wave = Mathf.Sin(5*Mathf.Pi*t)*Mathf.Exp(-4.6f*t)*(1-t);
            nets[i].Scale = new(1+.12f*wave,1+.51f*wave,1+.12f*wave);
            counters[i].Modulate = ArenaUi.Gold.Lerp(ArenaUi.Paper,t);
            moving |= t<1;
        }
        if (!moving) SetProcess(false);
    }
}

public partial class FxDirector
{
    internal void HoopBurst(Vector3 rim, Team team)
    {
        if (NearViewer(rim)) return;
        // Réutilise les éclats précalculés, jamais de flash plein écran.
        SparksAt(rim,ArenaUi.Orange,1.43f);
        SparksAt(rim + Vector3.Down*.21f,FxKit.TeamColor(team),.91f);
    }
}
