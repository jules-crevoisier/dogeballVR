using Godot;

namespace EvaArene;

/// <summary>
/// Moments « waouh » du FxDirector : étoile d'impact, flash blanc de hit-stop, attrape parfaite, contre, KO.
/// Présentation seule. Pas de gel de caméra (malaise VR) : le hit-stop gèle la balle (BallFx.Freeze) et flashe balle + avatar touchés.
/// Pas de Engine.TimeScale : il ralentirait aussi les règles et les joueurs ; le « ralenti » du KO/contre est donc propre aux FX (durées longues).
/// Particules CPU < 64 par effet, matériaux non éclairés, aucune lumière.
/// </summary>
public partial class FxDirector
{
    public int KoMomentCount, PerfectMomentCount, CounterMomentCount, FlashCount;

    /// <summary>Étoile radiale à la couleur du lanceur, billboard, qui grossit en 0,25 s.</summary>
    void ImpactStar(Vector3 at, Color c)
    {
        var n = Spawn(at, Tuning.C.Feel.ImpactRingSeconds + 0.05f);
        var mat = FxKit.Additive(Colors.White.Lerp(c, 0.5f), null, true);
        var mi = new MeshInstance3D { Mesh = FxKit.Star(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        n.AddChild(mi);
        float size = Tuning.C.Feel.ImpactStarSize, flash = FxKit.Flash;
        n.Tick = (nd, k) =>
        {
            nd.Scale = Vector3.One * size * Mathf.Lerp(0.3f, 1f, 1f - (1f - k) * (1f - k));
            mat.AlbedoColor = new Color(mat.AlbedoColor.R, mat.AlbedoColor.G, mat.AlbedoColor.B, (1f - k) * flash);
            mi.Rotation = new Vector3(0, 0, k * 0.6f);
        };
    }

    /// <summary>Coque blanche qui suit une cible pendant la durée du hit-stop puis disparaît (le matériau de la cible n'est pas modifié).</summary>
    void FlashShell(Node3D target, Vector3 offset, float radius, float seconds)
    {
        FlashCount++;
        var n = Spawn(target.GlobalPosition + offset, seconds);
        var mat = FxKit.Additive(Colors.White);
        n.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 12, Rings = 6 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        float flash = FxKit.Flash;
        n.Tick = (nd, k) =>
        {
            if (IsInstanceValid(target)) nd.GlobalPosition = target.GlobalPosition + offset;
            mat.AlbedoColor = new Color(1, 1, 1, (1f - k) * 0.85f * flash);
        };
    }

    void HitFlash(Player victim, Ball ball)
    {
        float s = Mathf.Max(0.05f, Tuning.C.Feel.HitstopMs / 1000f);
        if (IsInstanceValid(ball)) FlashShell(ball, Vector3.Zero, 0.2f, s);
        if (IsInstanceValid(victim)) FlashShell(victim, victim.Torso - victim.GlobalPosition, 0.42f, s);
    }

    /// <summary>Texte monde court (au point donné), qui monte et s'efface.</summary>
    /// <summary>Distance sous laquelle un effet né près du joueur casque est réduit (il le verrait à bout portant, plein champ).</summary>
    const float ViewerNear = 2.5f;

    /// <summary>Vrai si <paramref name="at"/> est à moins de <see cref="ViewerNear"/> de la tête du joueur casque.</summary>
    static bool NearViewer(Vector3 at)
    {
        foreach (var p in Player.All) if (IsViewer(p) && p.HeadPos.DistanceTo(at) < ViewerNear) return true;
        return false;
    }

    /// <summary>Joueur qui « porte le casque » : humain, ou joueur filmé par la vue casque simulée.</summary>
    static bool IsViewer(Player p) => p.IsHuman || p == HeadsetCam.Viewer;

    FxNode WorldText(string text, Color color, Vector3 at, float seconds, float size)
    {
        // Texte monde trop près du joueur casque : repoussé à 2,5 m devant son regard, sinon il remplit tout le champ.
        foreach (var hp in Player.All)
            if (IsViewer(hp) && hp.HeadPos.DistanceTo(at) < ViewerNear)
            {
                // Devant la caméra active (sinon le regard) : sur le côté, le texte sortait du champ.
                var cam = GetViewport()?.GetCamera3D();
                var o = cam != null ? cam.GlobalPosition : hp.HeadPos;
                var d = cam != null ? -cam.GlobalTransform.Basis.Z : hp.Gaze; d.Y = 0;
                d = d.LengthSquared() < 0.01f ? Vector3.Forward : d.Normalized();
                at = o + d * ViewerNear + Vector3.Up * 0.4f;
                size *= 0.6f;
                break;
            }
        var n = Spawn(at, seconds);
        var l = FxKit.MakeLabel(text, color, 96, 0.004f * size, 24);
        l.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        l.NoDepthTest = true; l.RenderPriority = 40; l.OutlineRenderPriority = 39;
        n.AddChild(l);
        n.Tick = (nd, k) =>
        {
            nd.Scale = Vector3.One * (k < 0.2f ? Mathf.Lerp(0.4f, 1.1f, k / 0.2f) : 1f);
            nd.Position += Vector3.Up * 0.4f * (float)GetProcessDeltaTime();
            float a = k > 0.6f ? 1f - (k - 0.6f) / 0.4f : 1f;
            l.Modulate = new Color(color, a);
            l.OutlineModulate = new Color(0.03f, 0.03f, 0.05f, a);
        };
        return n;
    }

    /// <summary>Attrape parfaite : onde blanche + éclat doré autour de la main, texte monde « PARFAIT ! ».</summary>
    void PerfectMoment(Player p, Ball b)
    {
        PerfectMomentCount++;
        var at = IsInstanceValid(b) ? p.HandPos(b.HolderHand) : p.Torso;
        var gold = new Color(1f, 0.82f, 0.2f);
        if (Arena.Current?.Station==true)
        {
            SparksAt(at,gold,.67f,true);
            return;
        }
        if (IsViewer(p) || NearViewer(at))
        {
            // Vu de l'intérieur du casque : l'effet naît dans les mains, à 40 cm des yeux. Petit et bref, sinon il bouche toute la vue
            // (le bandeau « PARFAIT ! » posé plus loin suffit au joueur).
            Wave(at, Colors.White, 0.05f, 0.45f, 0.25f);
            Burst(at, gold, 14, 0.5f, 0.05f, 1.2f, 3f, 0.6f);
            return;
        }
        Wave(at, Colors.White, 0.2f, 2.2f, 0.35f);
        Wave(at, gold, 0.1f, 1.4f, 0.5f);
        Burst(at, gold, 40, 0.8f, 0.14f, 1.5f, 5f, 1f);
        if (Arena.Current?.Station != true)
            WorldText("PARFAIT !", gold, at + Vector3.Up * 0.35f, 1f, 1f);
    }

    /// <summary>Contre : traînée épaisse sur la balle renvoyée (particules continues sur la balle, 1,2 s) et flash sur la victime.</summary>
    void CounterMoment(Player by, Player victim)
    {
        CounterMomentCount++;
        var c = FxKit.TeamColor(by.Team);
        if (Arena.Current?.Station==true)
        {
            if (IsInstanceValid(victim)) SparksAt(victim.Torso,c,.82f);
            return;
        }
        Ball? ball = null;
        foreach (var b in Ball.All) if (IsInstanceValid(b) && b.LastThrower == by) { ball = b; break; }
        if (ball != null)
        {
            var n = Spawn(ball.GlobalPosition, 1.2f);
            var p = FxKit.Particles(48, 0.5f, Colors.White, c, 0.45f, false, 0f, 0.4f);
            n.AddChild(p);
            p.Emitting = true;
            var target = ball;
            n.Tick = (nd, k) => { if (IsInstanceValid(target)) nd.GlobalPosition = target.GlobalPosition; else p.Emitting = false; };
        }
        if (IsInstanceValid(victim)) { FlashShell(victim, victim.Torso - victim.GlobalPosition, 0.42f, 0.12f); Wave(victim.HeadPos, c, 0.3f, NearViewer(victim.HeadPos) || IsViewer(victim) ? 0.6f : 2f, 0.5f); }
    }

    /// <summary>KO : confettis (< 64) aux couleurs de l'équipe adverse, silhouette fantôme qui monte, texte « KO ! ». Le son de foule est dans AudioDirector.</summary>
    void KoMoment(Player victim, Color color)
    {
        KoMomentCount++;
        if (Arena.Current?.Station==true)
        {
            SparksAt(victim.Torso,color,1.32f);
            Wave(new Vector3(victim.HeadPos.X,victim.FloorY+.022f,victim.HeadPos.Z),
                new Color("ffc153"),.17f,1.29f,.42f,true);
            return;
        }
        int count = Mathf.Min(63, Mathf.Max(8, (int)(Tuning.C.Feel.ConfettiCount * FxKit.Flash)));
        var at = victim.HeadPos;
        var n = Spawn(at, 1.6f);
        var p = FxKit.Particles(count, 1.4f, Colors.White.Lerp(color, 0.2f), Colors.White.Lerp(color, 0.7f), 0.12f, true, 3f, 7f, 180f, new Vector3(0, -4f, 0));
        n.AddChild(p); p.Emitting = true;
        Burst(at, Colors.White, 16, 0.6f, 0.2f, 2f, 6f);
        float secs = Tuning.C.Feel.KoGhostSeconds;
        var g = Spawn(victim.GlobalPosition, secs);
        var mat = FxKit.Additive(Colors.White.Lerp(color, 0.3f));
        g.AddChild(new MeshInstance3D { Position = new Vector3(0, 0.9f, 0), Mesh = new CapsuleMesh { Radius = 0.25f, Height = 1.7f, RadialSegments = 10, Rings = 4 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        float flash = FxKit.Flash;
        var start = g.GlobalPosition;
        g.Tick = (nd, k) => { nd.GlobalPosition = start + Vector3.Up * 1.2f * k; mat.AlbedoColor = new Color(color.R, color.G, color.B, (1f - k) * 0.45f * flash); };
        if (Arena.Current?.Station != true)
            WorldText("KO !", Colors.White.Lerp(color, 0.3f), at + Vector3.Up * 0.5f, 1.3f, 1.6f);
    }
}
