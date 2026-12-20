using Godot;

namespace EvaArene;

/// <summary>
/// Pilote PC sans casque (tester, filmer) : ZQSD/WASD + souris. Clic gauche maintenu = main droite derrière la tête
/// (armer, charger : les règles du jeu jugent), relâché = geste vers l'avant puis <see cref="Player.Release"/> (regard × ThrowSpeed).
/// Clic droit = grip (attraper, ramasser). Crée sa Camera3D (= la tête). Vitesse et bornes dans Tuning.C.Pc.
/// </summary>
public partial class PcDriver : Node, IPlayerDriver
{
    /// <summary>Caméra = tête du joueur (créée à l'entrée dans l'arbre).</summary>
    public Camera3D Camera { get; private set; } = null!;

    /// <summary>Si vrai, les entrées ci-dessous sont fournies par l'appelant (tests) au lieu du clavier/souris.</summary>
    public bool Manual;
    /// <summary>Déplacement voulu : X = droite, Y = avant (−1..1).</summary>
    public Vector2 MoveInput;
    /// <summary>Clic gauche maintenu (armer/charger) et clic droit (grip).</summary>
    public bool AimHeld, GripHeld;
    /// <summary>Regard : lacet et tangage (rad).</summary>
    public float Yaw, Pitch;

    bool _init, joined;
    Vector3 _pos;
    bool _prevAim;
    float _swing = -1f;
    float parryTime;
    bool previousParry;
    Vector3 _swingFrom;
    Vector3 _throwDir;

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "CameraPc", Current = true, Near = 0.05f, Fov = 85f };
        AddChild(Camera);
        if (!Manual && DisplayServer.GetName() != "headless") Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _Input(InputEvent e)
    {
        if (Manual || ShowcaseDirector.Instance?.Menu != null) return;
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
            AddLook(-mm.Relative.X * Tuning.C.Pc.MouseSens, -mm.Relative.Y * Tuning.C.Pc.MouseSens);
        else if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            Input.MouseMode = Input.MouseModeEnum.Visible;
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
            Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /// <summary>Tourne le regard (rad) ; le tangage reste borné.</summary>
    public void AddLook(float dYaw, float dPitch)
    {
        Yaw += dYaw;
        float m = Mathf.DegToRad(Tuning.C.Pc.MaxPitchDeg);
        Pitch = Mathf.Clamp(Pitch + dPitch, -m, m);
    }

    bool wasPass;

    void ReadReal()
    {
        if (ShowcaseDirector.Instance?.Menu != null)
        {
            MoveInput = Vector2.Zero;
            AimHeld = GripHeld = false;
            return;
        }
        float x = (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.A) ? 1 : 0);
        float y = (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0);
        MoveInput = new Vector2(x, y);
        AimHeld = Input.IsMouseButtonPressed(MouseButton.Left);
        GripHeld = Input.IsMouseButtonPressed(MouseButton.Right);
    }

    public void Drive(Player p, double delta)
    {
        var c = Tuning.C.Pc;
        float dt = (float)delta;
        if (!Manual) ReadReal();
        if (!_init) { _pos = new Vector3(p.Head.Origin.X, 0, p.Head.Origin.Z); _init = true; Yaw = Mathf.Atan2(-p.Gaze.X, -p.Gaze.Z); }

        if (RoomClient.Current != null && !joined)
        {
            Yaw = p.Team == Team.Bleu ? Mathf.Pi / 2 : -Mathf.Pi / 2;
            joined = true;
        }
        // Déplacement à plat, relatif au regard, borné.
        var basisYaw = new Basis(Vector3.Up, Yaw);
        var wish = basisYaw * new Vector3(MoveInput.X, 0, -MoveInput.Y);
        if (wish.LengthSquared() > 1f) wish = wish.Normalized();
        _pos += wish * c.MaxSpeed * dt;
        _pos.X = Mathf.Clamp(_pos.X, -c.BoundX, c.BoundX);
        _pos.Z = Mathf.Clamp(_pos.Z, -c.BoundZ, c.BoundZ);

        var headPos = new Vector3(_pos.X, p.FloorY + p.StandingHeight, _pos.Z);
        var headBasis = new Basis(Vector3.Up, Yaw) * new Basis(Vector3.Right, Pitch);
        var head = new Transform3D(headBasis, headPos);
        var flat = basisYaw;
        var fwd = -flat.Z; var right = flat.X;

        // Mains : repos devant la poitrine ; gauche suit le grip droit pour attraper.
        Vector3 Rest(float side) => headPos + new Vector3(0, -c.RestDrop, 0) + right * side + fwd * c.RestForward;
        var left = Rest(-c.HandSide);
        var rh = Rest(c.HandSide);
        var gaze = -headBasis.Z;
        if (GripHeld) { rh = headPos + gaze * c.CatchReach + new Vector3(0, -0.2f, 0) + right * 0.1f; left = headPos + gaze * c.CatchReach + new Vector3(0, -0.2f, 0) - right * 0.1f; }

        bool pass = Input.IsKeyPressed(Key.F);
        if (pass && !wasPass && p.HeldBall != null && ShowcaseDirector.Instance?.Tuto == null)
        {
            if (RoomClient.Current is { } room) room.Pass();
            else p.PassToMate();
        }
        wasPass = pass;
        bool parry = Input.IsKeyPressed(Key.Space);
        if (!previousParry && parry && !GripHeld && p.HeldBall == null) parryTime = .32f;
        previousParry = parry;
        if (parryTime > 0 && !GripHeld)
        {
            parryTime -= dt;
            float phase = Mathf.Clamp((.32f - parryTime) / .2f, 0, 1);
            rh = headPos - Vector3.Up * .34f + right * .085f + gaze * (.185f + phase * .56f);
        }

        var behind = headPos - fwd * c.ArmBehind + new Vector3(0, -c.ArmDrop, 0) + right * c.ArmSide;
        if (AimHeld && _swing < 0) { rh = behind; }
        if (_prevAim && !AimHeld && _swing < 0 && p.HeldBall != null)
        {
            _swing = 0; _swingFrom = behind; _throwDir = gaze;
        }
        if (_swing >= 0)
        {
            _swing += dt;
            float k = Mathf.Clamp(_swing / Mathf.Max(c.SwingTime, 1e-3f), 0f, 1f);
            var front = headPos + gaze * 0.5f + new Vector3(0, -0.1f, 0) + right * c.ArmSide;
            rh = _swingFrom.Lerp(front, k);
            if (k >= 1f)
            {
                _swing = -1f;
                p.Release(HandSide.Right, _throwDir * c.ThrowSpeed, Vector3.Zero);
            }
        }
        _prevAim = AimHeld;

        var lt = new Transform3D(headBasis, left);
        var rt = new Transform3D(headBasis, rh);
        if (AimHeld && _swing < 0) rt = new Transform3D(headBasis, rh);
        p.SetPose(head, lt, rt, delta);
        p.SetButtons(false, GripHeld, false, AimHeld || _swing >= 0);
        if (Camera != null && Camera.IsInsideTree()) Camera.GlobalTransform = head;
    }
}
