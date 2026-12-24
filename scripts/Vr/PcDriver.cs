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
    public bool AimHeld, GripHeld, CrouchHeld, SpinHeld;
    /// <summary>Regard : lacet et tangage (rad).</summary>
    public float Yaw, Pitch;

    bool _init, joined;
    readonly FirstPersonGlove?[] gloves = new FirstPersonGlove?[2];
    float guardPreview, pullback;
    Player? pilot;
    Vector3 _pos;
    bool _prevAim;
    float _swing = -1f;
    Ball? releasing;
    float parryTime;
    bool previousParry;
    float _recover = -1f, duck;
    HandSide swingSide;
    bool shortPass;
    Vector3 _throwDir;

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "CameraPc", Current = true, Near = 0.05f, Fov = 85f };
        AddChild(Camera);
        Scoreboard.HideFrom(Camera);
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

    internal void FaceCentre(Player p)
    {
        if (Manual) return;
        _pos = new Vector3(p.HeadPos.X, 0, p.HeadPos.Z);
        _recover = _swing = -1;
        pullback = duck = 0;
        _prevAim = false;
        releasing = null;
        _init = true;
        Yaw = p.Team == Team.Bleu ? Mathf.Pi / 2 : -Mathf.Pi / 2;
        Pitch = 0;
    }

    bool wasPass;

    void ReadReal()
    {
        if (ShowcaseDirector.Instance?.Menu != null)
        {
            MoveInput = Vector2.Zero;
            AimHeld = GripHeld = CrouchHeld = SpinHeld = false;
            return;
        }
        float x = (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.A) ? 1 : 0);
        float y = (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0);
        MoveInput = new Vector2(x, y);
        AimHeld = Input.IsMouseButtonPressed(MouseButton.Left);
        GripHeld = Input.IsMouseButtonPressed(MouseButton.Right);
        SpinHeld = Input.IsKeyPressed(Key.Shift);
        CrouchHeld = Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.C);
    }

    public void Drive(Player p, double delta)
    {
        var c = Tuning.C.Pc;
        float dt = (float)delta;
        if (!Manual)
        {
            ReadReal();
            if (MatchDirector.Current?.Phase is MatchPhase.WaitingMarks or MatchPhase.Countdown or
                MatchPhase.Pause or MatchPhase.RoundEnd or MatchPhase.MatchEnd)
            {
                AimHeld = GripHeld = SpinHeld = false;
                _prevAim=false; releasing=null; _swing=_recover=-1;
            }
        }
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
        duck = Mathf.MoveToward(duck, CrouchHeld ? 1f : 0f, dt / .244f);
        var move = wish * c.MaxSpeed * dt * (1f - .42f * duck);
        // Glisser le long de la caisse sur PC. Ne jamais corriger la pose du casque.
        if (Arena.Current is { Station: true } court && !p.IsGhost)
        {
            bool Free(Vector3 at) => p.Level>0 && court.Gallery ? court.WalkableOnDeck(at,.31f) :
                !court.ColumnInSolid(at,p.FloorY,Tuning.C.Safety.BodyColumnRadius + .01f);
            var x = _pos + Vector3.Right*move.X;
            if (Free(x)) _pos=x;
            var z = _pos + Vector3.Back*move.Z;
            if (Free(z)) _pos=z;
        }
        else _pos += move;
        _pos.X = Mathf.Clamp(_pos.X, -c.BoundX, c.BoundX);
        _pos.Z = Mathf.Clamp(_pos.Z, -c.BoundZ, c.BoundZ);

        var headPos = new Vector3(_pos.X, p.FloorY + p.StandingHeight * (1f-.452f*Mathf.SmoothStep(0,1,duck)), _pos.Z);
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

        // À la souris la main en attente était sous le champ de la caméra PC.
        // On présente le ballon à la poitrine. La parade et le lancer conservent
        // leurs propres trajectoires, le suivi XR n'utilise jamais ce pilote.
        if (!Manual && Arena.Current?.Station == true)
        {
            pilot = p;
            if (!GripHeld && p.HeldBall?.Kind == BallKind.Normal)
            {
                bool onLeft = p.HeldHand == HandSide.Left;
                var rest = head * new Vector3(onLeft?-.261f:.261f,-.245f,-.414f);
                if (onLeft) left=rest; else rh=rest;
            }
        }

        bool pass = !Manual && Input.IsKeyPressed(Key.F);
        bool askPass = pass && !wasPass && p.HeldBall != null && ShowcaseDirector.Instance?.Tuto == null;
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

        // La prise, l'armé et l'accompagnement sont continus, quelle que soit la main.
        if (releasing != p.HeldBall) { _swing = -1f; releasing = null; }
        bool leftHand = p.HeldBall != null && p.HeldHand == HandSide.Left;
        bool wind = AimHeld && _swing < 0 && !askPass && !p.IsGhost;
        bool fire = false;
        if (wind)
        {
            _recover = -1;
            swingSide = leftHand ? HandSide.Left : HandSide.Right;
            pullback = Mathf.Min(1f, pullback + dt / ThrowMotion.DrawTime);
        }
        if ((_prevAim && !AimHeld || askPass) && _swing < 0 && p.HeldBall != null)
        {
            releasing = p.HeldBall;
            _swing = 0; _recover = -1; swingSide = p.HeldHand;
            _throwDir = gaze;
            shortPass = askPass;
        }
        if (_recover >= 0)
        {
            _recover += dt;
            if (_recover > ThrowMotion.FollowTime || GripHeld || parryTime>0 || p.IsGhost ||
                p.HeldBall != null && p.HeldBall != releasing) _recover = -1;
        }
        if (wind || _swing >= 0 || _recover >= 0)
        {
            if (_swing >= 0) _swing += dt;
            float k = _recover >= 0 ? 1 : Mathf.Clamp(_swing / Mathf.Max(c.SwingTime*(shortPass ? .74f : 1f),.001f),0,1);
            bool throwing = _swing >= 0 || _recover >= 0;
            var pose = ThrowMotion.Sample(headPos,flat,Pitch,swingSide,pullback,k,
                Mathf.Max(0,_recover)/ThrowMotion.FollowTime,throwing && shortPass,p.StandingHeight);
            p.SetPose(head, swingSide == HandSide.Right ? pose.Balance : pose.Throwing,
                            swingSide == HandSide.Right ? pose.Throwing : pose.Balance,delta);
            fire = _swing >= 0 && k >= 1;
        }
        else
        {
            pullback = 0;
            p.SetPose(head, new Transform3D(headBasis,left),new Transform3D(headBasis,rh),delta);
        }
        var lesson=ShowcaseDirector.Instance?.Tuto;
        if (ShowcaseDirector.Instance?.Menu==null && (lesson?.Step==7 || lesson==null &&
            (MatchDirector.Current==null || MatchDirector.Current.Phase is MatchPhase.Playing or MatchPhase.Overtime)))
            p.Turn.Sample(p,SpinHeld,GameClock.Now);
        else p.Turn.Cancel();
        _prevAim = AimHeld;
        bool press = wind || _swing >= 0;
        p.SetButtons(leftHand && GripHeld, !leftHand && GripHeld, leftHand && press, !leftHand && press);
        if (fire)
        {
            _swing = -1;
            _recover = 0;
            if (shortPass)
            {
                if (RoomClient.Current is { } room) room.Pass();
                else if (!p.PassToMate()) _recover = -1;
            }
            else p.Release(swingSide, _throwDir * c.ThrowSpeed, Vector3.Zero);
            pullback = 0;
        }
        if (Camera != null && Camera.IsInsideTree()) Camera.GlobalTransform = head;
    }

    // Une souris simule l'armé derrière la tête. Garder la prise visible en bord de champ
    // sur le PC pendant cette phase. Le geste, le point de départ et les collisions
    // continuent d'utiliser uniquement la main de simulation. Jamais appliqué en XR.
    internal Vector3 DisplayCentre(Player p, Ball ball)
    {
        if (p != pilot || !Camera.Current || !p.IsHuman || p.HeldBall != ball ||
            (!AimHeld && _swing < 0)) return ball.GlobalPosition;
        float side = p.HeldHand == HandSide.Right ? 1f : -1f;
        Vector3 rest = new(side*.261f,-.245f,-.414f-Tuning.C.Throw.HoldForward);
        Vector3 raised = new(side*.372f,-.102f,-.396f);
        var local = rest.Lerp(raised, Mathf.SmoothStep(0f,1f,pullback));
        if (_swing >= 0)
        {
            var c=Tuning.C.Pc;
            float k=Mathf.SmoothStep(0,Mathf.Max(c.SwingTime*(shortPass ? .74f : 1f),.001f),_swing);
            var contact=ThrowMotion.Sample(p.HeadPos,new Basis(Vector3.Up,Yaw),Pitch,swingSide,
                pullback,1,0,shortPass,p.StandingHeight).Throwing;
            var end=contact.Origin-contact.Basis.Z*Tuning.C.Throw.HoldForward;
            local.Y+=.047f*Mathf.Sin(k*Mathf.Pi);
            return (p.Head*local).Lerp(end,k);
        }
        return p.Head * local;
    }

    public override void _Process(double delta)
    {
        var p=pilot;
        if (p==null || !IsInstanceValid(p)) return;
        bool play=Camera.Current && p.IsHuman && !p.IsGhost && ShowcaseDirector.Instance?.Menu==null &&
                  (MatchDirector.Current?.Phase is MatchPhase.Countdown or MatchPhase.Playing or MatchPhase.Overtime || ShowcaseDirector.Instance?.Tuto!=null);
        bool defending=p.HeldBall==null && (GripHeld || parryTime>0);
        guardPreview=Mathf.MoveToward(guardPreview,defending?1f:0f,(float)delta*12f);
        for(int i=0;i<2;i++)
        {
            bool held=p.HeldBall?.Kind==BallKind.Normal && (int)p.HeldHand==i;
            bool follow = _recover >= 0 && i == (int)swingSide && !held && !defending;
            var hand=p.Hands[i];
            var point=held?DisplayCentre(p,p.HeldBall!):hand.Origin;
            var offset=Camera.ToLocal(point);
            if (!play || offset.Z>-.184f || (!held && !follow && (guardPreview<=0 || (parryTime>0 && i==0))))
            {
                if (gloves[i] is { } hidden) hidden.Model.Visible=false;
                continue;
            }
            var glove=gloves[i] ??= new FirstPersonGlove(Camera,i==0,p.Team);
            glove.Model.Visible=true;
            int sign=i==0?-1:1;
            var orient=new Basis(Vector3.Right,Vector3.Forward,Vector3.Up);
            if(held)
            {
                orient*=new Basis(Vector3.Back,-sign*.16f)*new Basis(Vector3.Up,sign*.59f);
                glove.Place(offset,orient);
            }
            else if (follow)
            {
                float f = Mathf.SmoothStep(0f, .196f,_recover);
                orient *= new Basis(Vector3.Back,-sign*.29f) * new Basis(Vector3.Up,sign*(.59f+.45f*f))
                    * new Basis(Vector3.Right,-.68f*f);
                glove.Place(offset+orient*(GlovePose.Centre(sign,Tuning.C.Throw.BallRadius)-Vector3.Up*.036f)
                    + Vector3.Down*Mathf.SmoothStep(.13f,.29f,_recover)*.41f,orient);
            }
            else
            {
                orient*=new Basis(Vector3.Back,-sign*.18f)*new Basis(Vector3.Right,.55f);
                var palm=offset+Vector3.Down*(1-guardPreview)*.38f;
                glove.Place(palm+orient*(GlovePose.Centre(sign,.09f)-Vector3.Up*.066f),orient);
            }
            glove.Sleeve(new Vector3(sign*.32f,-.41f,-.015f),new Vector3(sign*.19f,-.20f,.128f));
            glove.Curl(held?1:follow ? 1-Mathf.SmoothStep(0,.082f,_recover):0);
        }
    }
}
