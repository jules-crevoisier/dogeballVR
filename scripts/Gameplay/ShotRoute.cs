using Godot;

namespace EvaArene;

/// <summary>Choix déterministe au lâcher. Le guide et le tir interrogent les mêmes
/// volumes. Une fois lancé, le ballon ne corrige jamais sa route pour rattraper
/// un adversaire qui a esquivé.</summary>
internal readonly struct ShotRoute
{
    internal readonly ShotArc Arc;
    internal readonly float Limit;
    internal bool Blocked => Limit<1f;
    internal readonly int Attempts;

    ShotRoute(ShotArc arc,float limit,int attempts)
    {
        Arc=arc;
        Limit=limit;
        Attempts=attempts;
    }

    // Multiplicateurs de la largeur demandée et de la hauteur d'un lob.
    // Les courbes gardent le côté choisi. Un lob privilégie le plan vertical.
    static readonly (float Width,float Height)[] Curves =
    {
        (1,0), (1.38f,0), (.72f,0), (1,.29f), (1.75f,.15f),
        (.54f,.28f), (1,.55f), (.38f,0), (1.33f,.58f),
        (.58f,.72f), (.22f,.53f), (.72f,.97f), (.16f,0), (.18f,1.14f)
    };
    static readonly (float Width,float Height)[] Lobs =
    {
        (0,1), (0,1.32f), (0,.76f), (0,.54f),
        (.44f,1), (-.44f,1), (.9f,1.12f), (-.9f,1.12f),
        (0,.36f), (.7f,.63f), (-.7f,.63f), (1.28f,.61f), (-1.28f,.61f), (0,.21f)
    };

    // Le bord intérieur des rambardes sert de limite également au-dessus de
    // celles-ci. L'atelier possède un plafond physique plus bas que la halle.
    internal static Aabb Envelope(Arena arena,float radius)
    {
        float x=arena.Layout.HalfX-.16f-radius;
        float z=arena.Layout.HalfZ-(arena.Training ? .225f : .16f)-radius;
        float top=arena.Training ? 4.985f : 6.25f;
        return new Aabb(new Vector3(-x,radius,-z),new Vector3(2*x,top-2*radius,2*z));
    }

    internal static bool TryPlan(Arena? court,Vector3 start,Vector3 end,float input,out ShotRoute result)
    {
        result=default;
        if (!ShotArc.TryMake(start,end,input,out var initial)) return false;
        if (court==null)
        {
            result=new ShotRoute(initial,1,1);
            return true;
        }
        float radius=Tuning.C.Throw.BallRadius;
        var bounds=Envelope(court,radius);
        // Réduire la portée d'un tir libre vers la touche, sans tourner le cap.
        var inner=bounds.Grow(-.045f);
        var delta=end-start;
        float fraction=1;
        for (int i=0;i<3;i++)
        {
            if (delta[i]>.0001f) fraction=Mathf.Min(fraction,(inner.End[i]-start[i])/delta[i]);
            if (delta[i]<-.0001f) fraction=Mathf.Min(fraction,(inner.Position[i]-start[i])/delta[i]);
        }
        if (fraction<1)
        {
            if (fraction<=0 || !ShotArc.TryMake(start,start+delta*fraction,input,out var clipped))
            {
                result=new ShotRoute(initial,0,1);
                return true;
            }
            initial=clipped;
            end=initial.End;
        }

        bool lob=initial.IsLob;
        float d=start.DistanceTo(end);
        float width=lob ? Mathf.Min(2.42f,d*.237f) : initial.Bend;
        float height=Mathf.Min(2.75f,d*.32f);
        var choices=lob ? Lobs : Curves;
        // Un contact dès la paume est commun à toutes les variantes.
        if (Clearance(court,start,bounds,radius)<=.02f)
        {
            result=new ShotRoute(initial,0,1);
            return true;
        }
        float best=-1;
        var fallback=initial;
        for (int i=0;i<choices.Length;i++)
        {
            var (w,h)=choices[i];
            var arc=i==0 ? initial : new ShotArc(start,end,width*w,height*h,lob);
            float limit=Passage(court,arc,bounds,radius);
            if (limit>=1)
            {
                result=new ShotRoute(arc,1,i+1);
                return true;
            }
            if (limit>best) { best=limit; fallback=arc; }
        }
        // Un trajet impossible garde le premier contact visible. Le balayage
        // physique reste actif et produit le rebond normal, y compris en réseau.
        result=new ShotRoute(fallback,best,choices.Length);
        return true;
    }

    static float Clearance(Arena court,Vector3 p,Aabb bounds,float radius)
    {
        var near=p-bounds.Position;
        var far=bounds.End-p;
        float edge=Mathf.Min(Mathf.Min(near.X,far.X),Mathf.Min(Mathf.Min(near.Z,far.Z),Mathf.Min(near.Y,far.Y)));
        return edge<=.02f ? edge : Mathf.Min(edge,court.DistanceToShotObstacle(p)-radius);
    }

    static float Passage(Arena court,ShotArc arc,Aabb bounds,float radius)
    {
        // La distance au premier solide borne la longueur de pas sûre. En
        // espace libre, quelques points suffisent même pour traverser la salle.
        // À proximité du décor, 2 cm de marge à chaque extrémité autorisent
        // 4 cm entre mesures. Jamais de rayons ni de requêtes physiques par essai.
        float s=0;
        for (int n=0;n<112;n++)
        {
            float t=Mathf.Min(s/arc.Length,1);
            float free=Clearance(court,arc.Point(t),bounds,radius);
            if (free<=.02f) return Mathf.Min(.9999f,t);
            if (t>=1) return 1f;
            s+=Mathf.Max(.04f,free);
        }
        return Mathf.Min(.9999f,s/arc.Length);
    }
}
