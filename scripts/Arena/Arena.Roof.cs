using Godot;

namespace EvaArene;

public partial class Arena
{
    public bool Rooftop => Layout.Name == "Les Toits de Troyes";

    // Terrain et skyline réunis en un seul maillage opaque, sans textures ni éclairage supplémentaire.
    void BuildRoof()
    {
        var m = new MeshBuilder();
        Color ink = new("172344"), white = new("fff6df"), mint = new("63ffdf"), gold = new("ffca45");
        Color Club(int i) => new(i < 0 ? "ff5421" : "2568ff");
        void Paint(float x,float z,float w,float h,float y,Color c) =>
            m.FlatQuad(new(x-w/2,y,z-h/2),new(x+w/2,y,z-h/2),new(x+w/2,y,z+h/2),new(x-w/2,y,z+h/2),c);
        void Type(string text,Vector3 pos,float yaw,float size,Color c)
        {
            AddChild(new Label3D { Text=text, Position=pos, Rotation=new(0,yaw,0), FontSize=96,
                PixelSize=size/96, OutlineSize=0, Modulate=c, DoubleSided=false });
        }
        m.Box(new Vector3(0,-.55f,0),new(15.3f,1.08f,8.3f),ink);
        for(int k=-14;k<14;k++)
            Paint((k+.5f)*.5f,0,.5f,7,0,new Color(k%2==0?"208793":"218d97"));
        Paint(0,0,.06f,7,.002f,white);
        m.Ring(Vector3.Zero,0,1.47f,.004f,new("14617a"),72);
        m.Ring(Vector3.Zero,1.41f,1.47f,.006f,white,72);
        m.Ring(Vector3.Zero,.71f,.74f,.006f,mint,48);
        m.Ring(Vector3.Zero,0,.46f,.006f,ink,48);
        m.Ring(Vector3.Zero,.35f,.4f,.008f,gold,48);
        foreach(int i in new[]{-1,1})
        {
            var c=Club(i);
            Paint(i*6.28f,0,1.44f,7,.003f,c);
            Paint(i*5.56f,0,.07f,7,.005f,white);
            Paint(i*6.98f,0,.05f,7,.005f,white);
            Paint(0,i*3.48f,14,.05f,.007f,white);
            for(int j=-17;j<=17;j++)
                Paint(j*.4f,i*3.66f,.22f,.055f,.003f,gold);
            for(int j=-7;j<=7;j++)
                Paint(i*1.93f,j*.45f,.045f,.22f,.003f,mint);
            for(int j=0;j<3;j++)
            foreach(int side in new[]{-1,1})
            {
                float x=i*(4.5f+j*.29f);
                m.FlatQuad(new(x,.005f,0),new(x+i*.17f,.005f,0),new(x+i*.43f,.005f,side*.54f),
                    new(x+i*.26f,.005f,side*.54f),j==0?white:c);
            }
            foreach(int side in new[]{-1,1})
            {
                Vector3 p=new(i*5.9f,0,side*2.2f);
                m.Ring(p,0,.58f,.008f,ink,44);
                m.Ring(p,.49f,.55f,.01f,white,44);
                m.Ring(p,.2f,.25f,.01f,c);
            }
            // Rambardes et bandeau publicitaire. Les limites de jeu restent à 50 cm du bord réel.
            for(int a=0;a<2;a++)
            {
                float w=a==0?14.68f:8;
                Vector3 F(float x,float y,float inset) => a==0 ? new(x,y,i*(3.92f-inset)) : new(i*(7.42f-inset),y,x);
                void Bar(float x,float y,float l,float h,float d,Color col,float inset=0) =>
                    m.Box(F(x,y,inset),a==0?new(l,h,d):new(d,h,l),col);
                Bar(0,.5f,w,1,.16f,ink);
                Bar(0,.93f,w,.06f,.18f,a==0?mint:c);
                Bar(0,.11f,w,.035f,.18f,white);
                for(int l=-3;l<=3;l++)
                    Bar(l*w/7,.5f,.045f,.68f,.19f,new("415579"));
                float yaw=a==0?(i<0?0:Mathf.Pi):-i*Mathf.Pi/2;
                Type(a==0?"T R O Y E S    /    10":i<0?"O R A N G E":"B L E U",F(0,.5f,.105f),yaw,.29f,white);
                foreach(int s in new[]{-1,1})
                for(int j=0;j<6;j++)
                    Bar(s*(w*.42f-j*.2f),.5f,.124f,.58f-j*.08f,.18f,a==0?Club(s):c);
            }
            Vector3 pad=new(i*4.2f,0,-i*2.5f);
            m.Cylinder(pad,.25f,0,1.04f,ink,c);
            m.Cylinder(pad,.29f,.92f,.08f,mint,mint);
            m.Ring(pad,.3f,.44f,.012f,white);
        }
        foreach(var b in solids)
        {
            var q=(b.Min+b.Max)/2;
            var p=new Vector3(q.X,0,q.Y);
            var team=Club(Mathf.Sign(q.X));
            Paint(q.X,q.Y,1.14f,1.28f,.01f,new("155469"));
            // Pare-chocs à huit pans, biseau supérieur et bandes de signalisation.
            Vector3 Corner(int n,float h,float scale)
            {
                int s=(n/2)%4;
                float x=s==0||s==3?1:-1,z=s<2?1:-1;
                float cut=(n+s)%2==1?.14f:0;
                return p+new Vector3(x*(.45f-cut)*scale,h,z*(.4f+cut)*scale);
            }
            void Band(float y,float t,float r,float u,Color col)
            {
                for(int j=0;j<8;j++)
                {
                    var v=Corner(j,y,r);var w=Corner(j+1,y,r);
                    m.Quad3(v,w,Corner(j+1,t,u),Corner(j,t,u),col,Vector3.Up.Cross(w-v).Normalized());
                }
            }
            float h=b.Height;
            Band(0,.17f,1,1,ink); Band(.17f,.23f,1,1,mint);
            Band(.23f,h-.2f,1,1,team); Band(h-.2f,h-.14f,1,1,white);
            Band(h-.14f,h,1,.82f,ink);
            for(int j=0;j<8;j++)
                m.Tri3(p+Vector3.Up*h,Corner(j,h,.82f),Corner(j+1,h,.82f),ink,Vector3.Up);
            m.Ring(p,.14f,.19f,h+.003f,team);
        }
        m.Box(new Vector3(0,-5.27f,0),new(60,1,60),new("344372"));
        m.Box(new Vector3(0,-2.77f,0),new(14,4,7),ink);
        Skyline(m,ink,white,gold);
        AddChild(new MeshInstance3D { Name="Toits", Mesh=m.Build(), MaterialOverride=MeshBuilder.VertexColorMaterial(),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
    }

    static void Skyline(MeshBuilder m,Color ink,Color white,Color gold)
    {
        var rng=new RandomNumberGenerator { Seed=1030 };
        string[] palette={"f8c575","ff8962","87d3c9","ffe2aa","e98889","a6bfe6"};
        for(int side=0;side<4;side++)
        {
            var rot=new Basis(Vector3.Up,side*Mathf.Pi/2);
            for(int k=-6;k<=6;k++)
            {
                float x=k*3.65f, z=-21+rng.RandfRange(-3,3), y=rng.RandfRange(1,6);
                void Box(float dx,float dy,float dz,float w,float h,float d,Color col) =>
                    m.Box(new Transform3D(rot,rot*new Vector3(x+dx,y+dy,z+dz)),new(w,h,d),col);
                var wall=new Color(palette[rng.RandiRange(0,5)]);
                var roof=new Color(k%3==0?"b74b43":"38466c");
                Box(0,-6,0,3.55f,12,4,wall);
                m.Gable(rot*new Vector3(x,y,z),4.4f,3.75f,2.4f,side%2==1,roof,wall);
                Box(.94f,1.4f,-.5f,.42f,2.5f,.5f,wall);
                Box(.94f,2.65f,-.5f,.52f,.18f,.6f,ink);
                for(int j=-1;j<2;j++)
                {
                    Box(j*1.52f,-2.8f,2,.13f,5.6f,.13f,roof);
                    Box(j*.61f,.54f,2.21f,.1f,j==0?2.45f:1.55f,.08f,roof);
                }
                for(int floor=0;floor<3;floor++)
                {
                    Box(0,-floor*2,2.12f,3.6f,.18f,.24f,roof);
                    foreach(int s in new[]{-1,1})
                    {
                        Box(.76f*s,-floor*2-1,2.06f,.77f,1.13f,.1f,ink);
                        Box(.76f*s,-floor*2-1,2.14f,.07f,1.14f,.07f,white);
                        Box(.76f*s,-floor*2-1.6f,2.1f,1,.14f,.38f,white);
                    }
                }
                float skyline = rng.RandfRange(2,8);
                Box(0,-6,-25,4,skyline+8,6,new("a9c5e1"));
                Box(0,-1+skyline/2,-25,2.4f,2,4,new("829aca"));
            }
            if (side%2==1)
            {
                var tower = rot*new Vector3(6,0,-27);
                m.Box(tower,new(4.3f,19,4.3f),new("ffbc7d"));
                m.Box(tower+Vector3.Up*9.5f,new(4.7f,.36f,4.7f),ink);
                m.Box(tower+Vector3.Up*6.1f,new(4.5f,.22f,4.5f),ink);
                m.Cylinder(tower,2.35f,9.7f,.44f,gold,gold,8);
                for(int l=0;l<8;l++)
                {
                    Vector3 Tip(int n)=>tower+Vector3.Up*10.14f+Vector3.Right.Rotated(Vector3.Up,n*Mathf.Pi/4)*2.5f;
                    m.Tri3(Tip(l),Tip(l+1),tower+Vector3.Up*16,ink,(Tip(l)-tower).Normalized());
                }
                m.Cylinder(tower,.13f,15.5f,1.2f,gold,gold,8);
                m.Box(tower+Vector3.Up*16.7f,new(.5f,.5f,.5f),gold);
                var center=tower+rot*new Vector3(0,7.84f,2.2f);
                for(int l=0;l<24;l++)
                {
                    Vector3 Dial(int n)=>center+rot*Vector3.Right.Rotated(Vector3.Back,n*Mathf.Tau/24)*1.32f;
                    m.Tri3(center,Dial(l),Dial(l+1),white,rot*Vector3.Back);
                }
                m.Box(new Transform3D(rot,center+rot*new Vector3(0,.42f,.04f)),new(.15f,.95f,.06f),ink);
                m.Box(new Transform3D(rot*new Basis(Vector3.Back,-.6f),center+rot*new Vector3(.3f,-.2f,.05f)),new(.85f,.16f,.06f),ink);
            }
            void Stand(float z,float y,float width,float height,float depth,Color c) =>
                m.Box(new Transform3D(rot,rot*new Vector3(0,y,-z)),new(width,height,depth),c);
            float start=side%2==0?5.4f:8.9f;
            for(int row=0;row<5;row++)
            {
                float depth=start+row*.67f, h=-1.42f+.42f*row;
                Stand(depth,h-2,19,4,.68f,ink);
                Stand(depth,h,19,.07f,.68f,row%2==0?gold:white);
                for(int seat=-16;seat<=16;seat++)
                {
                    if(seat%6==0)continue;
                    var c=new Color(seat<0?"f54b25":"2076ed").Lerp(white,rng.RandfRange(0,.35f));
                    m.Box(new Transform3D(rot,rot*new Vector3(seat*.56f,h+.24f,-depth)),new(.49f,.49f,.35f),c);
                }
            }
            for(int k=-5;k<=5;k++)
            {
                var p=rot*new Vector3(k*2.83f,0,-13-rng.RandfRange(0,2));
                float h=rng.RandfRange(-.4f,1.3f);
                m.Cylinder(p,.29f,-5,h+5,ink,ink,7);
                for(int j=0;j<3;j++)
                {
                    var q=p+new Vector3(j*.87f-.8f,h+(j==1?.76f:0),j*.42f);
                    for(int t=0;t<8;t++)
                    {
                        Vector3 Point(int r,float a)=>q+new Vector3(Mathf.Cos(r*.7854f)*Mathf.Cos(a),Mathf.Sin(a),Mathf.Sin(r*.7854f)*Mathf.Cos(a))*1.41f;
                        for(int l=-2;l<2;l++)
                        {
                            float a=l*.7854f,b=a+.7854f;
                            var v=Point(t,a);
                            m.Quad3(v,Point(t+1,a),Point(t+1,b),Point(t,b),new Color(l<0?"148776":j==1?"89cf4b":"47b95e"),(v-q).Normalized());
                        }
                    }
                }
            }
            for(int k=-12;k<12;k++)
            {
                Vector3 Flag(float t)=>rot*new Vector3(t,4.4f+t*t*.015f,-10);
                m.Tri3(Flag(k),Flag(k+.88f),Flag(k+.44f)-Vector3.Up*.63f,k%3==0?gold:k%2==0?white:new("ff5321"),rot*Vector3.Back);
                m.Box(new Transform3D(rot,Flag(k+.5f)),new(1.05f,.045f,.045f),ink);
            }
            foreach(int dir in new[]{-1,1})
            {
                var p=rot*new Vector3(dir*12,0,-10);
                m.Cylinder(p,.09f,-6,13,ink,ink);
                m.Box(new Transform3D(rot,p+Vector3.Up*7),new(2.8f,1.2f,.3f),ink);
                for(int j=-2;j<=2;j++)
                for(int l=0;l<=1;l++)
                    m.Box(new Transform3D(rot,p+rot*new Vector3(.52f*j,6.74f+l*.52f,.17f)),new(.42f,.42f,.1f),white);
            }
        }
    }
}
