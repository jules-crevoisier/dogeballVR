using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Traînée en ruban maillé reconstruit sur le CPU à chaque image (au plus <see cref="MaxPoints"/> points, une seule surface) :
/// plus longue et plus large selon le palier, cœur chaud blanc dès le palier 2. Le ruban est tourné vers la caméra.
/// Posé en « TopLevel » : il vit dans le repère du monde, la balle ne le traîne pas avec elle.
/// </summary>
public partial class TrailRibbon : MeshInstance3D
{
    public const int MaxPoints = 40;
    struct Pt { public Vector3 P; public double T; }

    readonly List<Pt> pts = new(MaxPoints+1);
    readonly ImmediateMesh mesh = new();
    ShaderMaterial mat = null!;
    readonly Vector3[] side = new Vector3[MaxPoints];
    readonly Vector3[] orbit = new Vector3[MaxPoints];
    readonly float[] k = new float[MaxPoints];

    /// <summary>Durée de vie d'un point (s) : c'est la longueur de la traînée.</summary>
    public float Lifetime = 0.2f;
    public float Width = 0.07f;
    public Color Color = Colors.White;
    /// <summary>0..1 : part de cœur blanc au centre du ruban.</summary>
    public float Heat;
    public float Curl;
    public bool Pass;
    public int Family=-1;
    Vector3 previousSide;
    Vector3 lastVertex;
    /// <summary>Gelé (arrêt sur image) : plus de nouveau point, plus de vieillissement.</summary>
    public bool Frozen;
    double frozenAt;

    public int PointCount => pts.Count;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        Mesh = mesh;
        CastShadow = ShadowCastingSetting.Off;
        mat = new ShaderMaterial { Shader=GD.Load<Shader>("res://shaders/sillage.gdshader") };
        ExtraCullMargin = 50f;
    }

    /// <summary>Ajoute la position courante de la tête de traînée (ignorée si trop proche du dernier point).</summary>
    public void Push(Vector3 p)
    {
        if (Frozen) return;
        if (pts.Count > 0 && pts[^1].P.DistanceSquaredTo(p) < 0.0009f) return;
        pts.Add(new Pt { P = p, T = GameClock.Now });
        if (pts.Count > MaxPoints) pts.RemoveAt(0);
    }

    public void Clear() { pts.Clear(); mesh.ClearSurfaces(); previousSide=Vector3.Zero; }

    public void Freeze(bool f)
    {
        if (f == Frozen) return;
        Frozen = f;
        if (f) frozenAt = GameClock.Now;
        else
        {
            double shift = GameClock.Now - frozenAt;   // les points ne vieillissent pas pendant l'arrêt
            for (int i = 0; i < pts.Count; i++) pts[i] = new Pt { P = pts[i].P, T = pts[i].T + shift };
        }
    }

    public override void _Process(double delta)
    {
        if (pts.Count==0) return;
        mesh.ClearSurfaces();
        double now = Frozen ? frozenAt : GameClock.Now;
        while (pts.Count > 0 && now - pts[0].T > Lifetime) pts.RemoveAt(0);
        if (pts.Count < 2) return;
        var cam = GetViewport().GetCamera3D();
        Vector3 eye = cam != null ? cam.GlobalPosition : new Vector3(0, 1.7f, 0);

        int n = pts.Count;
        mat.SetShaderParameter("tint", Color);
        mat.SetShaderParameter("heat", Heat);
        mat.SetShaderParameter("curl", Mathf.Abs(Curl));
        mat.SetShaderParameter("passage", Pass);
        mat.SetShaderParameter("family", Family);
        mat.SetShaderParameter("soft", Tuning.C.Feel.ReduceFlashes);
        mat.SetShaderParameter("motion", (float)(now % 10)*Mathf.Tau*2);
        // Un même repère transverse d'un segment au suivant, même si la balle
        // passe près de l'axe optique. Empêche le ruban de se retourner de 180°.
        var lastSide=previousSide;
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = (pts[Mathf.Min(i+1,n-1)].P-pts[Mathf.Max(i-1,0)].P).Normalized();
            if (dir.LengthSquared()<.1f) dir=(pts[i].P-pts[Mathf.Max(0,i-1)].P).Normalized();
            var horiz = dir.Cross(Mathf.Abs(dir.Y)>.96f ? Vector3.Back : Vector3.Up).Normalized();
            var radial = horiz.Cross(dir);
            var s=dir.Cross(eye-pts[i].P);
            if (s.LengthSquared()<.00001f) s=lastSide==Vector3.Zero ? horiz : lastSide;
            s=s.Normalized();
            if (s.Dot(lastSide)<0) s=-s;
            if (i==0) previousSide=s;
            side[i]=lastSide=s;
            float age=(float)(now-pts[i].T);
            k[i]=Mathf.Clamp(1f-age/Lifetime,0f,1f);
            // Un nombre entier de tours par période évite une cassure au
            // passage du modulo, y compris pour la double hélice de Plasma.
            float cadence=Family==2 ? 49f : Family==1 ? 6f : 27f;
            float a=(age*(31f/27f)+(float)(pts[i].T%20)*(Mathf.Tau/20))*cadence*(Curl<0?-1f:1f);
            float radius=.081f+(.054f+Heat*.043f)*Mathf.Sin((1-k[i])*Mathf.Pi);
            if (Family==0 || Family==2) radius*=.9f+.14f*Mathf.Sin(k[i]*15f+a);
            orbit[i]=(horiz*Mathf.Cos(a)+radial*Mathf.Sin(a))*radius;
        }

        // Trois bandes solidaires du trajet réel. Les deux filets de cuivre
        // s'enroulent dans le sens du tir. Un seul envoi, sans particules CPU.
        mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, mat);
        int ribbons=Pass || Tuning.C.Feel.ReduceFlashes ? 1 : (Family>=0 || Heat>0 || Curl!=0 ? 3 : 2);
        for (int r=0;r<ribbons;r++)
        {
            for (int i=0;i<n;i++)
            {
                var point=pts[i].P + (r==0?Vector3.Zero:r==1?orbit[i]:-orbit[i]);
                float span= r==0 ? Width*.5f*(.65f+.35f*k[i]) : (.012f+.007f*Heat)*(.55f+.45f*k[i]);
                if (r>0 && Family==2) span*=1.4f;
                var half=side[i]*span;
                if (r>0 && i>0 && Family==2)
                {
                    // L'axe du filet tourne plus vite que le cœur. Intercaler
                    // une section circulaire sans décaler le trajet de la balle.
                    var mid=(orbit[i]+orbit[i-1]).Normalized()*((orbit[i].Length()+orbit[i-1].Length())*.5f);
                    var center=pts[i].P.Lerp(pts[i-1].P,.5f)+(r==1?mid:-mid);
                    var edge=side[i].Lerp(side[i-1],.5f)*span;
                    float life=(k[i]+k[i-1])*.5f;
                    mesh.SurfaceSetUV(new Vector2(life,4*r-1));
                    mesh.SurfaceAddVertex(center-edge);
                    mesh.SurfaceSetUV(new Vector2(life,4*r+1));
                    mesh.SurfaceAddVertex(center+edge);
                }
                if (r>0 && i==0)
                {
                    mesh.SurfaceAddVertex(lastVertex);
                    mesh.SurfaceSetUV(new Vector2(k[i],4*r-1));
                    mesh.SurfaceAddVertex(point-half);
                }
                mesh.SurfaceSetUV(new Vector2(k[i],4*r-1));
                mesh.SurfaceAddVertex(point-half);
                mesh.SurfaceSetUV(new Vector2(k[i],4*r+1));
                mesh.SurfaceAddVertex(point+half);
                lastVertex=point+half;
            }
        }
        if (Family==1 && ribbons>1)
        {
            // Fronts de compression de Kinetic. Les cercles restent normaux au
            // déplacement réel, même si la balle revient vers la caméra.
            float gap=0;
            int pulses=0;
            for(int i=n-2;i>0 && pulses<6;i--)
            {
                var axis=pts[i+1].P-pts[i].P;
                gap+=axis.Length();
                if (gap<.47f || axis.LengthSquared()<1e-6f) continue;
                gap=0; pulses++;
                var x=orbit[i].Normalized();
                var y=axis.Normalized().Cross(x).Normalized();
                float radius=.108f+.082f*(1-k[i]);
                for(int s=0;s<=14;s++)
                {
                    float a=s*Mathf.Tau/14;
                    var ray=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                    var p=pts[i].P+ray*(radius-.009f);
                    if (s==0)
                    {
                        mesh.SurfaceAddVertex(lastVertex);
                        mesh.SurfaceSetUV(new Vector2(k[i],11));
                        mesh.SurfaceAddVertex(p);
                    }
                    mesh.SurfaceSetUV(new Vector2(k[i],11));
                    mesh.SurfaceAddVertex(p);
                    mesh.SurfaceSetUV(new Vector2(k[i],13));
                    lastVertex=p+ray*.018f;
                    mesh.SurfaceAddVertex(lastVertex);
                }
            }
        }
        mesh.SurfaceEnd();
    }
}
