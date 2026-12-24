using Godot;
using System.IO;
using System.Text;
using System.Globalization;

namespace EvaArene;

// Identifiants sur le réseau. Le serveur ne fournit jamais de chemin de fichier.
internal enum CourtId : byte { Halle, Tribunes, Ecluse, Forges, Quartier }

internal static class Courts
{
    internal const int Count=5;
    internal static readonly string[] Titles={"Halle 10","Les Tribunes","Écluse","Forges",Quartier.MapName};
    internal static readonly string[] Keys={"H","T","E","F","Q"};
    internal static readonly string[] Descriptions={"Plat et ouvert, pour bien débuter","Deux étages : tire depuis le balcon","Canaux et vannes","Atelier de forge","Vise les distributeurs : canettes !"};
    static readonly string[] Files={"halle10","tribune","ecluse","forges","quartier"};
    static readonly Texture2D?[] Plans=new Texture2D?[Count];
    internal static string Title(CourtId id)=>Titles[(int)id];
    internal static string File(CourtId id)=>Files[(int)id];
    internal static string Path(CourtId id)=>"res://maps/"+File(id)+".json";
    internal static CourtId From(Arena arena) => arena.Gallery ? CourtId.Tribunes : arena.Layout.Name switch
    {
        "Écluse"=>CourtId.Ecluse, "Forges"=>CourtId.Forges, Quartier.MapName=>CourtId.Quartier, _=>CourtId.Halle
    };
    internal static CourtId Read(BinaryReader reader)
    {
        int id=reader.ReadByte();
        return id<Count ? (CourtId)id : throw new InvalidDataException("Terrain inconnu");
    }

    // Le dessin utilise les limites et les obstacles du terrain effectivement choisi.
    internal static Texture2D Plan(CourtId id)
    {
        if (Plans[(int)id] is { } cached) return cached;
        var map=MapLayout.Load(Path(id));
        var s=new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='256' height='256' viewBox='-8 -8 16 16'>");
        s.Append("<rect x='-7.5' y='-4' width='15' height='8' rx='.65' fill='#edf2f6' stroke='#6e828c' stroke-width='.24'/>"+
            "<path d='M0 -4V4' stroke='#85959e' stroke-width='.12'/><circle r='1.1' stroke='#85959e' stroke-width='.12' fill='none'/>");
        foreach(var b in map.Blocks)
        {
            var color=b.Height>1.3f?"#3f5965":"#8ca6af";
            s.Append(CultureInfo.InvariantCulture,$"<rect x='{b.Min[0]}' y='{b.Min[1]}' width='{b.SizeXZ.X}' height='{b.SizeXZ.Y}' rx='.09' fill='{color}'/>");
        }
        foreach(var team in map.Starts)
        {
            string color=MapLayout.ParseTeam(team.Team)==Team.Orange?"#e69a45":"#28a6ac";
            foreach(var p in team.Marks)
                s.Append(CultureInfo.InvariantCulture,$"<circle cx='{p[0]}' cy='{p[1]}' r='.33' fill='{color}'/>");
        }
        if(id==CourtId.Tribunes)
            s.Append("<path d='M-5.3 2.8l.66-.72.66.72 M3.98 -2l.66-.72.66.72' fill='none' stroke='#0c7476' stroke-width='.25'/>");
        s.Append("</svg>");
        using var img=new Image();
        img.LoadSvgFromString(s.ToString());
        img.GenerateMipmaps();
        return Plans[(int)id]=ImageTexture.CreateFromImage(img);
    }
}
