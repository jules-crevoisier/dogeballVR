using Godot;

namespace EvaArene;

/// <summary>Profil des distributeurs ronds de gare.py, commun aux tirs et aux regards des bots.</summary>
internal readonly struct RespawnTable
{
    // Le champ Height du plot est la position de la balle, pas la hauteur du
    // meuble. Les étages suivent le socle, le fût et les anneaux du plateau.
    static readonly (float Bottom, float Top, float Radius)[] Bands =
    {
        (0, .118f, .330f),
        (.118f, .158f, .270f),
        (.158f, .190f, .205f),
        (.190f, .779f, .179f),
        (.779f, .824f, .208f),
        (.824f, .8545f, .250f),
        (.8545f, .9255f, .309f),
        (.9255f, .9735f, .293f)
    };

    readonly Vector2 centre;
    readonly Aabb guard;
    RespawnTable(MapLayout.PadT pad)
    {
        centre = new(pad.Pos[0],pad.Pos[1]);
        // Face avant du plateau, ouverte à l'arrière et sur les côtés.
        // Le bord supérieur à 1,14 m laisse passer une balle de 9 cm à 1,26 m.
        var mid=new Vector3(centre.X-Mathf.Sign(centre.X)*.310f,.87f,centre.Y);
        var size=new Vector3(.090f,.540f,.780f);
        guard = new Aabb(mid-size*.5f,size);
    }

    internal static RespawnTable[] From(MapLayout layout)
    {
        if (!layout.IsStation)
            return System.Array.Empty<RespawnTable>();
        return layout.Pads.ConvertAll(pad => new RespawnTable(pad)).ToArray();
    }

    internal void AddCover(StaticBody3D decor)
    {
        // Même corps statique que les caisses. Le passage dans l'atelier
        // désactive également les tables et leurs protections.
        decor.AddChild(new CollisionShape3D
        {
            Shape=new BoxShape3D { Size=guard.Size },
            Position=guard.GetCenter()
        });
        foreach (var (bottom,top,r) in Bands)
            decor.AddChild(new CollisionShape3D
            {
                Shape=new CylinderShape3D { Radius=r, Height=top-bottom },
                Position=new Vector3(centre.X,(bottom+top)*.5f,centre.Y)
            });
    }

    internal float DistanceTo(Vector3 p)
    {
        float best=p.DistanceSquaredTo(p.Clamp(guard.Position,guard.End));
        float radial=centre.DistanceTo(new Vector2(p.X,p.Z));
        foreach (var (bottom,top,r) in Bands)
        {
            float dy=p.Y-Mathf.Clamp(p.Y,bottom,top);
            float dr=Mathf.Max(0,radial-r);
            best=Mathf.Min(best,dy*dy+dr*dr);
        }
        return Mathf.Sqrt(best);
    }

    internal bool Blocks(Vector3 a, Vector3 b)
    {
        if (guard.IntersectsSegment(a,b)) return true;
        if (Mathf.Min(a.Y,b.Y)>Bands[^1].Top || Mathf.Max(a.Y,b.Y)<0) return false;
        var start=new Vector2(a.X,a.Z)-centre;
        var delta=new Vector2(b.X-a.X,b.Z-a.Z);
        float dy=b.Y-a.Y;
        float len2=delta.LengthSquared();
        float nearest=len2<1e-10f ? 0 : -start.Dot(delta)/len2;
        if ((start+delta*Mathf.Clamp(nearest,0f,1f)).LengthSquared()>Bands[0].Radius*Bands[0].Radius)
            return false;
        foreach (var (bottom,top,r) in Bands)
        {
            // Restreindre le segment à la hauteur du cylindre, puis chercher
            // son point le plus proche de l'axe. Fonctionne aussi à la verticale.
            float lo=0, hi=1;
            if (Mathf.Abs(dy)<1e-6f)
            {
                if (a.Y<bottom || a.Y>top) continue;
            }
            else
            {
                float t0=(bottom-a.Y)/dy, t1=(top-a.Y)/dy;
                lo=Mathf.Max(0,Mathf.Min(t0,t1));
                hi=Mathf.Min(1,Mathf.Max(t0,t1));
                if (lo>hi) continue;
            }
            if ((start+delta*Mathf.Clamp(nearest,lo,hi)).LengthSquared()<=r*r) return true;
        }
        return false;
    }

    // Deux protections, une seule surface. Le shader de la piste attend des
    // positions en repère terrain et des couleurs de sommets linéaires.
    internal static void AddGuards(Node3D court, MapLayout layout)
    {
        var mesh=new MeshBuilder();
        foreach (var table in From(layout)) table.DrawGuard(mesh);
        if (mesh.Build() is { } geometry)
            court.AddChild(new MeshInstance3D { Name="ProtectionsService", Mesh=geometry });
    }

    void DrawGuard(MeshBuilder m)
    {
        var mid=guard.GetCenter();
        var half=guard.Size*.5f;
        var vinyl=new Color(centre.X<0?"e24a22":"215bbc").SrgbToLinear();
        var navy=new Color("152336").SrgbToLinear();
        var cream=new Color("f2dcba").SrgbToLinear();
        var piping=new Color("ad7954").SrgbToLinear();
        const int steps=4, count=4*steps;
        Vector3 Point(int i, float x, float inset)
        {
            int quadrant=(i%count)/steps;
            float angle=(quadrant+(i%steps)/(steps-1f))*Mathf.Pi*.5f;
            const float radius=.058f;
            float z=(quadrant==0 || quadrant==3 ? 1 : -1)*(half.Z-radius);
            float y=(quadrant<2 ? 1 : -1)*(half.Y-radius);
            return mid+new Vector3(x,y+Mathf.Sin(angle)*(radius-inset),z+Mathf.Cos(angle)*(radius-inset));
        }
        void Band(float fromX,float fromInset,float toX,float toInset,Color color, Vector3 normal)
        {
            for (int i=0;i<count;i++)
            {
                var a=Point(i,fromX,fromInset);
                var b=Point(i+1,fromX,fromInset);
                var outwards=normal==Vector3.Zero ? (a+b)*.5f-mid : normal;
                m.Quad3(a,b,Point(i+1,toX,toInset),Point(i,toX,toInset),color,outwards);
            }
        }
        Band(-.024f,0,.024f,0,navy,Vector3.Zero);
        foreach (int side in new[]{-1,1})
        {
            var n=side*Vector3.Right;
            float face=side*half.X;
            Band(side*.024f,0,side*.037f,.012f,navy,n);
            Band(side*.037f,.012f,side*.037f,.020f,piping,n);
            Band(side*.037f,.020f,face,.034f,vinyl,n);
            for (int i=0;i<count;i++)
                m.Tri3(mid+n*half.X,Point(i,face,.034f),Point(i+1,face,.034f),vinyl,n);
            // Deux filets ivoire, comme sur les coussins du terrain.
            foreach (float y in new[]{.114f,.15f})
            {
                var p=mid+n*(half.X+.0015f)+Vector3.Up*y;
                var w=Vector3.Back*(half.Z-.036f);
                var h=Vector3.Up*.009f;
                m.Quad3(p-w-h,p+w-h,p+w+h,p-w+h,cream,n);
            }
        }
    }
}
