using System;
using Godot;

namespace LancerVR;

/// <summary>Sons de prototype fabriqués en code (pas de fichiers audio) : rebond, prise, attrape, souffle, bip.</summary>
public static class Sfx
{
    const int Rate = 22050;
    static readonly Random Rng = new(7);

    public static readonly AudioStreamWav Bounce = Make(0.16f, t =>
        Math.Sin(2 * Math.PI * (95 + 140 * Math.Exp(-t * 40)) * t) * Math.Exp(-t * 26) * 0.9
        + Noise() * Math.Exp(-t * 90) * 0.35);

    public static readonly AudioStreamWav Grab = Make(0.09f, t =>
        Math.Sin(2 * Math.PI * (320 + 500 * t) * t) * Math.Exp(-t * 45) * 0.55
        + Noise() * Math.Exp(-t * 160) * 0.25);

    public static readonly AudioStreamWav Catch = Make(0.2f, t =>
        Noise() * Math.Exp(-t * 55) * 0.8
        + Math.Sin(2 * Math.PI * 140 * t) * Math.Exp(-t * 30) * 0.6);

    public static readonly AudioStreamWav Whoosh = Make(0.28f, t =>
        Noise() * Math.Sin(Math.PI * t / 0.28) * 0.35);

    public static readonly AudioStreamWav Ding = Make(0.5f, t =>
        (Math.Sin(2 * Math.PI * 880 * t) * 0.5 + Math.Sin(2 * Math.PI * 1320 * t) * 0.3) * Math.Exp(-t * 7));

    public static readonly AudioStreamWav Click = Make(0.04f, t =>
        Math.Sin(2 * Math.PI * 1600 * t) * Math.Exp(-t * 120) * 0.5);

    static double Noise() => Rng.NextDouble() * 2 - 1;

    static AudioStreamWav Make(float seconds, Func<double, double> f)
    {
        int n = (int)(seconds * Rate);
        var data = new byte[n * 2];
        double lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            lp += (f(t) - lp) * 0.6; // léger passe-bas : moins agressif
            short s = (short)Math.Clamp(lp * 32767 * 0.9, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(s & 0xff);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xff);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
    }
}
