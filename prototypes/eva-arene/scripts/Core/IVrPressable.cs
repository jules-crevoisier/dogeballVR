namespace EvaArene;

/// <summary>
/// Bouton 3D cliquable (menus, tuto). Convention : un Area3D (couche 64) dont le script implémente cette interface.
/// Le pointeur VR (lot VR : rayon de la main droite + gâchette) et la souris en mode PC appellent Hover/Press.
/// </summary>
public interface IVrPressable
{
    void Hover(bool on);
    void Press();
}
