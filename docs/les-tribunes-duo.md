# Les Tribunes · Entraînement à deux

Sur le PC, ouvrir une seule régie avec `Entrainement-a-deux.cmd`. Sur chaque Quest, choisir **Salle PC** sur le même Wi-Fi. Le jeu reste autonome une fois le câble débranché. Les deux versions doivent prendre en charge les paniers pour que la régie les active.

## Premier échange

1. Une seule balle est mise en jeu. Le premier joueur appuie sur **A** pour faire une passe. L’autre tend la main et serre la gâchette de l’index.
2. Pour tirer au panier, garder l’index serré, viser le cercle avec le regard et tenir les deux poignées sous les majeurs. Attendre l’indication **Panier · vise le cercle**. Lancer en relâchant l’index. Un geste trop décalé peut manquer le cercle.
3. La balle doit traverser l’anneau en descendant. Une passe directe dans le panier ne compte pas. Une balle qui marque perd sa puissance dans le filet.
4. Pour tirer sur le partenaire, relâcher les deux poignées et lancer normalement. Une poignée seule produit une courbe de son côté. Une croix blanche marque une touche validée, une double croix dorée signale un K.O.

Le score du haut compte les paniers. La seconde ligne compte les K.O. Les deux joueurs peuvent marquer dans chaque panier. Les paniers disparaissent en match.

## Trois défis à essayer avec les règles actuelles

- **Une-deux**. Faire deux passes puis marquer sans que la balle touche le sol. Changer de tireur à chaque panier.
- **Premier à cinq**. Alterner les tirs. Le premier à cinq paniers gagne. Tenter ensuite depuis la tribune.
- **Tir ou passe**. Le porteur peut viser le panier, faire une passe ou tirer sur son partenaire. Le défenseur choisit de se placer pour l’échange ou de parer.

Ces défis se jouent entre vous. Seuls les paniers et les K.O. ont un compteur automatique.

## Pour vérifier la version

Le banc `tools/Verifier-Salle.ps1 -Essai libre -Binome -Paniers -Intercepteur -Images Regie` crée une régie isolée et deux clients locaux. Il vérifie l’échange, le panier, les scores et le retour au match. Les réglages de confort et la fluidité demandent encore un essai à deux dans les casques.
