using Godot;
using System;
using System.Diagnostics;
using Environment = System.Environment;
using System.IO;
using System.Threading.Tasks;

namespace EvaArene;

/// <summary>Capture Windows de la seule fenêtre spectateur. Aucune source audio.</summary>
internal sealed class RoomRecorder : IDisposable
{
    readonly string? encoder = Environment.GetEnvironmentVariable("DOGEBALL_FFMPEG");
    readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Dogeball");
    Process? process;
    Task? finalizing;
    bool stopped, failed, f8, f9;
    ulong checkSpace;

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
            process.Dispose();
            process = null;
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
        var file = Path.Combine(folder, $"Salle-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.mp4");
        var start = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        };
        // Le handle est celui de Godot. Ne jamais se rabattre sur la capture du bureau.
        string filter = $"gfxcapture=hwnd={window}:capture_cursor=0:max_framerate=30," +
            "hwdownload,format=bgra,scale=1280:720:force_original_aspect_ratio=decrease:force_divisible_by=2," +
            "pad=1280:720:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p";
        foreach (var arg in new[] { "-hide_banner", "-loglevel", "error", "-n", "-filter_complex", filter,
            "-an", "-r", "30", "-c:v", "libx264", "-threads", "4", "-preset", "veryfast", "-crf", "20",
            "-g", "60", "-movflags", "+frag_keyframe+empty_moov+default_base_moof", file })
            start.ArgumentList.Add(arg);
        process = Process.Start(start) ?? throw new IOException("Impossible de lancer FFmpeg.");
        GD.Print("[Vidéo] Début ", Path.GetFileName(file));
    }

    void Stop()
    {
        if (process is not { } child) return;
        process = null;
        finalizing = Task.Run(() =>
        {
            using (child)
            {
                try
                {
                    child.StandardInput.WriteLine("q");
                    child.StandardInput.Close();
                    if (!child.WaitForExit(4500)) child.Kill();
                }
                catch (Exception) { if (!child.HasExited) child.Kill(); }
            }
        });
    }

    public void Dispose()
    {
        Stop();
        finalizing?.Wait(5000);
    }
}
