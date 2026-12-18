# Prototype « Lancer VR »

On repart de zéro pour le jeu VR : une salle vide, deux mains gantées, des ballons. Rien d'autre du jeu DogeballVR
n'est chargé (projet Godot à part, dans `prototypes/lancer-vr/`).

## Hypothèse testée

Avec des manettes Quest (et des sangles de jointures), on peut ramasser, tenir, lancer, se faire des passes et attraper
un ballon de façon naturelle, si :
- la main affichée suit vraiment les doigts (grip analogique, gâchette, capteurs tactiles), pour voir si on a la balle ;
- la vitesse du lancer vient du geste réel (point de la balle dans la paume, rotation du poignet comprise) ;
- le lâcher part dès que la main s'ouvre en plein geste (chute de 20 % de la pression de la poignée), pas au relâché
  complet ; main immobile, il faut ouvrir franchement (une main qui se détend ne fait pas tomber la balle).

## Ce qu'il y a dans la salle

- **Deux mains gantées** (gants de Godot XR Tools, CC0), teinte graphite, manchette courte et bande lumineuse cyan
  au poignet, comme les combinaisons des jeux EVA. Doigts animés : le grip ferme majeur, annulaire et auriculaire ;
  la gâchette ferme l'index (posé sur la gâchette : un peu plié, levé : l'index pointe) ; le pouce se lève quand il
  ne touche ni le stick ni les boutons (le repose-pouce n'est pas encore lu). Balle en main : pose « cup » du kit, les
  doigts enveloppent le ballon.
- **Trois ballons** (18 cm) : un sur un socle à hauteur de main, deux au sol (dont un plus loin, pour l'attirer).
- **Un partenaire** à 6 m : il attrape les passes (ou ramasse une balle arrêtée près de lui) et renvoie.
- **Trois cibles** (deux sur les côtés, une haute au fond).
- **Tableau d'aide** devant à gauche, **tableau des mesures** devant à droite (vitesse du dernier lancer, record,
  cibles, passes, attrapes réussies), **tableau de réglages** à portée de la main droite.

## Commandes

| Geste | Effet |
|---|---|
| Serrer la poignée (ou la gâchette) près d'une balle | La prendre, même au sol |
| Viser une balle au loin (rayon bleu) et serrer | Elle vient dans la main |
| Geste du bras puis ouvrir la main | Lancer |
| Serrer quand la balle arrive (jusqu'à 0,45 s avant ou 0,18 s après) | Attraper (le rayon s'éteint quand une balle arrive) |
| Serrer près de la balle tenue par l'autre main | Changer de main |
| Lancer vers le partenaire | Passe : il la renvoie |
| A / X | Les balles au sol reviennent devant soi, celle du socle sur le socle |
| B / Y | Le partenaire envoie une passe |
| Appui long sur le bouton Meta | Recentrer (la salle se replace devant soi) |

Pas de déplacement au stick : on reste sur place, comme à EVA.

## Réglages

Au casque, sur le tableau à droite, à portée de main (appuyer du bout de l'index) : puissance, calcul de la vitesse
(droite de régression sur 100 ms, pic de vitesse lissé, ou vitesse donnée par le casque ramenée au point de la balle),
lâcher (chute de pression, ou main ouverte), aide à la visée (0 à 100 %), type de passes reçues (droites, variées,
en cloche). Le tableau des mesures montre la vitesse de chaque lancer en km/h pour comparer.

Tous les réglages sont aussi dans [`config/lancer.json`](config/lancer.json) (rayon de prise, cône du rayon,
fenêtres d'attrape, distance et vitesse du partenaire, taille et rebond du ballon, gravité).

## Lancer le prototype

**Au casque** : APK `DogeballLancer-quest.apk`, artifact `DogeballLancer-quest-debug` du workflow
« Prototype Lancer VR » (onglet Actions du dépôt). Installation depuis un PC : Meta Quest Developer Hub (glisser l'APK
sur le casque), ou `adb install -r DogeballLancer-quest.apk`. L'application s'appelle « Dogeball Lancer » dans
la bibliothèque, rubrique Sources inconnues. Elle s'installe à côté des autres APK du jeu.

**Sans casque** (Godot 4.3 .NET) :

```bash
cd prototypes/lancer-vr
dotnet build LancerVR.csproj
godot --headless --path . --import --quit
godot --headless --path . --fixed-fps 72 -- --lancer-test          # test automatique
xvfb-run godot --path . --fixed-fps 72 -- --lancer-shots=/tmp/shots  # captures
```

Le test automatique (aussi en CI) fait ramasser une balle au sol, lancer une passe à 10 m/s (vitesse mesurée à
±1,2 m/s), attraper le renvoi, attirer une balle au loin, toucher une cible, passer la balle d'une main à l'autre et
remettre les balles en place, avec des mains simulées.

## Origine des mains

Modèles et poses de doigts de [Godot XR Tools](https://github.com/GodotVR/godot-xr-tools) 4.4.0 (compatible Godot 4.3),
par DigitalN8m4r3 (Miodrag Sejic), licence CC0 : [assets/hands/LICENCE-CC0.md](assets/hands/LICENCE-CC0.md).
Seuls les modèles, deux textures et cinq poses sont repris (pas les scripts GDScript du kit). La texture de base a été
passée en gris neutre (`gant_albedo.png`) pour la teinte graphite.

## État

En cours : à essayer au casque.

## Constats

À remplir après les essais au casque : puissance retenue, régression ou pic, lâcher par chute de pression ou main
ouverte, aide à la visée utile ou non, taille du ballon, fenêtres d'attrape.
