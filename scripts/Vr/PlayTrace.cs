using Godot;
using System;
using System.Globalization;
using System.Text;

namespace EvaArene;

/// <summary>Trace locale automatique sur Quest, facultative sur les rigs simulés. Positions dans le jeu, sans coordonnées de pièce ni flux audio/vidéo.</summary>
public partial class PlayTrace : Node
{
    public VrRig Rig = null!;
    public Player? Human;
    // Le choix B survit au retour au lobby, mais pas à la fermeture de l'application.
    static bool optedOut;
    static PlayTrace? current;
    internal static void Intent(Player p, string cause)
    {
        if (current != null && current.Human == p && current.Recording)
            current.Sample("tir_demande:" + cause);
    }
    public bool AutoStart;
    public const int Segments = 12;
    internal const ulong SegmentBytes = 4 * 1024 * 1024;
    internal ulong SegmentMs = 300000;
    bool background, unfocused, wasPaused;
    FileAccess? file;
    Label3D badge = null!;
    bool previous;
    ulong started, nextSample, nextFlush, clearAt;
    readonly StringBuilder row = new(512);
    string lastButtons = "";
    readonly string?[] pendingRelease=new string?[2];
    ulong detailUntil;
    public bool Recording => file != null;
    const string Header = "ms,event,mode,phase,lesson,fps,position,hands,trackedL,trackedR,buttons,gripL,gripR,triggerL,triggerR,head,look,left,right,velocityL,velocityR,ball,heldHand,armed,tier,target,blocked,guard,active,balls,charge,absent,running,room,tick,rotationH,rotationL,rotationR,pivot,level,gate,driver,focus,court,renderCpuMs,renderGpuMs,draws,primitives,meshLod,standingHeight,heightOffset";

    public override void _Ready()
    {
        current = this;
        ProcessMode = ProcessModeEnum.Always;
        badge = ArenaUi.Text(Rig.Camera, "", new(-.59f, .49f, -1.32f), .04f, new Color("ffa979"), false, 114);
        badge.OutlineSize = 14;
        badge.OutlineModulate = ArenaUi.Ink;
        badge.OutlineRenderPriority = 113;
        badge.Visible = false;
        foreach (var hand in Rig.Hands) hand.Released += Release;
        GameEvents.BallPicked += Pick;
        if (AutoStart && !optedOut && !background && !unfocused) Start();
        GameEvents.BallThrown += Throw;
        GameEvents.Hit += Hit;
        GameEvents.Parried += Parry;
        GameEvents.Caught += Catch;
        GameEvents.Disarmed += Miss;
    }

    void Release(HandSide side, Vector3 velocity, Vector3 spin)
    {
        // VrHand émet au milieu du pas, avant de placer les deux mains.
        // Assembler la ligne une fois la pose et les deux boutons à jour.
        if (Recording) pendingRelease[(int)side]=$"release:{side}:{V(velocity)}";
    }
    internal static void AfterPose(Player p)
    {
        if (current is not { Recording:true } tr || tr.Human!=p) return;
        for(int i=0;i<2;i++)
        {
            if (tr.pendingRelease[i] is not { } kind) continue;
            tr.pendingRelease[i]=null;
            tr.detailUntil=Time.GetTicksMsec()+240;
            tr.Sample(kind);
        }
    }
    void Pick(Ball ball, Player by) { if (by == Human) Sample("pickup"); }
    void Throw(Ball ball, Player by, Player? target, int tier, bool pass, bool counter)
        => Sample($"throw:{by.Id}:{target?.Id}:{tier}:{(pass ? "pass" : counter ? "counter" : ball.IsLob ? "lob" : "shot")}:{V(ball.Velocity)}:arc={ball.Bend.ToString("F3",CultureInfo.InvariantCulture)}");
    void Hit(Player victim, Player? by, Ball b, Vector3 pos) => Sample($"hit:{victim.Id}:{by?.Id}");
    void Parry(Player p, Ball b) => Sample($"parry:{p.Id}");
    void Catch(Player p, Player? by, Ball b, bool perfect, bool pass) => Sample(pass ? $"receive:{p.Id}:{by?.Id}" : $"catch:{p.Id}:{by?.Id}:{perfect}");
    void Miss(Player p) { if (p == Human) Sample("miss"); }

    public override void _ExitTree()
    {
        if (current == this) current = null;
        foreach (var hand in Rig.Hands)
            if (IsInstanceValid(hand)) hand.Released -= Release;
        GameEvents.BallPicked -= Pick;
        GameEvents.BallThrown -= Throw;
        GameEvents.Hit -= Hit;
        GameEvents.Parried -= Parry;
        GameEvents.Caught -= Catch;
        GameEvents.Disarmed -= Miss;
        Stop();
        if (IsInstanceValid(badge)) badge.QueueFree();
    }
    public override void _Notification(int what)
    {
        switch ((long)what)
        {
            case NotificationApplicationPaused: background = true; break;
            case NotificationApplicationResumed: background = false; break;
            case NotificationApplicationFocusOut: unfocused = true; break;
            case NotificationApplicationFocusIn: unfocused = false; break;
            default: return;
        }
        if (!IsNodeReady()) return;
        if (background || unfocused) Stop();
        else if (AutoStart && !optedOut && !background && !unfocused) Start();
    }

    // Les captures manuelles antérieures sont conservées. Seuls nos segments automatiques tournent.
    internal static string[] Expired(string[] names)
    {
        var segments = Array.FindAll(names, n => n.StartsWith("trace-auto-", StringComparison.Ordinal) &&
            n.EndsWith(".csv", StringComparison.Ordinal) && n.Length == 34 &&
            DateTime.TryParseExact(n[11..^4], "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        Array.Sort(segments, StringComparer.Ordinal);
        return segments[..Math.Max(0, segments.Length - Segments)];
    }

    void Trim()
    {
        using var dir = DirAccess.Open("user://");
        if (dir == null) return;
        foreach (var name in Expired(dir.GetFiles())) dir.Remove(name);
    }

    internal string TracePath { get; private set; } = "";
    public void Start()
    {
        if (Recording) return;
        var path = (AutoStart ? "user://trace-auto-" : "user://trace-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".csv";
        TracePath = path;
        file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        badge.Visible = true;
        if (file == null) { badge.Text = "Trace impossible"; clearAt = Time.GetTicksMsec()+3000; return; }
        file.StoreLine(Header);
        if (AutoStart && !Rig.Simulated) Trim();
        started = nextSample = nextFlush = Time.GetTicksMsec();
        previous = Rig.Controllers[1].IsButtonPressed("by_button");
        wasPaused = GetTree().Paused;
        badge.Text = "● REC";
        Sample("start");
    }

    public void Stop()
    {
        if (file == null) return;
        pendingRelease[0]=pendingRelease[1]=null;
        file.Flush();
        file.Dispose();
        file = null;
        if (IsInstanceValid(badge)) { badge.Text = "Trace terminée"; clearAt = Time.GetTicksMsec()+2000; }
    }

    string Buttons() => (Rig.Controllers[0].IsButtonPressed("ax_button") ? "X" : "") +
        (Rig.Controllers[0].IsButtonPressed("by_button") ? "Y" : "") +
        (Rig.Controllers[1].IsButtonPressed("ax_button") ? "A" : "") +
        (Rig.Controllers[1].IsButtonPressed("by_button") ? "B" : "") +
        (Rig.Hands[0].GripValue>=Tuning.C.Vr.GrabOn ? "L" : "") +
        (Rig.Hands[1].GripValue>=Tuning.C.Vr.GrabOn ? "R" : "") +
        (Rig.Hands[0].Closed ? "l" : "") + (Rig.Hands[1].Closed ? "r" : "");

    public override void _PhysicsProcess(double delta)
    {
        ulong now = Time.GetTicksMsec();
        var right = Rig.Controllers[1];
        if (background || unfocused) return;
        bool pressed = right.IsButtonPressed("by_button");
        // Les options de la trace ne s'activent qu'à l'accueil et en pause.
        if (pressed && !previous && right.GetHasTrackingData() &&
            (GetTree().Paused || ShowcaseDirector.Instance?.Menu!=null))
        {
            if (AutoStart) optedOut = Recording;
            if (Recording) Stop(); else Start();
            Haptics.Sink?.Invoke(1,.32f,.08f);
        }
        previous = pressed;
        if (file == null) { if (now >= clearAt) badge.Visible = false; return; }
        if (now - started >= SegmentMs || file.GetPosition() >= SegmentBytes)
        {
            Stop();
            Start();
            if (file == null) return;
        }
        if (wasPaused != GetTree().Paused)
        {
            wasPaused = GetTree().Paused;
            Sample(wasPaused ? "pause" : "resume");
        }
        if (wasPaused) return;
        string buttons = Buttons();
        // Conserver chaque pose utile entre l'armé et la fin du geste.
        // Le reste de la séance garde la cadence réduite et la même limite disque.
        float speed=Mathf.Max(Rig.Hands[0].HandVelocity.LengthSquared(),Rig.Hands[1].HandVelocity.LengthSquared());
        if (Human?.HeldBall!=null || Human?.GuardOpen==true || speed>2.25f) detailUntil=now+180;
        if (buttons != lastButtons || now >= nextSample || now < detailUntil)
        {
            Sample(buttons != lastButtons ? "input" : "pose");
            lastButtons = buttons;
            nextSample = now + 40;
        }
        if (now >= nextFlush)
        {
            file.Flush();
            if (file.GetError() != Error.Ok) { Stop(); badge.Text = "Erreur trace"; }
            nextFlush = now + 1000;
        }
    }

    void VectorField(Vector3 v) => row.Append(CultureInfo.InvariantCulture, $"{v.X:F3} {v.Y:F3} {v.Z:F3},");
    static string V(Vector3 v) => FormattableString.Invariant($"{v.X:F3} {v.Y:F3} {v.Z:F3}");
    void Orientation(Basis b)
    {
        var q=b.IsFinite() && b.Determinant()>.001f ? b.Orthonormalized().GetRotationQuaternion() : Quaternion.Identity;
        row.Append(CultureInfo.InvariantCulture, $",{q.X:F4} {q.Y:F4} {q.Z:F4} {q.W:F4}");
    }
    void Sample(string kind)
    {
        if (file == null) return;
        var p = Human;
        var show = ShowcaseDirector.Instance;
        var l = Rig.Hands[0]; var r = Rig.Hands[1];
        row.Clear();
        bool observer=p==null;
        var head=observer ? Rig.Camera.GlobalTransform : p!.Head;
        string mode=observer ? "spectateur" : p!.Compact ? Rig.TestHeightOffset>0 ? "2m-assis" : "2m" : p.Arcade ? "salon" : "eva";
        string role=observer ? "public" : Rig.Simulated ? "simulation" : "joueur";
        string state=show?.Menu!=null ? "Lobby" : MatchDirector.Current?.Phase.ToString() ?? "";
        if(observer && kind!="pose" && kind!="input" && kind!="start" && kind!="pause" && kind!="resume")
            kind="demo:"+kind;
        row.Append(CultureInfo.InvariantCulture, $"{Time.GetTicksMsec()-started},{kind},{mode},{state},{show?.Tuto?.Step ?? -1},{Engine.GetFramesPerSecond():F0},{p?.Position},{p?.HandsState},{l.Tracked},{r.Tracked},{Buttons()},{l.GripValue:F2},{r.GripValue:F2},{l.TriggerValue:F2},{r.TriggerValue:F2},");
        VectorField(head.Origin); VectorField(-head.Basis.Z);
        VectorField(p?.HandPos(HandSide.Left) ?? l.HoldPoint);
        VectorField(p?.HandPos(HandSide.Right) ?? r.HoldPoint);
        VectorField(l.HandVelocity); VectorField(r.HandVelocity);
        row.Append(CultureInfo.InvariantCulture, $"{p?.HeldBall?.GetInstanceId()},{p?.HeldHand},{p?.Armed},{p?.ChargeTier},{p?.LockTarget?.Id},{p?.LockBlocked},{p?.GuardOpen},{p?.HandsActive},");
        foreach (var b in Ball.All)
        {
            var v = b.GlobalPosition;
            row.Append(CultureInfo.InvariantCulture, $"{b.GetInstanceId()}:{b.State}:{v.X:F3} {v.Y:F3} {v.Z:F3}:{b.Holder?.Id}:{b.Target?.Id}|");
        }
        bool absent=p!=null && MatchDirector.Current?.IsAbsent(p)==true;
        row.Append(CultureInfo.InvariantCulture, $",{p?.Charge01:F2},{absent},{p?.RunningCut},{RoomClient.Current!=null},{Engine.GetPhysicsFrames()}");
        Orientation(head.Basis);
        Orientation(p?.Hands[0].Basis ?? l.GlobalBasis);
        Orientation(p?.Hands[1].Basis ?? r.GlobalBasis);
        string court=Arena.Current is { } arena ? Courts.From(arena) switch {
            CourtId.Tribunes=>"tribunes", CourtId.Ecluse=>"ecluse", CourtId.Forges=>"forges", CourtId.Quartier=>"quartier", _=>"halle"
        } : "halle";
        row.Append(CultureInfo.InvariantCulture, $",{p?.Turn.Amount:F3},{p?.Level},{p?.GateCharge:F2},{role},{XrBoot.Focused},{court}");
        if (QuestFrameBudget.Current is { } perf)
            row.Append(CultureInfo.InvariantCulture, $",{perf.CpuMs:F2},{perf.GpuMs:F2},{perf.Draws},{perf.Primitives},{perf.Detail:F2}");
        else row.Append(",,,,,");
        if (p!=null) row.Append(CultureInfo.InvariantCulture, $",{p.StandingHeight:F3},{Rig.TestHeightOffset:F3}");
        else row.Append(",,");
        file.StoreLine(row.ToString());
    }
}
