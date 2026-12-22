# Dogeball VR • Arènes

## Tester sur le PC

Ouvrir **Arenes.html**. La visite est autonome, y compris les modèles, le ballon, les robots et les effets audio. Le son démarre coupé. En l’absence de WebGL 2, les points de vue utilisent les rendus du dossier **vues**.

- Les touches **1**, **2** et **3** changent d’arène. Un glisser fait tourner la maquette ou oriente le regard dans une vue joueur. La molette règle le zoom.
- **Téléporteurs** ou **T** révèle les disques. Un clic sur la flèche montre la vue à l’autre bout. Le bouton de retour refait le trajet. Le regard est replacé vers le terrain à chaque arrivée.
- Les boutons du bas proposent 20 cadrages au total. **Réception** place les yeux à 1,65 m du sol, au niveau du joueur turquoise.
- Le bouton de tir affiche le prochain tracé. Appuyer à plusieurs reprises sur **Espace** pour essayer les trois tirs. **H** masque ou réaffiche les commandes.
- **Défi relance** lance un exercice seul contre un lanceur automatique. Servir avec Espace et attendre que le curseur entre dans la zone verte. Maintenir à ce moment pour intercepter. Une fois la balle captée, changer le retour avec **←** ou **→** ou faire glisser le bouton latéralement. Relâcher pour lancer. Viser trois échanges. **Échap** quitte le défi.

## Trois situations à essayer

| Terrain | Action à regarder | Risque de jeu à vérifier sur casque |
| --- | --- | --- |
| Minuit Express | Depuis Réception, comparer la courbe cachée par le pont au lob qui passe 3,30 m au-dessus du quai. L’accès haut fait changer de côté de la passerelle. | Un tir qui réapparaît tard doit rester lisible à l’oreille. Tester le temps disponible après la dernière occultation. |
| La Corniche | Regarder depuis le belvédère opposé. Le passeur au sol peut attaquer le toit à 2,97 m ou longer les arcades à couvert. | Vérifier que les murets protègent en position basse et que les avant-bras dépassent pour une interception. |
| Le Barrage | Prendre le même duel par-dessous, au-dessus ou à l’extérieur de la plateforme à 2,85 m. Les deux sorties hautes donnent sur la même crête. | Empêcher les arrivées l’une dans l’autre et éviter que deux défenseurs puissent verrouiller les deux entrées. |

## Trois règles à prototyper ensuite sur Quest

1. **Feinte au bras.** Garder l’index enfoncé, armer le bras et interrompre le geste. Le défenseur voit le mouvement de la main adverse. Une parade déclenchée trop tôt laisse une courte ouverture au vrai tir. Aucune nouvelle touche.
2. **Passe de volée.** Une passe attrapée puis relâchée aussitôt conserve sa charge. Le partenaire peut la couper à angle droit pour finir le point. En cas d’attente, la balle reste jouable à sa vitesse habituelle. Le duo doit pouvoir s’entraîner sans bots.
3. **Interception au portail.** À la sortie, l’anneau du plateau d’arrivée annonce brièvement la couleur de l’équipe. Le partenaire peut lui envoyer une balle avant sa réapparition. La réception manuelle reste nécessaire. En régie, cadrer le départ de la passe et l’arrivée dans le même plan.

## Périmètre de cette livraison

Maquettes 3D à l’échelle et exercice de timing sur PC. Les tirs suivent des courbes préparées. Les déplacements sont des changements de point de vue. Les modèles des joueurs et de la balle viennent du projet. Les animations du décor sont appliquées par la visite Three.js. Le film est un rendu de 24 s de cette visite.

Pour passer au match VR, il reste à installer les collisions et la navigation du jeu, synchroniser les téléportations et les hauteurs sur le serveur, tester les sorties occupées, la cohabitation des joueurs sur une même surface physique et les performances sur deux Quest. La maquette ne gère pas les déplacements physiques et n’est pas un guide de circulation pour la salle.

## Sources

Les modèles de terrain au format .blend et .glb ainsi que les mesures en .json se trouvent dans **modeles**. Les coordonnées de conception sont celles de Blender, avec Z vers le haut et des mètres. La conversion pour Three.js est (x, z, −y). Les poses et l’animation de la balle sont ajoutées par la visite.

Dans le projet dogeballVR, les sources se trouvent sous **design/terrains/3d**. Pour reconstruire, utiliser Blender 4.3 et les générateurs Python de chaque terrain. Minuit Express cible le dossier de travail Dogeball-Studio/Court/Arenes3D/modeles dans Documents. Les deux autres acceptent le dossier de sortie après --.

Avec Node 22, three 0.170.0 et esbuild 0.24.2 disponibles, exécuter `node compiler.cjs <dossier contenant modeles>`. La compilation utilise les éléments du jeu sous assets. La variable ARENA_OUT désigne le dossier de sortie, ARENA_BUILD un dossier temporaire. Les scripts de vérification et de film nécessitent Playwright, Chrome et, pour le film, FFmpeg.

- `trajectoires.cjs` échantillonne chaque courbe en 421 points et mesure la distance entre une sphère de rayon 14,5 cm et les triangles statiques proches. Ce contrôle ne remplace pas le moteur physique du jeu.
- `verifier.cjs views` génère les 20 rendus. `verifier.cjs test` contrôle les hauteurs des 12 changements de point de vue, un échec, la reprise, la sélection d’un renvoi et les trois réussites par terrain.
- `film.cjs` génère Arenes.mp4 depuis la visionneuse.

