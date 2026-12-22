namespace EvaArene;

// Une référence par connexion, en mètres depuis le sol du joueur.
// Les positions des trois capteurs restent celles de la trame réseau.
internal sealed class RoomStature
{
    EyeHeight sample = new();
    double previous = -1;
    internal float Reference { get; private set; }
    internal bool Measuring { get; private set; }

    internal void Recalibrate()
    {
        sample = new EyeHeight();
        previous = -1;
        Measuring = true;
    }

    // Traiter uniquement les poses nouvelles, sans recompter une pose rejouée
    // côté serveur. Un casque posé ou en pause ne calibre pas l'avatar.
    internal bool Observe(RoomHost.PoseFrame frame, double when)
    {
        if (when <= previous) return false;
        double gap = previous < 0 ? 0 : when - previous;
        previous = when;
        if (gap > .18 || !frame.Tracked(0) && !frame.Tracked(1) ||
            frame.Head.Origin.Y > frame.Measures.Eyes + .12f)
        {
            sample.Update(float.NaN, 0);
            return false;
        }
        // Pendant un recalage demandé, conserver le gabarit précédent tant que
        // la tête n'est pas stable. En jeu, une flexion ne le réduit jamais.
        sample.Update(frame.Head.Origin.Y, (float)gap);
        if (!sample.Calibrated || !Measuring && sample.Value == Reference) return false;
        if (Reference == 0 && !Measuring && sample.Value < frame.Measures.Eyes - .24f)
            return false; // arrivée accroupie, attendre le redressement
        Measuring = false;
        Reference = sample.Value;
        return true;
    }

    internal float Resolve(BodyMeasurements packet) => Reference > 0 ? Reference : packet.Eyes;
}
