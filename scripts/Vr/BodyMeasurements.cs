using Godot;
using System.IO;

namespace EvaArene;

/// <summary>Hauteur des yeux debout, évaluée en mètres dans l'espace physique.
/// Une flexion, un étage virtuel ou une seule mesure aberrante ne change pas la taille.</summary>
internal sealed class EyeHeight
{
    internal const float Min=1.23f, Max=2.11f;
    float sample, stable;
    internal float Value { get; private set; }=1.70f;
    internal bool Calibrated { get; private set; }

    internal void Update(float y, float dt)
    {
        if (!float.IsFinite(y) || y<Min || y>Max)
        {
            stable=0;
            return;
        }
        if (stable==0 || Mathf.Abs(y-sample)>.043f) { sample=y; stable=0; }
        else sample=Mathf.Lerp(sample,y,.09f);
        stable+=Mathf.Clamp(dt,0,.0334f);
        // Une mesure plus haute et durable peut corriger un départ penché.
        // On ne rapetisse jamais le personnage au milieu d'une partie.
        if (stable<(Calibrated?1.09f:.42f) || Calibrated && sample<Value+.057f) return;
        Value=Mathf.Snapped(sample,.005f);
        Calibrated=true;
    }
}

/// <summary>Complément aux trois transformations. Une mesure de taille et les
/// quatre pressions analogiques. La décision de tir reste séparée.</summary>
internal readonly record struct BodyMeasurements(byte Height,byte Left,byte Right,byte IndexLeft,byte IndexRight)
{
    internal static byte Pressure(float v)=>(byte)Mathf.RoundToInt(Mathf.Clamp(v,0,1)*255);
    internal static BodyMeasurements Capture(Player p)=>new(
        (byte)Mathf.RoundToInt((Mathf.Clamp(p.StandingHeight,EyeHeight.Min,EyeHeight.Max)-1)*200),
        Pressure(p.GripPressure[0]),Pressure(p.GripPressure[1]),
        Pressure(p.IndexPressure[0]),Pressure(p.IndexPressure[1]));

    internal float Eyes => Mathf.Clamp(1+Height*.005f,EyeHeight.Min,EyeHeight.Max);
    internal void Apply(Player p)
    {
        p.StandingHeight=Eyes;
        p.GripPressure[0]=Left/255f; p.GripPressure[1]=Right/255f;
        p.IndexPressure[0]=IndexLeft/255f; p.IndexPressure[1]=IndexRight/255f;
    }

    internal void Write(BinaryWriter w)
    {
        w.Write(Height); w.Write(Left); w.Write(Right); w.Write(IndexLeft); w.Write(IndexRight);
    }
    internal static BodyMeasurements Read(BinaryReader r)=>
        new(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());
}
