using Godot;
using System.Text.Json;

namespace EvaArene;

/// <summary>Rotations locales de l'Intercepteur exportées par paumes_vr.py.</summary>
internal sealed class InterceptorHands
{
    const string FileName = "res://assets/studio/Paumes.json";
    static readonly string[] Digits = { "index","middle","ring","pinky","thumb" };
    readonly Skeleton3D rig;
    readonly int[] ids = new int[30];
    readonly Quaternion[] open = new Quaternion[30], fist = new Quaternion[30], grip = new Quaternion[30];
    readonly float radius;
    readonly Vector4[] previous=new Vector4[2];
    readonly bool[] posed=new bool[2];

    public InterceptorHands(Skeleton3D rig, int onlySide = -1)
    {
        this.rig = rig;
        using var file = FileAccess.Open(FileName, FileAccess.ModeFlags.Read);
        if (file == null) throw new System.IO.IOException(FileName);
        using var doc = JsonDocument.Parse(file.GetAsText());
        var table = doc.RootElement.GetProperty("poses");
        radius = doc.RootElement.GetProperty("radius_m").GetSingle();
        Quaternion Read(string pose, string bone)
        {
            var a = table.GetProperty(pose).GetProperty(bone);
            return new Quaternion(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle(), a[3].GetSingle()).Normalized();
        }
        for (int j=0;j<ids.Length;j++)
        {
            if (onlySide >= 0 && j / 15 != onlySide) continue;
            string key = Digits[(j%15)/3] + "_0" + (1+j%3) + (j<15 ? "_l":"_r");
            ids[j] = rig.FindBone(key);
            if (ids[j] < 0) throw new System.IO.InvalidDataException(key);
            open[j] = Read("repos",key);
            fist[j] = Read("poing",key);
            grip[j] = Read("tenue",key);
        }
    }

    public void Apply(int side, float held, float curl, float trigger)
    {
        // La prise de référence est calculée sur la balle de studio.
        float extra = Mathf.Clamp((radius-Tuning.C.Throw.BallRadius)*3f,0f,.16f);
        // Les doigts au repos ne changent pas avec la rotation du poignet.
        // Éviter les 15 réécritures et les recalculs du squelette associé.
        Vector4 pose=new(held,curl,trigger,extra);
        if (posed[side] && previous[side].IsEqualApprox(pose)) return;
        posed[side]=true;
        previous[side]=pose;
        for (int j=0;j<15;j++)
        {
            int k = j + side*15;
            float pressure = j < 3 ? trigger : j >= 12 ? .6f*curl+.4f*trigger : curl;
            var free = open[k].Slerp(fist[k],Mathf.Clamp(pressure,0,1));
            rig.SetBonePoseRotation(ids[k],free.Slerp(grip[k].Slerp(fist[k],extra),held).Normalized());
        }
    }
}
