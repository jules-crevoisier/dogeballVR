using System;
using System.Collections.Generic;
using Godot;

namespace LancerVR;

/// <summary>
/// Tableau de réglages à portée de main (à droite du joueur) : on appuie sur les boutons du bout de l'index.
/// Chaque ligne change un réglage de <see cref="Tuning"/> en direct, pour comparer les sensations au casque.
/// </summary>
public partial class TuningPanel : Node3D
{
    sealed class Row
    {
        public Label3D Value = null!;
        public Func<string> Text = null!;
    }

    sealed class Key
    {
        public Node3D Node = null!;
        public MeshInstance3D Mesh = null!;
        public Action Act = null!;
        public Row Row = null!;
        public double LitUntil;
    }

    readonly List<Row> rows = new();
    readonly List<Key> keys = new();
    readonly Dictionary<VrHand, double> cooldown = new();
    readonly Dictionary<VrHand, Vector3> lastTip = new();
    StandardMaterial3D keyMat = null!, keyLit = null!;
    /// <summary>Un réglage a changé : texte de sa ligne (montré sur le tableau des mesures).</summary>
    public event Action<string>? Changed;

    static readonly Vector3 KeySize = new(0.08f, 0.06f, 0.025f);

    public override void _Ready()
    {
        keyMat = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.13f, 0.15f), Roughness = 0.4f, Metallic = 0.3f };
        keyLit = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.9f, 1f), EmissionEnabled = true, Emission = new Color(0.25f, 0.9f, 1f), EmissionEnergyMultiplier = 1.2f };

        var board = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.74f, 0.66f, 0.02f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.88f, 0.9f), Roughness = 0.8f },
            Position = new Vector3(0, 0, -0.012f),
        };
        AddChild(board);
        AddChild(Text("RÉGLAGES : appuie du bout du doigt", new Vector3(0, 0.29f, 0.002f), 20, new Color(0.1f, 0.11f, 0.13f)));

        AddRow(0.2f, () => $"Puissance ×{Tuning.Multiplier:0.00}",
            () => Tuning.Multiplier = Mathf.Max(0.6f, Tuning.Multiplier - 0.1f),
            () => Tuning.Multiplier = Mathf.Min(2.5f, Tuning.Multiplier + 0.1f));
        AddRow(0.12f, () => Tuning.Method switch { 1 => "Calcul : pic de vitesse", 2 => "Calcul : vitesse du casque", _ => $"Calcul : régression {Tuning.RegressionMs:0} ms" },
            () => Tuning.Method = (Tuning.Method + 2) % 3,
            () => Tuning.Method = (Tuning.Method + 1) % 3);
        AddRow(0.04f, () => Tuning.ReleaseDrop > 0f ? $"Lâcher : chute de {Tuning.ReleaseDrop * 100:0} %" : "Lâcher : main ouverte",
            () => Tuning.ReleaseDrop = Mathf.Max(0f, Tuning.ReleaseDrop - 0.1f),
            () => Tuning.ReleaseDrop = Mathf.Min(0.4f, Tuning.ReleaseDrop + 0.1f));
        AddRow(-0.04f, () => $"Aide à la visée {Tuning.AimAssist * 100:0} %",
            () => Tuning.AimAssist = Mathf.Max(0f, Tuning.AimAssist - 0.25f),
            () => Tuning.AimAssist = Mathf.Min(1f, Tuning.AimAssist + 0.25f));
        AddRow(-0.12f, () => Tuning.PartnerPasses switch { 1 => "Passes reçues : variées", 2 => "Passes reçues : en cloche", _ => "Passes reçues : droites" },
            () => Tuning.PartnerPasses = (Tuning.PartnerPasses + 2) % 3,
            () => Tuning.PartnerPasses = (Tuning.PartnerPasses + 1) % 3);
        // Vitesse des passes du partenaire : 7 m/s pour apprendre, 12 à 20 m/s pour un vrai tir de dodgeball.
        AddRow(-0.2f, () => $"Passes reçues à {Tuning.PartnerSpeed * 3.6f:0} km/h",
            () => Tuning.PartnerSpeed = Mathf.Max(4f, Tuning.PartnerSpeed - 1f),
            () => Tuning.PartnerSpeed = Mathf.Min(20f, Tuning.PartnerSpeed + 1f));
        Refresh();
    }

    void AddRow(float y, Func<string> text, Action minus, Action plus)
    {
        var row = new Row { Text = text, Value = Text("", new Vector3(-0.1f, y, 0.002f), 19, new Color(0.08f, 0.09f, 0.1f)) };
        AddChild(row.Value);
        rows.Add(row);
        AddKey("-", new Vector3(0.2f, y, 0.0125f), minus, row);
        AddKey("+", new Vector3(0.29f, y, 0.0125f), plus, row);
    }

    void AddKey(string label, Vector3 pos, Action act, Row row)
    {
        var node = new Node3D { Position = pos };
        var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = KeySize }, MaterialOverride = keyMat };
        node.AddChild(mesh);
        node.AddChild(Text(label, new Vector3(0, 0, KeySize.Z / 2f + 0.001f), 28, Colors.White));
        AddChild(node);
        // La première touche s'allume 0,1 s au départ : son matériau est compilé avant le premier vrai appui (pas d'à-coup).
        keys.Add(new Key { Node = node, Mesh = mesh, Act = act, Row = row, LitUntil = keys.Count == 0 ? 0.1 : 0 });
    }

    static Label3D Text(string text, Vector3 pos, int size, Color color) => new()
    {
        Text = text, Position = pos, FontSize = size, PixelSize = 0.0011f, Modulate = color, OutlineSize = 0,
        Shaded = false, DoubleSided = false, HorizontalAlignment = HorizontalAlignment.Center,
    };

    void Refresh()
    {
        foreach (var r in rows) r.Value.Text = r.Text();
    }

    /// <summary>
    /// Appelé à chaque image avec les mains : un bout d'index qui entre dans un bouton par devant l'actionne.
    /// Un doigt qui arrive par le côté ou par derrière (main qui passe en lançant), ou qui reste dedans, n'appuie pas.
    /// </summary>
    public void Poke(VrHand[] hands, double now)
    {
        foreach (var k in keys)
        {
            var m = now < k.LitUntil ? keyLit : keyMat;
            if (k.Mesh.MaterialOverride != m) k.Mesh.MaterialOverride = m;
        }
        foreach (var hand in hands)
        {
            var tip = hand.IndexTip;
            bool hadPrev = lastTip.TryGetValue(hand, out var prevTip);
            lastTip[hand] = tip;
            if (!hand.Visible || hand.Held != null || !hadPrev) continue;
            if (cooldown.TryGetValue(hand, out var until) && now < until) continue;
            foreach (var k in keys)
            {
                var local = k.Node.ToLocal(tip);
                if (Mathf.Abs(local.X) > KeySize.X / 2f + 0.01f || Mathf.Abs(local.Y) > KeySize.Y / 2f + 0.01f) continue;
                if (local.Z > KeySize.Z / 2f + 0.012f || local.Z < -0.06f) continue;
                if (k.Node.ToLocal(prevTip).Z <= KeySize.Z / 2f + 0.012f) continue; // pas entré par devant
                k.Act();
                k.LitUntil = now + 0.2;
                cooldown[hand] = now + 0.4;
                hand.Pulse(0.3f, 0.03f);
                Lancer.Instance?.PlayAt(Sfx.Click, k.Node.GlobalPosition, -6f);
                Refresh();
                Changed?.Invoke(k.Row.Value.Text);
                break;
            }
        }
    }
}
