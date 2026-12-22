using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Objets de la démo (GDD § 7, F5) : caisses surprise en haut des tours, objet sur la montre, geste pour le sortir,
/// bombe (minuterie, explosion, désamorçage) et bouclier (durée, fin). Créé et cadencé par MatchDirector (Tick à chaque pas de jeu).
/// La déviation balle/bouclier et le contact bombe/joueur sont codés par le cœur de jeu, qui appelle
/// <see cref="BombRules.Detonate"/> et <see cref="ShieldRules.OnHit(Player)"/>.
/// </summary>
public sealed class ItemSystem
{
    /// <summary>Une caisse en haut d'une tour.</summary>
    public sealed class Crate
    {
        public string TowerId = "";
        public Team Team;
        /// <summary>Centre de la caisse (repère carte).</summary>
        public Vector3 Pos;
        public bool Present;
        /// <summary>Instant de manche (RoundTime) de la prochaine apparition.</summary>
        public float NextAt;
        public Node3D? Visual;
    }

    sealed class BombState
    {
        public bool WasHeld, Caught, Defusing, Defused;
        public float DefuseHold;
        public double StuckSince = -1, HarmlessAt = -1;
        public Player? LastHolder;
    }

    const string CratePath = "res://assets/models/props/caisse.glb";
    const string ShieldPath = "res://assets/models/props/bouclier.glb";

    readonly MatchDirector dir;
    readonly Node3D root;
    readonly Node3D ballsRoot;
    readonly List<Crate> crates = new();
    readonly Dictionary<Player, double> watchSince = new();
    readonly Dictionary<Player, double> shieldUntil = new();
    readonly Dictionary<Player, Node3D> shieldVisual = new();
    readonly Dictionary<Player, bool> prevGripR = new();
    readonly Dictionary<Ball, BombState> bombs = new();

    public ItemSystem(MatchDirector director, Node3D itemsRoot, Node3D ballsRoot)
    {
        dir = director; root = itemsRoot; this.ballsRoot = ballsRoot;
    }

    public IReadOnlyList<Crate> Crates => crates;
    public Crate? CrateOf(string towerId) => crates.FirstOrDefault(c => c.TowerId == towerId);

    /// <summary>Nouvelle manche : caisses retirées et replanifiées à CrateFirstAt, objets et boucliers perdus.</summary>
    public void ResetRound()
    {
        foreach (var c in crates) c.Visual?.QueueFree();
        crates.Clear();
        foreach (var v in shieldVisual.Values) v.QueueFree();
        shieldVisual.Clear(); shieldUntil.Clear(); watchSince.Clear(); prevGripR.Clear(); bombs.Clear();
        foreach (var p in dir.Players) { p.WatchItem = ItemKind.None; p.ActiveItem = ItemKind.None; if (p.HandsState is HandsState.BombCarrier or HandsState.Defusing) p.HandsState = HandsState.Free; }
        var arena = dir.ArenaRef;
        if (arena == null) return;
        if (arena.GroundCourt)
            foreach (var s in arena.Solids)
            {
                var center = (s.Min + s.Max) * .5f;
                if (arena.Station ? !s.Id.StartsWith("rail") : center.X * center.Y > 0) continue;
                crates.Add(new Crate { TowerId = s.Id, Team = center.X < 0 ? Team.Orange : Team.Bleu,
                    Pos = new Vector3(center.X + Mathf.Sign(center.X)*.25f, s.Height + Tuning.C.Items.CrateSize * .5f, center.Y),
                    NextAt = Tuning.C.Match.CrateFirstAt });
            }
        foreach (var t in arena.Layout.Towers)
        {
            crates.Add(new Crate
            {
                TowerId = t.Id, Team = MapLayout.ParseTeam(t.Team),
                Pos = MapLayout.V(t.Crate, t.Height + Tuning.C.Items.CrateSize * 0.5f),
                NextAt = Tuning.C.Match.CrateFirstAt
            });
        }
    }

    public void OnKnockedOut(Player p)
    {
        p.WatchItem = ItemKind.None;
        if (p.ActiveItem == ItemKind.Shield) EndShield(p);
        p.ActiveItem = ItemKind.None;
        watchSince.Remove(p);
    }

    public void OnCaught(Ball ball)
    {
        if (ball != null && ball.Kind == BallKind.Bomb) State(ball).Caught = true;
    }

    public void Tick(float dt)
    {
        TickCrates();
        TickWatch();
        TickShields();
        TickBombs(dt);
    }

    // ------------------------------------------------------------------ Caisses

    void TickCrates()
    {
        if (!dir.ItemsUnlocked) return;
        foreach (var c in crates)
        {
            if (!c.Present)
            {
                if (dir.RoundTime >= c.NextAt) SpawnCrate(c);
                continue;
            }
            foreach (var p in dir.Players)
                if (CanTake(p, c) && TryGrab(p, c)) break;
        }
    }

    void SpawnCrate(Crate c)
    {
        c.Present = true;
        c.Visual = BuildCrateVisual(c);
        root.AddChild(c.Visual);
        GameEvents.RaiseCrateSpawned(c.Pos, c.TowerId);
    }

    /// <summary>Vrai si la main <paramref name="h"/> de <paramref name="p"/> est sur une caisse qu'il peut prendre (le grip n'ouvre alors pas de fenêtre d'attrape).</summary>
    public bool GripOnCrate(Player p, HandSide h)
    {
        foreach (var c in crates)
            if (c.Present && CanTake(p, c) && p.HandPos(h).DistanceTo(c.Pos) <= Tuning.C.Items.CrateGrabRadius) return true;
        return false;
    }

    /// <summary>Les caisses des toits sont au sol. Sur une tour, il faut son monte-charge.</summary>
    bool CanTake(Player p, Crate c) =>
        (dir.ArenaRef?.GroundCourt == true || p.ArrivedViaLift == c.TowerId) && !p.IsGhost && p.HandsActive && p.WatchItem == ItemKind.None && p.ActiveItem == ItemKind.None;

    bool TryGrab(Player p, Crate c)
    {
        for (int h = 0; h < 2; h++)
        {
            bool busy = p.HeldBall != null && (int)p.HeldHand == h;
            if (busy || !p.Grab[h]) continue;
            if (p.HandPos((HandSide)h).DistanceTo(c.Pos) > Tuning.C.Items.CrateGrabRadius) continue;
            int deficit = Mathf.Clamp(dir.RoundKo[(int)TeamColors.Other(p.Team)] - dir.RoundKo[(int)p.Team], 0, 2);
            var item = ItemRules.Draw(deficit, dir.Rng);
            p.WatchItem = item;
            watchSince[p] = GameClock.Now;
            c.Present = false;
            c.NextAt = dir.RoundTime + Tuning.C.Match.CrateRespawn;
            c.Visual?.QueueFree(); c.Visual = null;
            GameEvents.RaiseItemGranted(p, item);
            return true;
        }
        return false;
    }

    Node3D BuildCrateVisual(Crate c)
    {
        var n = new Node3D { Name = "Caisse_" + c.TowerId, Position = c.Pos - new Vector3(0, Tuning.C.Items.CrateSize * 0.5f, 0) };
        if (dir.ArenaRef?.Station == true) { Halle.Model(n,"module"); return n; }
        if (ResourceLoader.Exists(CratePath) && GD.Load<PackedScene>(CratePath) is PackedScene ps)
        {
            n.AddChild(ps.Instantiate());
            return n;
        }
        float s = Tuning.C.Items.CrateSize;
        var mat = new StandardMaterial3D { AlbedoColor = TeamColors.Of(c.Team), Roughness = 0.6f };
        n.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(s, s, s) }, MaterialOverride = mat, Position = new Vector3(0, s * 0.5f, 0) });
        n.AddChild(new Label3D { Text = "?", FontSize = 96, PixelSize = 0.004f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Modulate = Colors.White, Position = new Vector3(0, s * 0.5f, 0) });
        return n;
    }

    // ------------------------------------------------------------------ Montre et sortie de l'objet

    void TickWatch()
    {
        double now = GameClock.Now;
        foreach (var p in dir.Players)
        {
            bool gripR = p.Grab[(int)HandSide.Right];
            prevGripR.TryGetValue(p, out bool was);
            prevGripR[p] = gripR;

            if (p.WatchItem == ItemKind.None) continue;
            if (watchSince.TryGetValue(p, out double since) && now - since >= Tuning.C.Items.HeldItemExpire) { p.WatchItem = ItemKind.None; continue; }
            if (!gripR || was) continue;   // front montant du grip droit
            if (!CanActivate(p)) continue;
            Activate(p);
        }
    }

    /// <summary>Main droite vide (on ne tient qu'un objet OU une balle), poignet gauche retourné, grip droit fermé au-dessus de la montre.</summary>
    public bool CanActivate(Player p) =>
        p.WatchItem != ItemKind.None && p.ActiveItem == ItemKind.None && p.HeldBall == null && p.HandsActive
        && ItemRules.WatchFacingHead(p)
        && p.HandPos(HandSide.Right).DistanceTo(p.HandPos(HandSide.Left)) <= Tuning.C.Items.WatchGrabRadius;

    void Activate(Player p)
    {
        var item = p.WatchItem;
        p.WatchItem = ItemKind.None; watchSince.Remove(p);
        p.ActiveItem = item;
        GameEvents.RaiseItemActivated(p, item);
        if (item == ItemKind.Bomb)
        {
            var b = dir.GiveBallInHand(p, BallKind.Bomb);
            if (b != null) b.Fuse = Tuning.C.Items.BombFuse;
        }
        else if (item == ItemKind.Shield)
        {
            shieldUntil[p] = GameClock.Now + Tuning.C.Items.ShieldTime;
            var v = BuildShieldVisual();
            root.AddChild(v);
            shieldVisual[p] = v;
        }
    }

    // ------------------------------------------------------------------ Bouclier

    Node3D BuildShieldVisual()
    {
        var n = new Node3D { Name = "Bouclier" };
        if (dir.ArenaRef?.Station == true) { Halle.Model(n,"garde"); return n; }
        if (ResourceLoader.Exists(ShieldPath) && GD.Load<PackedScene>(ShieldPath) is PackedScene ps) { n.AddChild(ps.Instantiate()); return n; }
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.3f, 0.8f, 1f, 0.35f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        n.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.02f }, MaterialOverride = mat, RotationDegrees = new Vector3(90, 0, 0) });
        return n;
    }

    public float ShieldRemaining(Player p) =>
        shieldUntil.TryGetValue(p, out double t) ? (float)System.Math.Max(0.0, t - GameClock.Now) : 0f;

    void TickShields()
    {
        double now = GameClock.Now;
        foreach (var kv in shieldUntil.ToArray())
        {
            var p = kv.Key;
            if (p.ActiveItem != ItemKind.Shield || now >= kv.Value) { EndShield(p); continue; }
            if (shieldVisual.TryGetValue(p, out var v))
            {
                var h = p.Hands[(int)HandSide.Left];
                v.Transform = new Transform3D(h.Basis, h.Origin + h.Basis * new Vector3(0, 0, -0.1f));
            }
        }
    }

    void EndShield(Player p)
    {
        shieldUntil.Remove(p);
        if (shieldVisual.TryGetValue(p, out var v)) { v.QueueFree(); shieldVisual.Remove(p); }
        if (p.ActiveItem == ItemKind.Shield) p.ActiveItem = ItemKind.None;
    }

    /// <summary>Un coup sur le bouclier : consommé ; une bombe s'y colle et explose sans blesser après ShieldBombDelay.</summary>
    public void ShieldHit(Player p, Ball? ball)
    {
        if (p.ActiveItem != ItemKind.Shield) return;
        EndShield(p);
        if (ball == null) return;
        GameEvents.RaiseShieldBlocked(p, ball);
        if (ball.Kind == BallKind.Bomb)
        {
            var st = State(ball);
            st.HarmlessAt = GameClock.Now + Tuning.C.Items.ShieldBombDelay;
            ball.State = BallState.Loose; ball.Velocity = Vector3.Zero;
        }
    }

    // ------------------------------------------------------------------ Bombe

    BombState State(Ball b)
    {
        if (!bombs.TryGetValue(b, out var s)) { s = new BombState(); bombs[b] = s; }
        return s;
    }

    void TickBombs(float dt)
    {
        var it = Tuning.C.Items;
        double now = GameClock.Now;
        foreach (var b in Ball.All.ToArray())
        {
            if (b.Kind != BallKind.Bomb || !GodotObject.IsInstanceValid(b) || b.IsQueuedForDeletion()) continue;
            var st = State(b);

            if (st.HarmlessAt >= 0)
            {
                if (now >= st.HarmlessAt) Detonate(b, b.GlobalPosition, true);
                continue;
            }

            if (b.State == BallState.Held && b.Holder != null)
            {
                var h = b.Holder;
                st.WasHeld = true; st.LastHolder = h;
                st.StuckSince = -1;
                if (b.Fuse < 0f) b.Fuse = it.BombFuse;   // première prise (balle spéciale du lanceur)
                if (h.HandsState is HandsState.Free or HandsState.Guard) h.HandsState = HandsState.BombCarrier;

                // Désamorçage : bombe attrapée, 2 mains sur la balle, 2 gâchettes tenues DefuseHold s ; sans bouclier (une main prise).
                if (st.Caught && !st.Defused && h.ActiveItem != ItemKind.Shield)
                {
                    float r = Tuning.C.Defense.TwoHandMaxDist;
                    bool two = h.Grab[0] && h.Grab[1]
                               && h.HandPos(HandSide.Left).DistanceTo(b.GlobalPosition) <= r
                               && h.HandPos(HandSide.Right).DistanceTo(b.GlobalPosition) <= r;
                    if (two)
                    {
                        st.Defusing = true; st.DefuseHold += dt;
                        if (h.HandsState is HandsState.BombCarrier) h.HandsState = HandsState.Defusing;
                        if (st.DefuseHold >= it.DefuseHold)
                        {
                            st.Defusing = false; st.Defused = true; st.DefuseHold = 0f;
                            b.Fuse = it.DefusedFuse;
                            if (h.HandsState == HandsState.Defusing) h.HandsState = HandsState.BombCarrier;
                        }
                    }
                    else if (st.Defusing)
                    {
                        ExplodeInHands(b, h);   // désamorçage lâché à moitié : elle explose dans les mains
                        continue;
                    }
                }
                if (!st.Defusing)
                {
                    b.Fuse -= dt;   // la minuterie ne court que dans une main
                    if (b.Fuse <= 0f) ExplodeInHands(b, h);
                }
                continue;
            }

            if (st.WasHeld)
            {
                st.WasHeld = false; st.Defusing = false; st.DefuseHold = 0f; st.Caught = false;
                if (st.LastHolder != null && st.LastHolder.HandsState is HandsState.BombCarrier or HandsState.Defusing) st.LastHolder.HandsState = HandsState.Free;
                if (b.Fuse >= 0f && b.Fuse < it.BombMinAfterThrow) b.Fuse = it.BombMinAfterThrow;   // une bombe lancée garde au moins 1,5 s
                if (st.LastHolder != null && st.LastHolder.ActiveItem == ItemKind.Bomb) st.LastHolder.ActiveItem = ItemKind.None;
            }

            // Collée au décor : posée (Loose, quasi immobile) depuis BombStickExplode s.
            if (b.State == BallState.Loose && b.Velocity.Length() < 0.5f)
            {
                if (st.StuckSince < 0) st.StuckSince = now;
                else if (now - st.StuckSince >= it.BombStickExplode) Detonate(b, b.GlobalPosition, false);
            }
            else st.StuckSince = -1;
        }
        foreach (var k in bombs.Keys.Where(k => !GodotObject.IsInstanceValid(k) || k.IsQueuedForDeletion()).ToArray()) bombs.Remove(k);
    }

    void ExplodeInHands(Ball b, Player holder)
    {
        Hurt(holder, holder, b);
        Finish(b, b.GlobalPosition, holder.Team);
    }

    /// <summary>
    /// Explosion : 1 cœur à tous les adversaires du lanceur dans BombRadius m (torse), jamais aux alliés.
    /// Lanceur inconnu (balle spéciale du lanceur central qui touche) : tout le monde dans le rayon. <paramref name="harmless"/> : bouclier.
    /// </summary>
    public void Detonate(Ball ball, Vector3 at, bool harmless)
    {
        if (ball == null || !GodotObject.IsInstanceValid(ball) || ball.IsQueuedForDeletion()) return;
        var thrower = ball.LastThrower ?? ball.Holder;
        if (!harmless)
        {
            float r = Tuning.C.Items.BombRadius;
            foreach (var p in dir.Players)
            {
                if (thrower != null && p.Team == thrower.Team) continue;
                if (p.Torso.DistanceTo(at) <= r) Hurt(p, thrower, ball);
            }
        }
        Finish(ball, at, thrower?.Team ?? Team.Orange);
    }

    void Hurt(Player p, Player? by, Ball b)
    {
        if (!p.Touchable) return;
        p.Hearts = Mathf.Max(0, p.Hearts - 1);
        dir.ProtectAfterDamage(p);
        if (p.Hearts <= 0) GameEvents.RaiseKnockedOut(p, by);
    }

    void Finish(Ball b, Vector3 at, Team team)
    {
        var holder = b.Holder;
        if (holder != null)
        {
            if (holder.HeldBall == b) holder.HeldBall = null;
            if (holder.ActiveItem == ItemKind.Bomb) holder.ActiveItem = ItemKind.None;
            if (holder.HandsState is HandsState.BombCarrier or HandsState.Defusing) holder.HandsState = HandsState.Free;
        }
        bombs.Remove(b);
        GameEvents.RaiseBombExploded(at, team);
        b.Despawn();
    }
}
