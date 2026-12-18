# Bac à sable des contrôles VR

Application à part dans le casque : **Dogeball Bac à sable** (`fr.eva.dogeballvr.bacasable`).
Elle s'installe à côté du jeu et de l'Essai maison, sans PC hôte, sans bots ni manches.
On y essaie un geste à la fois, et un tableau dit ce que le jeu a mesuré et décidé.

## Installer

Dans GitHub, onglet **Actions**, ouvrir le dernier run **Build Quest** vert de la PR #44 (ou de `main` une fois fusionnée).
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
- Le **menu** est à 30° sur ta gauche, le **tableau des mesures** à 30° sur ta droite.
- Le **résultat de ton dernier geste** s'affiche en grand devant toi, un peu au-dessus du regard : vert quand c'est réussi, rouge quand c'est raté, avec la raison (« Manquée : grip trop tôt (600 ms) »).

## Par où commencer (5 minutes)

1. **Ramasser** : prendre 3 balles, dont une au loin avec le rayon vert (objectif du tableau).
2. **Lancer** : toucher 3 fois la cible.
3. **Attraper** : attraper 3 tirs.

Chaque exercice a un objectif écrit en haut du tableau. Quand il est atteint, le menu affiche « OK » à côté de l'exercice et le message en grand propose le suivant.

## Boutons

| Bouton | Effet |
|---|---|
| **Grip** (majeur) | Prendre et tenir la balle. Lâcher en fin de geste pour lancer. |
| **Gâchette** (index) | Prendre comme le grip, quand la prise facile est active. Sur un bouton du menu : choisir. |
| **A / X** | Choisir dans le menu. |

- Le rayon orange n'apparaît que lorsque la manette vise le menu.
- Le rayon vert relie la main à une balle lente qu'on vise : un appui la fait venir dans la main.
- Une aide écrite au-dessus de chaque manette dit ce que fait le bouton à cet instant. Elle prévient aussi quand l'autre main tient déjà la balle (une seule balle par joueur) et quand la main est bloquée un instant après une attrape ratée.

### Si la balle ne vient pas au rayon vert

Le rayon ne se montre que pour une balle **lente** (posée ou qui roule), à **plus de 60 cm**, et visée **à 14° près** avec le bout de la manette. Une balle qui vole se prend en l'attrapant, pas au rayon.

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

## Prise facile ou prise du match

Chaque exercice a un bouton **Prise** dans le menu (colonne de droite) :

- **facile**, comme l'Essai maison : gâchette ou grip, balle lente prise main fermée, balle tirée à distance, balle gardée si on lâche le bouton sans geste, fenêtre d'attrape doublée ;
- **du match**, comme à EVA : grip seul, fermé au bon moment.

Par défaut, la prise est facile partout, sauf dans **Attraper**, **Parade** et **Palier**. On y apprend à fermer la main au bon moment, comme en match. Le réglage choisi est gardé pour chaque exercice.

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
- Les aides des manettes sont un composant partagé (`scripts/Xr/ControllerHints.cs`). L'Essai maison les affiche aussi : l'aide générique s'efface après 4 lancers de la main, les aides de situation restent.
