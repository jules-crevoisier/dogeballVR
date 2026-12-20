namespace EvaArene;

/// <summary>
/// Ce qui « joue » un <see cref="Player"/> : le casque (VrDriver, lot VR), un bot (BotDriver, lot Bots) ou un test.
/// Appelé par Player au début de chaque _PhysicsProcess. Le pilote écrit la pose (SetPose), les boutons (SetButtons)
/// et appelle Player.Release(...) à l'instant du lâcher (le pilote VR le détecte avec le modèle du prototype Lancer).
/// Le pilote ne décide jamais d'une règle : armer, verrouiller, charger, attraper, toucher, tout est jugé par Player/Ball.
/// </summary>
public interface IPlayerDriver
{
    void Drive(Player player, double delta);
}
