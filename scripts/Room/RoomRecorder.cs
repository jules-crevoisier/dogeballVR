using Godot;
using System;
using System.Diagnostics;
using Environment = System.Environment;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace EvaArene;

/// <summary>Capture Windows de la seule fenêtre spectateur. Son du jeu uniquement, via le bus principal de Godot.</summary>
internal sealed class RoomRecorder : IDisposable
{
    readonly string? encoder = Environment.GetEnvironmentVariable("DOGEBALL_FFMPEG") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogeVRTools","ffmpeg.exe");
    readonly string folder = Main.Flags.Contains("room-test") ? Path.Combine(Path.GetTempPath(),"Dogeball-Test")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Dogeball");
    Process? process;
    Task? finalizing;
    bool stopped, failed, f8, f9;
    ulong checkSpace;
    const int Packet=2048;
    AudioEffectCapture? mix;
    int bus, rate;
    string take="";
    ulong captureStart;
    internal long? ElapsedMs => process == null ? null : (long)(Time.GetTicksMsec()-captureStart);
    FileStream? audio;
    byte[] bytes=new byte[Packet*2*sizeof(float)];
    Task? pending;

    // Un lecteur de micro Windows ne passe jamais dans cette chaîne.
    // Les deux canaux stéréo LR de Godot sont déjà des flottants entre -1 et 1.
    void Sound(bool finish=false)
    {
        if (mix==null || audio==null || !finish && pending is { IsCompleted:false }) return;
        pending?.GetAwaiter().GetResult();
        int n=mix.GetFramesAvailable();
        if (n<Packet && !finish || n==0) return;
        // Dans une partie lente, rattraper les trames accumulées en une écriture.
        var chunk=mix.GetBuffer(Math.Min(n,finish?n:8192));
        if (chunk.Length==0) return;
        var data=MemoryMarshal.AsBytes(chunk.AsSpan());
        if (bytes.Length<data.Length) Array.Resize(ref bytes,data.Length);
        data.CopyTo(bytes);
        pending=audio.WriteAsync(bytes,0,data.Length);
    }

    void ClearBus()
    {
        if (mix==null) return;
        if(bus>=0 && bus<AudioServer.BusCount)
            for(int i=AudioServer.GetBusEffectCount(bus)-1;i>=0;i--)
                if(AudioServer.GetBusEffect(bus,i)==mix) AudioServer.RemoveBusEffect(bus,i);
        if(Main.Flags.Contains("record-check"))
            GD.Print("[Vidéo] audio ",mix.GetPushedFrames()," échantillons, perdus ",mix.GetDiscardedFrames());
        mix.Dispose();
        mix=null;
    }

    public string Update(bool connected)
    {
        if (!OperatingSystem.IsWindows() || DisplayServer.GetName() == "headless") return "";
        bool toggle = Input.IsKeyPressed(Key.F8);
        if (toggle && !f8) { stopped = !stopped && !failed; failed = false; }
        f8 = toggle;
        bool open = Input.IsKeyPressed(Key.F9);
        if (open && !f9 && Directory.Exists(folder)) OS.ShellOpen(folder);
        f9 = open;
        if (!connected) failed = false;
        if (process != null && process.HasExited)
        {
            GD.PushWarning("[Vidéo] Arrêt de l’encodeur, erreur " + process.ExitCode);
            Stop();
            failed = connected;
        }
        if (!connected || stopped) Stop();
        else if (!failed && finalizing?.IsCompleted != false)
        {
            try
            {
                if (process == null || Time.GetTicksMsec() >= checkSpace)
                {
                    if (string.IsNullOrEmpty(encoder) || !File.Exists(encoder) || !Path.IsPathFullyQualified(folder))
                        throw new IOException("Vérifier FFmpeg et le dossier Vidéos.");
                    Directory.CreateDirectory(folder);
                    if (new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace < 1024L * 1024 * 1024)
                        throw new IOException("Moins de 1 Go disponible.");
                    checkSpace = Time.GetTicksMsec() + 15000;
                    if (process == null) Start(encoder);
                }
                if (process!=null) Sound();
            }
            catch (Exception e)
            {
                failed = true;
                Stop();
                GD.PushWarning("[Vidéo] " + e.Message);
            }
        }
        return failed ? "ERREUR" : process != null ? "REC" : stopped ? "ARRÊT" : finalizing?.IsCompleted == false ? "FIN" : "";
    }

    void Start(string ffmpeg)
    {
        long window = DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (window == 0) throw new IOException("Fenêtre introuvable.");
        bus=AudioServer.GetBusIndex("Master");
        rate=Mathf.RoundToInt(AudioServer.GetMixRate());
        if (bus<0 || rate<=0) throw new IOException("Bus principal introuvable.");
        take = Path.Combine(folder, $"Salle-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}");
        var file=take+"-image.mp4";
        var start = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        };
        // Le handle est celui de Godot. Ne jamais se rabattre sur la capture du bureau.
        string filter = $"gfxcapture=hwnd={window}:capture_cursor=0:max_framerate=30," +
            "hwdownload,format=bgra,scale=1280:720:force_original_aspect_ratio=decrease:force_divisible_by=2," +
            "pad=1280:720:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p";
        if (Main.Flags.Contains("record-check"))
        {
            start.ArgumentList.Add("-progress");
            start.ArgumentList.Add(Path.ChangeExtension(file,".progress"));
        }
        foreach (var arg in new[] { "-hide_banner", "-loglevel", "error", "-n", "-filter_complex", filter,
            "-an", "-r", "30", "-c:v", "libx264", "-threads", "4", "-preset", "veryfast", "-crf", "20",
            "-g", "60", "-movflags", "+frag_keyframe+empty_moov+default_base_moof", file })
            start.ArgumentList.Add(arg);
        process = Process.Start(start) ?? throw new IOException("Impossible de lancer FFmpeg.");
        captureStart=Time.GetTicksMsec();
        mix=new AudioEffectCapture { BufferLength=1.5f };
        AudioServer.AddBusEffect(bus,mix);
        audio = new FileStream(take+".f32le",FileMode.CreateNew,System.IO.FileAccess.Write,FileShare.Read,
            1<<16,FileOptions.Asynchronous|FileOptions.SequentialScan);
        GD.Print("[Vidéo] Début ", Path.GetFileName(file));
    }

    // La fenêtre utilise sa propre horloge de capture. Garder la piste audio
    // séparée évite de bloquer la capture vidéo quand le tube FFmpeg est plein.
    static void FinalizeMovie(string tool,string stem,int hz)
    {
        var video=stem+"-image.mp4";
        var sound=stem+".f32le";
        var output=stem+".mp4";
        if (!File.Exists(video) || !File.Exists(sound)) return;
        if (new FileInfo(sound).Length<8)
        {
            File.Delete(sound);
            File.Move(video,output);
            return;
        }
        var cmd=new ProcessStartInfo(tool) { UseShellExecute=false, CreateNoWindow=true };
        foreach (var arg in new[] {"-hide_banner","-loglevel","error","-nostdin","-n","-i",video,
            "-f","f32le","-ar",hz.ToString(),"-ac","2","-i",sound,"-map","0:v:0","-map","1:a:0",
            "-c:v","copy","-c:a","aac","-b:a","160k","-af","apad","-shortest","-movflags","+faststart",output})
            cmd.ArgumentList.Add(arg);
        using var join=Process.Start(cmd) ?? throw new IOException("Impossible d'ajouter la piste son.");
        join.WaitForExit();
        if (join.ExitCode!=0 || !File.Exists(output) || new FileInfo(output).Length<4096)
            throw new IOException("Remixage impossible, rushes conservés.");
        File.Delete(sound);
        File.Delete(video);
    }

    void Stop()
    {
        if (process is not { } child) return;
        process=null;
        var stem=take;
        var tool=encoder!;
        var hz=rate;
        try { Sound(true); } catch (IOException) { failed=true; }
        ClearBus();
        var last=pending;
        var track=audio;
        pending=null;
        audio=null;
        finalizing = Task.Run(() =>
        {
            using (child)
            {
                try
                {
                    if(!child.HasExited)
                    {
                        child.StandardInput.WriteLine("q");
                        child.StandardInput.Close();
                    }
                    if (!child.WaitForExit(4500)) child.Kill();
                }
                catch (Exception) { if (!child.HasExited) child.Kill(); }
            }
            try
            {
                using(track) last?.GetAwaiter().GetResult();
                if (track!=null) FinalizeMovie(tool,stem,hz);
            }
            catch(Exception e) { GD.PushWarning("[Vidéo] "+e.Message); }
        });
    }

    public void Dispose()
    {
        Stop();
        finalizing?.Wait(14000);
    }
}
