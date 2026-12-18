# Bac à sable des contrôles VR

Application à part dans le casque : **Dogeball Bac à sable** (`fr.eva.dogeballvr.bacasable`).
Elle s'installe à côté du jeu et de l'Essai maison, sans PC hôte, sans bots ni manches.
On y essaie un geste à la fois, et un tableau dit ce que le jeu a mesuré et décidé.

## Installer

Dans GitHub, onglet **Actions**, ouvrir un run **Build Quest** de la PR.
L'artifact **DogeballVR-quest-debug** contient trois APK.
Le bac à sable est `DogeballVR-quest-bac-a-sable.apk`.

Pour l'installer :

```
adb install -r DogeballVR-quest-bac-a-sable.apk
```

Dans le casque, l'application est dans **Bibliothèque > Sources inconnues**.

## Se placer

Mets-toi au milieu d'un espace libre d'environ 2 m × 2 m.

- Tu restes sur le **rond turquoise** au sol, tu ne marches pas.
- Le jeu se cale sur ta tête au lancement. Pour le recaler, maintiens le bouton Meta.
- Le **menu** est à ta gauche, le **tableau des mesures** à ta droite.

## Boutons

| Bouton | Effet |
|---|---|
| **Grip** (majeur) | Prendre et tenir la balle. Lâcher en fin de geste pour lancer. |
| **Gâchette** (index) | Prendre comme le grip (prise facile). Sur un bouton du menu : choisir. |
| **A / X** | Choisir dans le menu. |

- Le rayon orange n'apparaît que lorsque la manette vise le menu.
- Le rayon vert relie la main à une balle lente qu'on vise : un appui la fait venir dans la main.
- Une aide écrite au-dessus de chaque manette dit ce que fait le bouton à cet instant.

## Exercices

| N° | Exercice | Ce qu'on essaie | Ce que montre le tableau |
|---|---|---|---|
| 1 | Ramasser | Balle à portée prise main fermée. Balle au sol visée puis tirée jusqu'à la main. | La balle visée et sa distance. La balle à portée. |
| 2 | Lancer | Prendre sur un socle, lancer sur la cible à 7 m. La balle revient seule. | Vitesse de la main, vitesse de la balle (×1,4), angle de départ, écart au centre. |
| 3 | Effet | Coup de poignet sec : la balle part d'un côté puis revient autour du pilier. | Rotation du poignet comparée au seuil de 2,2 rad/s, sens de la courbe. |
| 4 | Cloche | Bras qui monte franchement : par-dessus le mur, dans l'anneau au sol. | Pente comparée au seuil de 32°, montée comparée à 3,5 m/s. |
| 5 | Attraper | Le lanceur prévient (anneau jaune puis rouge, deux bips). Fermer la main juste avant l'arrivée. | Avance du grip en ms. Fenêtre de 350 ms, parfaite sous 150 ms. Pour une balle manquée : distance de la main et grip trop tôt ou trop tard. |
| 6 | Parade | Main vide et ouverte devant le visage : la balle est déviée. | Pour chaque main : « EN GARDE » ou pourquoi elle ne l'est pas. |
| 7 | Palier | La passe d'un allié donne le palier 1. Une attrape parfaite ajoute un palier. | Le palier de la balle en main et celui du lancer. |
| 8 | Lift | S'accroupir 1 s sur le rond : on monte de 1,6 m pour 6 s. Un lancer d'en haut gagne un palier. | Hauteur de la tête, taille debout retenue, seuil, jauge d'accroupi, état. |
| 9 | Cœurs | Se faire toucher : un cœur de moins par touche, KO, retour des cœurs 3 s plus tard. | Les cœurs. Les mêmes sont au dos de la main gauche. |
| 10 | Vibrations | Chaque vibration du match, sur une main ou les deux. | La force réglée (opérateur EVA × joueur). |

Dans « Ramasser », le bouton **Prise facile** bascule entre deux modes :

- la prise de l'Essai maison : gâchette, balle lente prise main fermée, balle tirée à distance ;
- la prise du match : grip seul, au bon moment.

## Ce qui sert pour régler le jeu

Note le texte du tableau quand un geste ne fait pas ce que tu attendais. Par exemple : « poignet 1,8 rad/s → pas d'effet » alors que tu as tourné le poignet. On règle alors les seuils avec ces chiffres.

Le jeu les écrit aussi dans le journal du casque, lignes `[BacASable]` :

```
adb logcat -s godot
```

## Pour les développeurs

- Lancement sur PC : `-- --bac-a-sable`.
- Essai sans casque, en CI : `-- --bac-a-sable-test`, qui affiche `[BacASableTest] TOUT OK`.
- Captures : `--bac-a-sable-shots=DOSSIER`. Il faut un écran ; avec xvfb et lavapipe, ça marche dans le conteneur.
- Le code est dans `scripts/Sandbox/`.
- Les exercices passent par le vrai code du jeu : `HandThrower`, `Ball`, `Assist`, `KcRules`, `LiftController`, `Feedback`.
- Les règles de balle et de lift sont celles de La Fosse. La recharge du lift est réduite à 3 s.
