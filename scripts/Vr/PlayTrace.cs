using Godot;
using System;
using System.Globalization;
using System.Text;

namespace EvaArene;

/// <summary>Trace privée sur demande. Positions dans le jeu, sans coordonnées de pièce ni flux audio/vidéo.</summary>
public partial class PlayTrace : Node
{
    public VrRig Rig = null!;
    public Player Human = null!;
    FileAccess? file;
    Label3D badge = null!;
    bool previous;
    ulong started, nextSample, nextFlush, clearAt;
    readonly StringBuilder row = new(512);
    string lastButtons = "";
    public bool Recording => file != null;
    const string Header = "ms,event,mode,phase,lesson,fps,position,hands,trackedL,trackedR,buttons,gripL,gripR,triggerL,triggerR,head,look,left,right,velocityL,velocityR,ball,heldHand,armed,tier,target,blocked,guard,active,balls";

    public override void _Ready()
    {
        badge = new Label3D { Text = "", Position = new(-.31f,-.27f,-.9f), FontSize = 34, PixelSize = .00086f,
            NoDepthTest = true, OutlineSize = 8, Visible = false, Modulate = new Color("ff9955") };
        Rig.Camera.AddChild(badge);
        GameEvents.BallThrown += Throw;
        GameEvents.Hit += Hit;
        GameEvents.Parried += Parry;
        GameEvents.Caught += Catch;
        GameEvents.Disarmed += Miss;
    }

    void Throw(Ball ball, Player by, Player? target, int tier, bool pass, bool counter)
        => Sample($"throw:{by.Id}:{target?.Id}:{tier}:{(pass ? "pass" : counter ? "counter" : "shot")}:{V(ball.Velocity)}");
    void Hit(Player victim, Player? by, Ball b, Vector3 pos) => Sample($"hit:{victim.Id}:{by?.Id}");
    void Parry(Player p, Ball b) => Sample($"parry:{p.Id}");
    void Catch(Player p, Player? by, Ball b, bool perfect, bool pass) => Sample(pass ? $"receive:{p.Id}:{by?.Id}" : $"catch:{p.Id}:{by?.Id}:{perfect}");
    void Miss(Player p) { if (p == Human) Sample("miss"); }

    public override void _ExitTree()
    {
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
        if (what == NotificationApplicationPaused || what == NotificationApplicationFocusOut) Stop();
    }

    internal string TracePath { get; private set; } = "";
    public void Start()
    {
        if (Recording) return;
        var path = "user://trace-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".csv";
        TracePath = path;
        file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        badge.Visible = true;
        if (file == null) { badge.Text = "Trace impossible"; clearAt = Time.GetTicksMsec()+3000; return; }
        file.StoreLine(Header);
        started = nextSample = nextFlush = Time.GetTicksMsec();
        badge.Text = "● REC   B arrêt";
        Sample("start");
    }

    public void Stop()
    {
        if (file == null) return;
        file.Flush();
        file.Dispose();
        file = null;
        if (IsInstanceValid(badge)) { badge.Text = "Trace terminée"; clearAt = Time.GetTicksMsec()+2000; }
    }

    string Buttons() => (Rig.Controllers[0].IsButtonPressed("ax_button") ? "X" : "") +
        (Rig.Controllers[0].IsButtonPressed("by_button") ? "Y" : "") +
        (Rig.Controllers[1].IsButtonPressed("ax_button") ? "A" : "") +
        (Rig.Controllers[1].IsButtonPressed("by_button") ? "B" : "") +
        (Human.Grip[0] ? "L" : "") + (Human.Grip[1] ? "R" : "") +
        (Human.Trigger[0] ? "l" : "") + (Human.Trigger[1] ? "r" : "");

    public override void _PhysicsProcess(double delta)
    {
        ulong now = Time.GetTicksMsec();
        var right = Rig.Controllers[1];
        bool pressed = right.IsButtonPressed("by_button");
        if (pressed && !previous && right.GetHasTrackingData())
        {
            if (Recording) Stop(); else Start();
            Haptics.Sink?.Invoke(1,.32f,.08f);
        }
        previous = pressed;
        if (file == null) { if (now >= clearAt) badge.Visible = false; return; }
        if (now-started >= 600000) { Stop(); return; }
        string buttons = Buttons();
        if (buttons != lastButtons || now >= nextSample)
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

    static string V(Vector3 v) => FormattableString.Invariant($"{v.X:F3} {v.Y:F3} {v.Z:F3}");
    void Sample(string kind)
    {
        if (file == null) return;
        var p = Human;
        var show = ShowcaseDirector.Instance;
        var l = Rig.Hands[0]; var r = Rig.Hands[1];
        row.Clear();
        row.Append(FormattableString.Invariant($"{Time.GetTicksMsec()-started},{kind},{(p.Compact ? "2m" : p.Arcade ? "salon" : "eva")},{MatchDirector.Current?.Phase},{show?.Tuto?.Step ?? -1},{Engine.GetFramesPerSecond():F0},{p.Position},{p.HandsState},{l.Tracked},{r.Tracked},{Buttons()},{l.GripValue:F2},{r.GripValue:F2},{l.TriggerValue:F2},{r.TriggerValue:F2},"));
        row.Append($"{V(p.HeadPos)},{V(p.Gaze)},{V(p.HandPos(HandSide.Left))},{V(p.HandPos(HandSide.Right))},{V(l.HandVelocity)},{V(r.HandVelocity)},{p.HeldBall?.GetInstanceId()},{p.HeldHand},{p.Armed},{p.ChargeTier},{p.LockTarget?.Id},{p.LockBlocked},{p.GuardOpen},{p.HandsActive},");
        foreach (var b in Ball.All)
            row.Append($"{b.GetInstanceId()}:{b.State}:{V(b.GlobalPosition)}:{b.Holder?.Id}:{b.Target?.Id}|");
        file.StoreLine(row.ToString());
    }
}
