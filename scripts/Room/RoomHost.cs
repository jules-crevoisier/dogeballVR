using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace EvaArene;

/// <summary>Le PC arbitre tout le jeu. Les clients n'envoient que la pose et les commandes.</summary>
public partial class RoomHost : Node
{
    internal Main Game = null!;
    TcpListener? server;
    RoomDiscovery? discovery;
    readonly List<Seat> peers = new();
    static readonly int[] Opponents = { 0, 2, 1, 3 }, Partners = { 0, 1, 2, 3 };
    static readonly int[] Pair = { 0, 2 };
    // Conserver les sièges au démarrage du match et à la reconnexion.
    readonly int[] order = (int[])Opponents.Clone();
    // Une file par casque. Si l'envoi du dernier état n'est pas terminé,
    // ses sons et impacts attendent le prochain état transmis à ce casque.
    void Emit(RoomCue cue)
    {
        foreach (var peer in peers)
            if (peer.Ready) peer.Enqueue(cue);
    }
    void Catch(Player p,Player? from,Ball b,bool perfect,bool pass) =>
        Emit(new(pass ? RoomSignal.Pass : perfect ? RoomSignal.Perfect : RoomSignal.Catch,p,from,b.GetInstanceId()));
    void Parry(Player p,Ball b)=>Emit(new(RoomSignal.Parry,p,null,b.GetInstanceId()));
    void Pick(Ball b,Player p)=>Emit(new(RoomSignal.Pick,p,null,b.GetInstanceId()));
    void Basket(Player by,Vector3 rim,int total) => Emit(new(RoomSignal.Basket,by,Id:(ulong)total,At:rim));
    void Hit(Player p,Player? by,Ball b,Vector3 at)=>Emit(new(RoomSignal.Hit,p,by,b.GetInstanceId(),at));
    void Bounce(Ball b,Vector3 at,Vector3 normal,float speed)
    {
        if (b.LastThrower is { } by && speed>=2)
            Emit(new(RoomSignal.Bounce,by,null,b.GetInstanceId(),at,normal,speed));
    }
    void Ko(Player v,Player? by)=>Emit(new(RoomSignal.Knockout,v,by));
    void Back(Player p)=>Emit(new(RoomSignal.Respawn,p));
    void Regen(Player p)=>Emit(new(RoomSignal.Regen,p));
    void Counter(Player by,Player v)=>Emit(new(RoomSignal.Counter,by,v));
    void Threat(Player v,Player by)=>Emit(new(RoomSignal.Threat,v,by));
    void ClearThreat(Player v,Player by)=>Emit(new(RoomSignal.ThreatEnd,v,by));
    void MarkRelease(Ball b,Player by,Player? target,int tier,bool pass,bool counter)
    {
        if (by.IsHuman && recorder.ElapsedMs is long ms)
        {
            string effect=b.IsLob ? "lob" : b.Bend<0 ? "gauche" : b.Bend>0 ? "droite" : counter ? "contre" : "droit";
            GD.Print($"[Geste] {ms} ms | joueur {by.Id} | {(pass ? "passe" : "lancer")} | charge {tier} | {effect} | modèle {b.StudioIndex}");
        }
    }
    string address = "";
    BroadcastPanel info = null!;
    Camera3D wide = null!;
    HalleWarmup? warmup;
    bool space;
    readonly RoomRecorder recorder = new();
    ulong beginAt, emptySince;
    bool started;
    int previousCount = -1;
    public static bool Wanted => Main.Flags.Contains("host") && !Main.VrActive;
    internal static bool Measuring(Player p) => p.Driver is Seat seat && seat.Stature.Measuring;

    // Plusieurs positions peuvent arriver dans le même pas de physique. Le lâcher doit
    // être jugé avec la position et les boutons de SA trame, même si la suivante est déjà là.
    internal readonly record struct PoseFrame(Transform3D Head, Transform3D Left, Transform3D Right, byte Buttons, BodyMeasurements Measures)
    {
        internal static PoseFrame Capture(Player p)
        {
            // Le sol virtuel est arbitré sur le PC, indépendant du suivi physique.
            var down=Vector3.Down*p.FloorY;
            int keys=(p.Grab[0]?1:0) | (p.Grab[1]?2:0) | (p.Modifier[0]?4:0) |
                (p.Modifier[1]?8:0) | (p.HandTracked[0]?16:0) | (p.HandTracked[1]?32:0) | 64 | HoopsFeature;
            return new(p.Head.Translated(down),p.Hands[0].Translated(down),p.Hands[1].Translated(down),
                (byte)keys,BodyMeasurements.Capture(p));
        }
        internal void Write(BinaryWriter w,bool active)
        {
            RoomWire.Pose(w,Head);
            RoomWire.Pose(w,Left);
            RoomWire.Pose(w,Right);
            w.Write((byte)(active?Buttons:0));
            Measures.Write(w);
        }
        internal static PoseFrame Read(BinaryReader r)
        {
            var head = RoomWire.Pose(r);
            var left = RoomWire.Pose(r);
            var right = RoomWire.Pose(r);
            byte buttons = r.ReadByte();
            if (Mathf.Abs(head.Origin.X) > 10 || Mathf.Abs(head.Origin.Z) > 7 ||
                head.Origin.Y is < -.4f or > 3.8f) throw new InvalidDataException();
            return new(head, left, right, buttons, BodyMeasurements.Read(r));
        }
        internal bool Tracked(int hand) => (Buttons & (16 << hand)) != 0 &&
            (hand == 0 ? Left : Right).Origin.DistanceTo(Head.Origin) < 1.65f;
    }

    // Un paquet TCP peut regrouper la pression, la rotation et l'ouverture.
    // Conserver ces transitions sans rejouer la physique des mains plusieurs fois.
    internal sealed class GripFrames
    {
        // 48 poses au maximum, soit plus de 335 ms même à 120 Hz. Elles
        // tiennent dans un paquet RoomWire, avec la vitesse et la rotation.
        const int Capacity=48;
        readonly Queue<(PoseFrame Pose,double When)> frames=new(Capacity);
        double lastReceived=-1;
        internal double SampleTime => lastReceived;

        internal void Clear() => frames.Clear();
        internal void Add(PoseFrame frame,double when=-1)
        {
            if (frames.Count==Capacity) frames.Dequeue();
            frames.Enqueue((frame,when));
        }

        internal void Write(BinaryWriter writer,PoseFrame latest,double when,bool active)
        {
            writer.Write((byte)(active ? frames.Count : 0));
            if (active)
                foreach (var sample in frames)
                {
                    writer.Write(sample.When);
                    sample.Pose.Write(writer,true);
                }
            writer.Write(when);
            latest.Write(writer,active);
        }

        internal PoseFrame Read(BinaryReader reader,bool accept)
        {
            int pending=reader.ReadByte();
            if (pending>Capacity) throw new InvalidDataException();
            PoseFrame latest=default;
            for (int i=0;i<=pending;i++)
            {
                double when=reader.ReadDouble();
                if (!double.IsFinite(when) || when<0 || when<lastReceived)
                    throw new InvalidDataException();
                lastReceived=when;
                latest=PoseFrame.Read(reader);
                if (accept) Add(latest,when);
            }
            return latest;
        }
        internal void Apply(Player p,bool active,double now)
        {
            if (active && p.HeldBall!=null)
            {
                int hand=(int)p.HeldHand;
                // Rejouer uniquement les boutons. L'horloge de chaque pose
                // sert aux délais des poignées, jamais aux règles du match.
                // Sans nouvelle pose ne pas faire vieillir le geste à la place du casque.
                while (frames.Count>0)
                {
                    var (frame,when)=frames.Dequeue();
                    if (!frame.Tracked(hand)) { p.Turn.Cancel(); continue; }
                    p.Turn.SampleGrips(p,frame.Tracked(0) && (frame.Buttons&4)!=0,
                        frame.Tracked(1) && (frame.Buttons&8)!=0,when>=0 ? when : now,-frame.Head.Basis.Z);
                }
            }
            else p.Turn.Cancel();
            frames.Clear();
        }
    }

    // Le même seuil de geste s'applique sur Quest et sur l'hôte. La vitesse
    // vient du lâcher mesuré, pas de l'écart entre deux paquets réseau.
    internal static bool ResolveRelease(Player p, HandSide hand, Vector3 velocity, Vector3 spin, float curve)
    {
        if (!p.HandsActive || p.HeldBall == null || p.HeldHand != hand || !p.HandTracked[(int)hand])
            return false;
        if (p.TryHandOff((HandSide)(1 - (int)hand), velocity)) return true;
        // Exiger les pressions correspondantes avant le lâcher. Le lob et la
        // courbe droite ont tous deux un signe positif.
        if (curve == 0) p.Turn.Cancel();
        if (curve != p.Turn.Amount)
        {
            p.Turn.Cancel();
            return false;
        }
        p.Release(hand, velocity, spin);
        return true;
    }

    sealed class Seat : IPlayerDriver
    {
        internal readonly RoomWire Wire;
        internal Player? Player;
        internal bool Ready;
        internal bool HasHoops;
        readonly RoomHost host;
        internal Seat(RoomHost owner, RoomWire wire) { host = owner; Wire = wire; }
        readonly List<RoomCue> pending=new();
        internal void Enqueue(RoomCue cue)
        {
            if (!HasHoops && cue.Kind is RoomSignal.Basket or RoomSignal.BasketTotal) return;
            // Le paquet le plus lourd reste sous les 8192 octets de RoomWire.
            if (pending.Count>=64 && cue.Kind==RoomSignal.Bounce) return;
            if (pending.Count>=96) pending.RemoveAt(0);
            pending.Add(cue);
        }
        void Snapshot(BinaryWriter w)=>host.WriteState(w,pending);
        internal void SendSnapshot()
        {
            if(Wire.Send(Snapshot)) pending.Clear();
        }
        PoseFrame latest, atRelease;
        readonly GripFrames grips=new();
        internal readonly RoomStature Stature = new();
        bool pass;
        int release = -1;
        float curve;
        Vector3 velocity, spin;

        internal void Input(BinaryReader r)
        {
            latest = grips.Read(r,release<0);
            if (!HasHoops && (latest.Buttons&HoopsFeature)!=0)
            {
                HasHoops=true;
                // À la reconnexion, rétablir les deux compteurs sans rejouer les effets.
                if (host.Game.Match?.Hoops is { } hoops)
                    foreach (var scorer in host.Game.Players)
                        if (scorer.Slot==0 && hoops.Total(scorer.Team)>0)
                            Enqueue(new(RoomSignal.BasketTotal,scorer,Id:(ulong)hoops.Total(scorer.Team)));
            }
            if (Stature.Observe(latest,grips.SampleTime))
                GD.Print($"[Taille] J{Player!.SeatNumber} · yeux {latest.Head.Origin.Y:F3} m · référence {Stature.Reference:F3} m · casque {latest.Measures.Eyes:F3} m");
            bool inputPass=r.ReadBoolean();
            if (release<0) pass |= inputPass;
            int h = r.ReadSByte();
            if (h != -1)
            {
                if (h != 0 && h != 1) throw new InvalidDataException();
                var v=RoomWire.Vector(r,41);
                var s=RoomWire.Vector(r,400);
                float effect=r.ReadInt16()/100f;
                if (effect!=0 && effect!=TurnShot.Lob && Mathf.Abs(effect)!=TurnShot.Side)
                    throw new InvalidDataException();
                if (release<0)
                {
                    atRelease=latest;
                    release=h;
                    velocity=v; spin=s; curve=effect;
                }
            }
            if (!Ready && host.Game.Match!.Binome && Player is { } p)
            {
                p.IsHuman = true;
                host.Game.Match.Occupy(p);
            }
            Ready = true;
        }

        public void Drive(Player p, double delta)
        {
            if (!Ready) return;
            var input = release >= 0 ? atRelease : latest;
            var (head, left, right, buttons, measures) = input;
            measures.Apply(p);
            p.StandingHeight=Stature.Resolve(measures);
            var up=Vector3.Up*p.FloorY;
            head=head.Translated(up); left=left.Translated(up); right=right.Translated(up);
            p.CanUseGate=(buttons&64)!=0 && Time.GetTicksMsec()-Wire.LastRx<350;
            if (p.HeadPos.DistanceSquaredTo(head.Origin) > .49f) p.Teleport(head.Origin);
            p.SetPose(head, left, right, delta);
            p.HandTracked[0] = input.Tracked(0);
            p.HandTracked[1] = input.Tracked(1);
            var phase = MatchDirector.Current?.Phase;
            bool active = (phase is MatchPhase.Playing or MatchPhase.Overtime) && p.HandsActive &&
                Time.GetTicksMsec() - Wire.LastRx < 350;
            p.SetButtons(active && p.HandTracked[0] && (buttons & 1) != 0, active && p.HandTracked[1] && (buttons & 2) != 0,
                active && (buttons & 4) != 0, active && (buttons & 8) != 0);
            grips.Apply(p,active,GameClock.Now);
            if (active && pass && !p.PassToMate()) Enqueue(new(RoomSignal.PassBlocked,p));
            if (release >= 0 && p.HeldBall is { } ball)
            {
                if (!active || !ResolveRelease(p, (HandSide)release, velocity, spin, curve))
                    Enqueue(new(RoomSignal.ShotBlocked,p));
                else if (ball.State == BallState.Flying)
                {
                    if (Main.Flags.Contains("room-test")) GD.Print("[Salle] Tir joueur ",p.Id," courbe ",ball.Bend," poste ",p.Level);
                }
            }
            pass = false;
            release = -1;
        }
    }

    // Entrées puis physique puis diffusion. Un seul instant commun pour
    // le geste, le départ de la balle et les effets vus par les autres casques.
    sealed partial class Emitter : Node
    {
        internal RoomHost Host=null!;
        public override void _PhysicsProcess(double delta)=>Host.SendFrames();
    }
    void SendFrames()
    {
        if (server==null || Game.Match==null) return;
        for(int i=peers.Count-1;i>=0;i--)
        {
            var peer=peers[i];
            if (!peer.Ready) continue;
            try { peer.SendSnapshot(); }
            catch(Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
            {
                Disconnect(peer);
            }
        }
    }

    public override void _Ready()
    {
        BasketHoops.Scored += Basket;
        GameEvents.Caught += Catch;
        GameEvents.Parried += Parry;
        GameEvents.Hit += Hit;
        GameEvents.BallPicked += Pick;
        GameEvents.BallBounced += Bounce;
        GameEvents.KnockedOut += Ko;
        GameEvents.Respawned += Back;
        GameEvents.HeartRegen += Regen;
        GameEvents.CounterHit += Counter;
        GameEvents.ThreatStarted += Threat;
        GameEvents.ThreatEnded += ClearThreat;
        if (Main.Flags.Contains("intercepteur")) GameEvents.BallThrown += MarkRelease;
        bool lan = Main.Flags.Contains("lan");
        ProcessPhysicsPriority = -10;
        AddChild(new Emitter { Host=this, Name="Diffusion", ProcessPhysicsPriority=10 });
        var layer = new CanvasLayer { Layer = 9 };
        AddChild(layer);
        info = new BroadcastPanel { Game = Game };
        layer.AddChild(info);
        info.Duo=Game.Match!.Practice && !Game.Match.Binome && Main.Flags.Contains("duo");
        if (info.Duo) Partners.CopyTo(order,0);
        if (Game.Match.Binome) foreach (var p in Game.Players) Game.Match.Vacate(p);
        wide = new Camera3D { Name = "PlanLarge", Fov = 77, Position = new(-1.35f, 5.2f, 6.89f) };
        AddChild(wide);
        if (Game.Arena is { Station:true } hall)
        {
            var (pos,target,angle)=TvCamera.Panorama(hall.Gallery);
            wide.Position=pos; wide.Fov=angle;
            wide.LookAt(target);
        }
        else wide.LookAt(new(0,.68f,0));
        wide.MakeCurrent();
        info.Wide = true;
        if (Game.Arena?.Station == true && DisplayServer.GetName()!="headless" && !Main.Flags.Contains("room-test"))
        {
            Input.MouseMode=Input.MouseModeEnum.Visible;
            // Seul le duo d'échauffement doit occuper la piste avant le coup
            // d'envoi. BeginSpectacle réaffiche ensuite les joueurs du match.
            foreach (var player in Game.Players) player.Visible=false;
            if (!Game.Match.Binome)
            {
                warmup=new HalleWarmup { Name="Echauffement" };
                AddChild(warmup);
            }
        }
        // Démonstration du régisseur hors réseau, également utilisée par la revue visuelle.
        if (Main.Flags.Contains("warmup-preview"))
        {
            info.Connection="DÉMO";
            return;
        }
        try
        {
            address = lan ? "WI-FI    /    " + string.Join("   ", Dns.GetHostAddresses(Dns.GetHostName()).Where(a =>
                RoomWire.Private(a) && !IPAddress.IsLoopback(a)).OrderByDescending(a => a.GetAddressBytes()[0] == 192)) : "USB";
            server = new TcpListener(lan ? IPAddress.Any : IPAddress.Loopback, RoomWire.Port);
            server.Start(8);
            if (lan)
            {
                try { discovery = new RoomDiscovery(true); }
                catch (Exception e) { GD.PushWarning("[Salle] Découverte indisponible : " + e.Message); }
            }
            GD.Print("[Salle] PC en attente sur le port ", RoomWire.Port);
            GD.Print("[Salle] ",Game.Arena?.Layout.Name,Game.Match.Binome ? " • à deux sans bots" :
                Game.Match.Practice ? " • entraînement libre" : " • match");
        }
        catch (SocketException e)
        {
            info.Connection = "SALLE INDISPONIBLE";
            GD.PrintErr("[Salle] ", e.Message);
            server = null;
        }
    }

    void Read(Seat peer, BinaryReader r)
    {
        if (peer.Player != null) { peer.Input(r); return; }
        if (r.ReadInt32() != RoomWire.Protocol) throw new InvalidDataException();
        bool compact=r.ReadBoolean(), left=r.ReadBoolean();
        int id = (Game.Match!.Binome ? Pair : order).FirstOrDefault(i => !peers.Any(c => c.Player?.Id == i), -1);
        if (id < 0) throw new IOException("Salle complète");
        var p = Game.Players[id];
        peer.Player = p;
        p.Driver = peer;
        // En binôme le poste ne devient jouable qu'à la première pose reçue.
        p.IsHuman = !Game.Match.Binome;
        p.CanUseGate=false;
        if (p.Level!=0) p.ChangeDeck(0,0);
        p.GateCharge=0; p.GateLatched=false; p.OffDeck=false;
        p.Compact = compact;
        p.LeftServe = left;
        p.Arcade = false;
        p.SetButtons(false, false, false, false);
        peer.Wire.Send(w => { w.Write(RoomWire.Protocol); w.Write((byte)id); w.Write((byte)Courts.From(Game.Arena!)); });
        GD.Print($"[Salle] joueur {id} connecté");
    }

    void Disconnect(Seat peer)
    {
        peer.Wire.Dispose();
        peers.Remove(peer);
        if (peer.Player is not { } p || !IsInstanceValid(p)) return;
        p.IsHuman = p.Compact = p.LeftServe = false;
        p.StandingHeight=1.70f;
        Array.Clear(p.GripPressure); Array.Clear(p.IndexPressure);
        p.CanUseGate=true;
        p.SetButtons(false, false, false, false);
        p.HandTracked[0] = p.HandTracked[1] = true;
        if (Game.Match!.Binome)
        {
            p.Driver = null;
            Game.Match.Vacate(p);
            GD.Print($"[Salle] joueur {p.Id} déconnecté, place libre");
            return;
        }
        p.Driver = new BotDriver(p);
        GD.Print($"[Salle] joueur {p.Id} déconnecté, relais par un bot");
    }

    public override void _ExitTree()
    {
        BasketHoops.Scored -= Basket;
        GameEvents.Caught -= Catch;
        GameEvents.Parried -= Parry;
        GameEvents.Hit -= Hit;
        GameEvents.BallPicked -= Pick;
        GameEvents.BallBounced -= Bounce;
        GameEvents.KnockedOut -= Ko;
        GameEvents.Respawned -= Back;
        GameEvents.HeartRegen -= Regen;
        GameEvents.CounterHit -= Counter;
        GameEvents.ThreatStarted -= Threat;
        GameEvents.ThreatEnded -= ClearThreat;
        GameEvents.BallThrown -= MarkRelease;
        discovery?.Dispose();
        recorder.Dispose();
        server?.Stop();
        foreach (var peer in peers) peer.Wire.Dispose();
        peers.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (server == null || Game.Match == null) return;
        discovery?.Poll();
        if (server.Pending())
        {
            var tcp = server.AcceptTcpClient();
            if (peers.Count < 8 && tcp.Client.RemoteEndPoint is IPEndPoint ep && RoomWire.Private(ep.Address))
                peers.Add(new Seat(this, new RoomWire(tcp)));
            else tcp.Dispose();
        }
        for (int i = peers.Count - 1; i >= 0; i--)
        {
            var peer = peers[i];
            try
            {
                peer.Wire.Poll(reader => Read(peer, reader));
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidDataException or ObjectDisposedException)
            {
                Disconnect(peer);
            }
        }
        int count = peers.Count(p => p.Ready);
        if (Game.Match.Binome)
            Game.Match.SyncHoops(peers.All(p => !p.Ready || p.HasHoops));
        // La régie peut lancer le match à partir de la séance libre sans
        // déconnecter les casques. La géométrie change seulement à salle vide.
        var choice=info.TakeChoice();
        if (choice==Key.F6)
            foreach (var peer in peers)
                if (peer.Ready) peer.Stature.Recalibrate();
        if (choice==Key.B && !Game.Match.Binome &&
            peers.All(c => c.Player==null || c.Player.Id is 0 or 2) &&
            (peers.Count==0 || Game.Match.Practice))
        {
            Main.Flags.Add("binome");
            Main.Flags.Add("entrainement");
            Main.Flags.Remove("duo");
            info.Duo=false;
            Opponents.CopyTo(order,0);
            Game.Match.Practice=Game.Match.Binome=true;
            if (warmup!=null) { warmup.Visible=false; warmup.QueueFree(); warmup=null; }
            foreach (var p in Game.Players) if (!p.IsHuman) Game.Match.Vacate(p);
            if (started) Game.Match.StartMatch();
            GD.Print("[Salle] à deux sans bots");
        }
        if (peers.Count==0 && Game.Arena is { Station:true } court)
        {
            CourtId selected=choice switch {
                Key.H=>CourtId.Halle, Key.T=>CourtId.Tribunes, Key.E=>CourtId.Ecluse, Key.F=>CourtId.Forges, Key.Q=>CourtId.Quartier,
                _=>Courts.From(court)
            };
            bool leavePair=Game.Match.Binome && choice is Key.L or Key.M or Key.D or Key.V;
            if (leavePair) { Main.Flags.Remove("binome"); Game.Match.Binome=false; }
            bool free=choice==Key.L || choice!=Key.M && Game.Match.Practice;
            if (free!=Game.Match.Practice)
            {
                if(free) Main.Flags.Add("entrainement"); else Main.Flags.Remove("entrainement");
                Game.Match.Practice=free;
            }
            if (choice is Key.D or Key.V && free || !free && info.Duo)
            {
                info.Duo=free && choice==Key.D;
                if(info.Duo) Main.Flags.Add("duo"); else Main.Flags.Remove("duo");
                (info.Duo ? Partners : Opponents).CopyTo(order,0);
            }
            if (leavePair || Courts.From(court)!=selected || started && choice is Key.L or Key.M)
            {
                Main.SelectedCourt=selected;
                Game.SwitchCourt(GameMode.Spectacle);
                return;
            }
        }
        else if (count>0 && started && Game.Match.Practice && choice==Key.M)
        {
            Main.Flags.Remove("entrainement");
            Main.Flags.Remove("duo");
            Main.Flags.Remove("binome");
            Game.Match.Binome=false;
            Game.Match.Practice=false;
            Game.Match.StartMatch();
            GD.Print("[Salle] passage au match");
        }
        ulong now = Time.GetTicksMsec();
        // Après la sortie du dernier casque, conserver la possibilité de
        // rejoindre sa partie. Libérer ensuite la salle pour le groupe suivant.
        if (count>0 || !started) emptySince=0;
        else if (emptySince==0) emptySince=now;
        else if (now-emptySince>30000 && peers.Count==0)
        {
            Game.SwitchCourt(GameMode.Spectacle);
            return;
        }
        if (count != previousCount)
        {
            info.Count = count;
            info.Connection = address;
            previousCount = count;
        }
        info.Recording = Main.Flags.Contains("room-test") && !Main.Flags.Contains("record-check") ? "" : recorder.Update(count > 0);
        bool pressed = Input.IsKeyPressed(Key.Space);
        if (pressed && !space && started)
        {
            info.Wide = !info.Wide;
            if (info.Wide) wide.MakeCurrent();
            else ShowcaseDirector.Instance!.Tv!.Camera.MakeCurrent();
        }
        space = pressed;
        info.ShowAddress = Input.IsKeyPressed(Key.I);
        if (!started)
        {
            if (count == 0) { beginAt = 0; return; }
            if (beginAt == 0) beginAt = now + 3500;
            if (now < beginAt && count < 4) return;
            if (warmup!=null)
            {
                warmup.Visible=false;
                warmup.QueueFree();
            }
            warmup=null;
            ShowcaseDirector.Instance!.BeginSpectacle();
            Tuning.C.Match.ItemsFromRound = 99;
            started = true;
            info.Wide = false;
            ShowcaseDirector.Instance!.Tv!.Camera.MakeCurrent();
            GD.Print(Game.Match.Binome ? "[Salle] passes et tirs sans bots" :
                Game.Match.Practice ? "[Salle] entraînement libre démarré" : "[Salle] match démarré");
        }
        if (count == 0)
        {
            // Les bots gardent la partie en cours pour une reconnexion.
            info.ShowAddress = true;
        }
        if (count>0 && Game.Match.Phase == MatchPhase.MatchEnd &&
            Game.Match.PhaseTime>=MatchDirector.NextGameSeconds) Game.Match.StartMatch();
    }

    // Capacités négociées dans les bits libres. La taille des deux trames de
    // base reste inchangée et une ancienne version ne reçoit aucun signal inconnu.
    internal const int HoopsFeature=128, HoopsVisible=32;

    void WriteState(BinaryWriter w,List<RoomCue> events)
    {
        var match = Game.Match!;
        w.Write(match.Practice);
        w.Write((byte)match.Phase); w.Write((byte)match.Round); w.Write(match.RoundTime); w.Write(match.PhaseTime);
        for (int i = 0; i < 2; i++)
        {
            w.Write((byte)match.RoundsWon[i]);
            if (match.Practice) { w.Write(match.RoundKo[i]); w.Write(match.RoundCatches[i]); }
            else w.Write((byte)match.RoundKo[i]);
        }
        w.Write((sbyte)(match.LastRoundWinner.HasValue?(int)match.LastRoundWinner.Value:-1));
        w.Write((sbyte)(match.MatchWinner.HasValue?(int)match.MatchWinner.Value:-1));
        foreach (var p in Game.Players)
        {
            RoomWire.Pose(w, p.Head); RoomWire.Pose(w, p.Hands[0]); RoomWire.Pose(w, p.Hands[1]);
            w.Write((byte)((p.Level>0 ? 1:0) | (p.GateLatched?2:0) | (p.GateBusy?4:0) |
                (p.OffDeck?8:0) | (p.Invulnerable?16:0) | (match.Hoops!=null ? HoopsVisible:0)));
            w.Write((byte)Mathf.RoundToInt(Mathf.Clamp(p.GateCharge,0,1)*255));
            w.Write((byte)p.Hearts); w.Write((byte)p.Position); w.Write((byte)p.HandsState);
            w.Write(p.Armed); w.Write((byte)p.ChargeTier); w.Write((sbyte)(p.LockTarget?.Id ?? -1)); w.Write(p.LockBlocked);
            w.Write(p.CatchReady01);
            w.Write((byte)Mathf.RoundToInt(p.Charge01 * 255));
            w.Write(p.IsHuman);
            w.Write((byte)((p.Grab[0]?1:0) | (p.Grab[1]?2:0) | (p.Modifier[0]?4:0) | (p.Modifier[1]?8:0) |
                        (p.HandTracked[0]?16:0) | (p.HandTracked[1]?32:0)));
            BodyMeasurements.Capture(p).Write(w);
            w.Write((sbyte)(p.CounterTarget?.Id ?? -1));
            w.Write((ushort)Mathf.RoundToInt(match.RespawnIn(p)*1000));
            w.Write((ushort)Mathf.RoundToInt(p.StunLeft*1000));
            w.Write(match.IsAbsent(p));
        }
        int n = 0;
        foreach (var b in Ball.All) if (!b.IsQueuedForDeletion()) n++;
        w.Write((byte)n);
        foreach (var b in Ball.All)
        {
            if (b.IsQueuedForDeletion()) continue;
            w.Write(b.GetInstanceId()); w.Write((byte)b.Kind); w.Write(b.StudioIndex); w.Write((byte)b.State);
            RoomWire.Vector(w, b.GlobalPosition); RoomWire.Vector(w, b.Velocity);
            w.Write((sbyte)(b.Holder?.Id ?? -1)); w.Write((byte)b.HolderHand);
            w.Write((sbyte)(b.LastThrower?.Id ?? -1)); w.Write((sbyte)(b.Target?.Id ?? -1));
            w.Write((byte)b.Tier); w.Write(b.IsPass); w.Write(b.IsCounter);
            w.Write((short)Mathf.RoundToInt(b.Bend*1000));
            w.Write(b.IsLob);
            // Durées relatives pour les horloges indépendantes des casques.
            int reserved=b.ReservedFor==null || !b.IsFree ? 0 :
                Mathf.Clamp(Mathf.CeilToInt((float)(b.ReservedUntil-GameClock.Now)*1000),0,65535);
            w.Write((sbyte)(reserved>0?b.ReservedFor!.Id:-1));
            if (reserved>0) w.Write((ushort)reserved);
            if (b.Holder!=null) w.Write((ushort)Mathf.Clamp((int)((GameClock.Now-b.HeldSince)*1000),0,65535));
        }
        w.Write((byte)events.Count);
        foreach (var ev in events) ev.Write(w);
    }
}
