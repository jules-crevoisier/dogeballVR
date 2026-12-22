using System;
using Godot;

namespace EvaArene;

/// <summary>Corps du bot : tête (balancement de marche, regard), deux mains (repos, tenue, armé, geste, garde, ramassage), boutons.</summary>
public sealed partial class BotDriver
{
    float headYaw, headPitch, gait;
    readonly Vector3[] hp = new Vector3[2];
    readonly Vector3[] hDir = new Vector3[2];
    bool poseInit;
    readonly Vector3[] tgt = new Vector3[2], dir = new Vector3[2];
    readonly bool[] grip = new bool[2];
    readonly Transform3D[] hands = new Transform3D[2];
    double reachSince = -1;

    void InitPose()
    {
        var f = -P.Head.Basis.Z;
        headYaw = Mathf.Atan2(-f.X, -f.Z);
        newPos = P.Head.Origin;
        hp[0] = P.Hands[0].Origin; hp[1] = P.Hands[1].Origin;
        hDir[0] = -P.Hands[0].Basis.Z; hDir[1] = -P.Hands[1].Basis.Z;
        poseInit = true;
    }

    static int Idx(HandSide h) => (int)h;
    static float SideSign(int i) => i == 0 ? -1f : 1f;

    // Repère de tête : x à droite, y en haut, f en avant (lacet seul, comme le plan des épaules de Player).
    Vector3 Local(Vector3 eye, float x, float y, float f)
    {
        var yawB = new Basis(Vector3.Up, headYaw);
        return eye + yawB.X * x + Vector3.Up * y + (-yawB.Z) * f;
    }

    Vector3 FwdFlat => -new Basis(Vector3.Up, headYaw).Z;

    /// <summary>Point de regard désiré (monde), selon l'activité.</summary>
    /// <summary>Joueur filmé par la vue casque (joueur 0, seulement avec --cam=casque) : il évite les abris et regarde l'action.</summary>
    bool Filmed => P.Id == 0 && HeadsetCam.Wanted;

    Vector3 LookPoint(double now)
    {
        var eye = P.Head.Origin;
        if (Filmed)
        {
            if (P.LockTarget is Player lt && GodotObject.IsInstanceValid(lt) && !lt.IsGhost) return lt.Head.Origin;
            foreach (var b in Ball.All) if (GodotObject.IsInstanceValid(b) && b.State == BallState.Flying) return b.GlobalPosition;
        }
        if (Act != ThrowAct.None && ShotTarget != null) return ShotTarget.Head.Origin;
        if (def.B != null && GodotObject.IsInstanceValid(def.B) && def.B.State == BallState.Flying && now < def.EndAt) return def.B.GlobalPosition;
        if (recvBall != null) return recvBall.GlobalPosition;
        if (Mode == BotMode.Fetch && fetchBall != null && GodotObject.IsInstanceValid(fetchBall) && new Vector2(fetchBall.GlobalPosition.X - eye.X, fetchBall.GlobalPosition.Z - eye.Z).Length() < 2f)
            return fetchBall.GlobalPosition;
        Player? near = null; float nd = float.MaxValue;
        foreach (var e in Enemies()) { float d = (e.Head.Origin - eye).LengthSquared(); if (d < nd) { nd = d; near = e; } }
        if (near != null && Mode is BotMode.Cover or BotMode.Wander or BotMode.Position or BotMode.Shoot or BotMode.Fetch or BotMode.Perch or BotMode.Lift)
            return near.Head.Origin;
        if (Speed > 0.2f) return eye + new Vector3(vel.X, 0, vel.Z).Normalized() * 3f;
        // repos : face au camp adverse
        return eye + new Vector3(P.Team == Team.Orange ? 3f : -3f, 0, 0);
    }

    void ComposePose(double now, float dt)
    {
        if (!poseInit) InitPose();
        var p = P;
        bool ghost = p.IsGhost;
        float standing = p.StandingHeight;

        // ---------------- accroupi
        bool liftCrouch = now < liftCrouchUntil && Mode == BotMode.Lift;
        float crouchGoal = (crouchWanted || liftCrouch) && Act == ThrowAct.None && !ghost ? 1f : 0f;
        crouchAmt = Mathf.MoveToward(crouchAmt, crouchGoal, dt / 0.25f);
        float hy = p.FloorY + standing * Mathf.Lerp(1f, Tuning.C.Bots.CrouchHeadRatio, crouchAmt);
        float sp = Speed;
        gait += sp * dt * 4.6f;
        hy += 0.012f * Mathf.Sin(gait * 2f) * Mathf.Min(1f, sp);
        var head = new Vector3(newPos.X, hy, newPos.Z);

        // ---------------- regard (vitesse angulaire bornée)
        var look = LookPoint(now) - head;
        float wantYaw = headYaw, wantPitch = 0f;
        if (new Vector2(look.X, look.Z).LengthSquared() > 1e-4f)
        {
            wantYaw = Mathf.Atan2(-look.X, -look.Z);
            wantPitch = Mathf.Clamp(Mathf.Atan2(look.Y, new Vector2(look.X, look.Z).Length()), -0.7f, 0.7f);
        }
        float maxTurn = Mathf.DegToRad(Tuning.C.Bots.GazeTurnRate) * dt;
        headYaw += Mathf.Clamp(Mathf.AngleDifference(headYaw, wantYaw), -maxTurn, maxTurn);
        headPitch += Mathf.Clamp(wantPitch - headPitch, -maxTurn, maxTurn);
        var headBasis = new Basis(Vector3.Up, headYaw) * new Basis(Vector3.Right, headPitch);
        var headT = new Transform3D(headBasis, head);

        // ---------------- mains : cibles
        ThrowMotion.Pose? motion = null;
        var fwd = FwdFlat;
        float swing = Mathf.Sin(gait) * Mathf.Min(1f, sp) * .155f;
        for (int i = 0; i < 2; i++)
        {
            float s = SideSign(i);
            float ready = Mathf.Min(1,sp);
            tgt[i] = Local(head, s * (.267f-.035f*ready), -.59f+.15f*ready+s*swing*.38f, .14f + s*swing);
            dir[i] = (fwd * 0.5f + Vector3.Down * 0.8f).Normalized();
        }
        grip[0] = grip[1] = false;
        bool holding = p.HeldBall != null && !ghost;
        int hh = Idx(p.HeldHand);
        bool smooth = true;

        if (ghost) { /* bras le long du corps, translucide côté avatar */ }
        else if (Act != ThrowAct.None)
        {
            int ti = Idx(ThrowHand), oi = 1 - ti;
            float time = (float)(now-actT0);
            float draw = Act == ThrowAct.Aim ? time/ThrowMotion.DrawTime : 1f;
            float swingT = Act == ThrowAct.Aim ? 0f : Act == ThrowAct.Follow ? 1f :
                feinting ? .54f*Mathf.Sin(Mathf.Clamp(time/Tuning.C.Bots.SwingTime,0,1)*Mathf.Pi) :
                time / (Tuning.C.Bots.SwingTime*ThrowMotion.ReleasePart);
            float recover = Act == ThrowAct.Follow ? time/ThrowMotion.FollowTime : 0f;
            if (ShotTarget != null && !ShotTarget.IsGhost)
            {
                var to = ShotTarget.Torso - head;
                float elevation = Mathf.Atan2(to.Y, new Vector2(to.X,to.Z).Length());
                motion = ThrowMotion.Sample(head,new Basis(Vector3.Up,headYaw),elevation,ThrowHand,
                    draw,swingT,recover,ShotIsPass,standing);
                tgt[ti] = motion.Value.Throwing.Origin; tgt[oi] = motion.Value.Balance.Origin;
                dir[ti] = -motion.Value.Throwing.Basis.Z; dir[oi] = -motion.Value.Balance.Basis.Z;
                smooth = false;
            }
            grip[ti] = Act != ThrowAct.Follow;
        }
        else if (holding)
        {
            float s = SideSign(hh);
            tgt[hh] = Local(head, s * 0.20f, -0.42f, 0.35f);
            dir[hh] = fwd;
            grip[hh] = true;
        }

        // ---------------- ramassage
        if (!ghost && !holding && Mode == BotMode.Fetch && fetchBall != null && GodotObject.IsInstanceValid(fetchBall) && fetchBall.IsFree && Act == ThrowAct.None)
        {
            var bp = fetchBall.GlobalPosition;
            float horiz = new Vector2(bp.X - head.X, bp.Z - head.Z).Length();
            if (horiz < 0.95f && def.Kind != DefKind.Catch)
            {
                int ri = Idx(prefHand);
                // la main vise la balle, sans dépasser la portée du bras (0,55 m de l'épaule)
                var shoulder = head + new Vector3(0, -0.24f, 0) + new Basis(Vector3.Up, headYaw).X * (SideSign(ri) * 0.19f);
                var reach = bp - shoulder;
                if (reach.Length() > 0.52f) reach = reach.Normalized() * 0.52f;
                tgt[ri] = shoulder + reach; dir[ri] = (bp - head).Normalized();
                if (reachSince < 0) reachSince = now;
                if ((p.Hands[ri].Origin - bp).Length() < Tuning.C.Defense.PickupRadius * 0.7f && now - reachSince > 0.15) grip[ri] = true;
            }
        }
        else reachSince = -1;

        // ---------------- défense : garde et attrape
        if (!ghost && def.Kind == DefKind.Catch && def.B != null && GodotObject.IsInstanceValid(def.B) && now >= def.SeenAt && now < def.EndAt)
        {
            var torso = p.Torso;
            var toBall = def.B.GlobalPosition - torso;
            var d = toBall.LengthSquared() > 1e-4f ? toBall.Normalized() : fwd;
            var guard = torso + d * 0.42f; { float gLo = torso.Y - 0.2f, gHi = Mathf.Max(gLo, head.Y - 0.1f); guard.Y = Mathf.Clamp(guard.Y, gLo, gHi); }   // accroupi : head.Y - 0.1 peut passer sous torso.Y - 0.2
            var side = new Vector3(-d.Z, 0, d.X).Normalized();
            bool closed = now >= def.CloseAt && now < def.ImpactAt + 0.25;
            if (def.TwoHands)
            {
                tgt[0] = guard - side * 0.1f; tgt[1] = guard + side * 0.1f;
                dir[0] = dir[1] = d; grip[0] = grip[1] = closed;
            }
            else
            {
                int ci = Idx(def.Hand);
                tgt[ci] = guard; dir[ci] = d; grip[ci] = closed;
            }
            smooth = true; motion = null;
        }
        // ---------------- réception d'une passe
        if (!ghost && recvBall != null && GodotObject.IsInstanceValid(recvBall))
        {
            motion = null;
            int ri = 1 - (holding ? hh : Idx(prefHand));
            if (holding) ri = 1 - hh;
            var bp = recvBall.GlobalPosition + recvBall.Velocity * 0.06f;
            var shoulder = head + new Vector3(0, -0.24f, 0);
            var reach = bp - shoulder;
            if (reach.Length() > 0.52f) reach = reach.Normalized() * 0.52f;
            tgt[ri] = shoulder + reach; dir[ri] = (bp - head).Normalized();
            grip[ri] = (p.Hands[ri].Origin - bp).Length() < 0.4f;
        }

        // ---------------- lissage des mains et écriture
        float alpha = smooth ? 1f - Mathf.Exp(-dt / 0.07f) : 1f;

        for (int i = 0; i < 2; i++)
        {
            if (motion is ThrowMotion.Pose m)
            {
                hands[i] = i == Idx(ThrowHand) ? m.Throwing : m.Balance;
                hp[i] = hands[i].Origin;
                hDir[i] = -hands[i].Basis.Z;
                continue;
            }
            hp[i] = hp[i].Lerp(tgt[i], alpha);
            hDir[i] = hDir[i].Lerp(dir[i], 1f - Mathf.Exp(-dt / 0.06f)).Normalized();
            var d = hDir[i];
            var up = Mathf.Abs(d.Y) > 0.97f ? Vector3.Forward : Vector3.Up;
            hands[i] = new Transform3D(Basis.LookingAt(d, up), hp[i]);
        }
        p.SetPose(headT, hands[0], hands[1], dt);
        p.SetButtons(grip[0], grip[1], false, false);
    }
}
