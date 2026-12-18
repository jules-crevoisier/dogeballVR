# Prototype « Lancer VR »

On repart de zéro pour le jeu VR : une salle vide, deux mains gantées, des ballons. Rien d'autre du jeu DogeballVR
n'est chargé (projet Godot à part, dans `prototypes/lancer-vr/`).

## Hypothèse testée

Avec des manettes Quest (et des sangles de jointures), on peut ramasser, tenir, lancer, se faire des passes et attraper
un ballon de façon naturelle, si :
- la main affichée suit vraiment les doigts (grip analogique, gâchette, capteurs tactiles), pour voir si on a la balle ;
- la vitesse du lancer vient du geste réel (point de la balle dans la paume, rotation du poignet comprise) ;
- le lâcher part dès que la main s'ouvre en plein geste vers l'avant (chute rapide de 30 % de la pression de la
  poignée), pas au relâché complet ; pendant l'armé ou main immobile, il faut ouvrir franchement (une main qui se
  détend ne fait pas tomber la balle) ;
- une balle qui arrive sur la main ouverte rebondit dessus (au lieu de traverser le gant), et on peut encore la saisir
  juste après.

## Tir et ballon de handball (2e version, après le premier essai de jules)

Retour de jules (handballeur) : « que ça reconnaisse les mouvements pareil que du handball, que ça envoie pareil »,
et « la balle doit avoir la même physique que du hand, niveau bounce ». Ce qui a changé :

- **Vitesse du tir = vitesse réelle de la main**, sans multiplicateur ni aide. Elle est lue sur
  les capteurs de la manette (vitesse et rotation données par le casque, ramenées au point de la balle dans la paume)
  et on garde le **pic du fouetté dans les 130 dernières ms avant le lâcher** (parmi les mouvements qui vont dans le
  sens du geste final : l'armé ne compte pas). Vitesse = celle du pic ; direction = moyenne du pic et de ses deux
  voisins (une seule image est bruitée). Un lâcher détecté tard (main déjà freinée) garde la vitesse du pic.
  La balle part aussi **de l'endroit où était la main au pic** (recalée en douceur sur 3 images).
- **Lâcher** : la chute de pression de la poignée lâche la balle quand la main va vers l'avant du regard, ou à plus
  de 3 m/s dans n'importe quelle direction (passe de côté ou sans regarder).
- **Ballon de hand taille 3 (règlement IHF)** : 58-60 cm de tour (rayon 9,4 cm), 425-475 g (450 g ici). Lâché de
  2 m, un ballon réglementaire remonte de 90 à 110 cm (bas du ballon) : c'est ce que vérifie le test (99 cm).
- **Air** : traînée d'un ballon à panneaux (Cd 0,47 lent, 0,25 au-delà de 65 km/h, crise de traînée mesurée sur
  les ballons de foot) : un tir à 90 km/h perd environ 4 km/h en 0,2 s. **Effet** (Magnus, CL = 1,15·S^0,83
  plafonné à 0,45) : **l'effet vient de la rotation réelle de la main**, rien n'est ajouté. Le ballon tenu tourne
  avec la main, sauf autour de la normale du **plan du geste** (mesuré au pic : par-dessus, à 3/4 ou à la hanche) :
  dans ce plan il roule sur les doigts en partant, et la rotation du bras qui fouette ne lui est pas transmise.
  Restent la **vrille** (autour de la direction du tir : roucoulette, tir avec effet qui part de côté au rebond ; le
  tableau dit si elle tourne dans le sens horaire ou anti-horaire vu du tireur) et l'**effet latéral** (hors du plan
  du geste : la balle courbe en l'air). Une main qui ne tourne pas donne un ballon sans effet. Limite du matériel :
  la manette mesure le poignet, pas les doigts ; une roucoulette sera sans doute un peu moins coupée qu'au hand.
- **Instant du pic affiné entre deux images** (parabole sur la vitesse) et direction prise à cet instant ; lâcher
  pile au pic : l'image du pic telle quelle. La hauteur du tir ne dépend plus de l'image où le lâcher est vu.
- **Ballon** : coque (inertie 2/3·m·r²), presque pas d'amortissement de la rotation en vol, résistance au
  roulement au sol (0,4 m/s²).
- **Rebond sur la main ouverte** moins vif (moitié de la vitesse rendue), comme une main qui amortit.
- **Le partenaire** (à 6 m, un peu à droite pour ne pas couper les tirs vers le but) passe à 40 km/h avec un léger
  effet rétro, et vise en tenant compte de l'air.
- **Un vrai but de handball** au fond à gauche (3 × 2 m intérieur, poteaux rayés rouge et blanc, filet qui amortit),
  ligne à 11 m : chaque tir qui entre (tout le ballon derrière la ligne, comme au règlement) affiche la zone
  (lucarne gauche ou droite, à ras de terre, à mi-hauteur, au centre) et sa vitesse au passage de la ligne, avec
  « après rebond » ou « poteau touché » si c'est le cas. Le filet retient le ballon (il ne le renvoie pas).
- **Chaque tir est mesuré** sur le tableau des mesures : vitesse (km/h), angle vers le haut, écart à gauche ou à
  droite par rapport au regard, effet (vrille et latéral, en tours par seconde), pic de vitesse de la main, délai
  entre le pic et le lâcher détecté (ms), puis **point d'impact** (but et zone, cible et écart au centre, poteau ou
  barre, sol ou mur, à quelle distance et quelle hauteur ; « captée par le partenaire » pour une passe). La trace
  continue après un rebond au sol ou un poteau, et ses points grossissent avec la distance pour rester lisibles.
  La vitesse de départ du tir s'affiche aussi en grand au point d'impact. La **trajectoire réelle** s'affiche en pointillés
  orange dans la salle, avec un anneau au point d'impact, jusqu'au tir suivant.

## Ce qu'il y a dans la salle

- **Deux mains gantées** (gants de Godot XR Tools, CC0), teinte graphite, manchette courte opaque avec liserés
  et bande lumineuse cyan au poignet, plaque avec un filet lumineux sur le dos de la main, comme les combinaisons
  des jeux EVA. La bande du poignet s'allume plus fort quand la main fermée est prête à attraper, et vire au rouge
  quand une balle rebondit sur la main sans être attrapée. Doigts animés : le grip ferme majeur, annulaire et auriculaire ;
  la gâchette ferme l'index (posé sur la gâchette : un peu plié, levé : l'index pointe) ; le pouce se lève quand il
  ne touche ni le stick, ni les boutons, ni le repose-pouce. Balle en main : pose « cup » du kit mélangée à la main
  mi-fermée, doigts écartés autour du ballon.
- **Trois ballons de hand** (taille 3, 18,8 cm, 450 g) : un sur un socle à hauteur de main, deux au sol (dont un plus loin, pour l'attirer).
- **Un partenaire** à 6 m, un peu à droite : il attrape les passes (ou ramasse une balle arrêtée près de lui) et renvoie.
- **Un but de handball** au fond à gauche et **deux cibles** sur les côtés.
- **Tableau d'aide** devant à gauche, **tableau des mesures** devant à droite (dernier tir, record, buts, cibles,
  passes, attrapes réussies). Pas de tableau de réglages.

## Commandes

| Geste | Effet |
|---|---|
| Serrer la poignée (ou la gâchette) près d'une balle | La prendre, même au sol |
| Viser une balle au loin (rayon bleu) et serrer | Elle vient dans la main |
| Geste du bras puis ouvrir la main | Lancer |
| Serrer quand la balle arrive (jusqu'à 1,5 s avant ou 0,18 s après le contact ; main déjà fermée : resserrer) | Attraper (le rayon s'éteint quand une balle arrive) |
| Serrer près de la balle tenue par l'autre main (tenue depuis plus de 0,3 s) | Changer de main |
| Lancer vers le partenaire | Passe : il la renvoie |
| A / X | Les balles au sol reviennent devant soi, celle du socle sur le socle |
| B / Y | Le partenaire envoie une passe (avec une balle loin de soi de préférence) |
| Appui long sur le bouton Meta | Recentrer (la salle se replace devant soi) |

Pas de déplacement au stick : on reste sur place, comme à EVA.

## Pas de réglages : physique pure

Demande de jules (18/12, 3e retour) : « vraiment de la physique pure… si je fais une roucoulette, ça part avec
l'effet… pas de paramètres ». Il n'y a plus de tableau de réglages ni de réglages gardés au casque : ni puissance, ni
aide à la visée, ni choix du calcul. La balle part avec la vitesse et la rotation de la main au pic du geste.

[`config/lancer.json`](config/lancer.json) ne contient plus que des constantes : le ballon (IHF taille 3, air), les
seuils de la poignée (quand la main est fermée ou ouverte, chute de pression qui lâche), les fenêtres d'attrape et
le partenaire. Le seul garde-fou est un plafond de 144 km/h contre un pic aberrant du suivi.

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
remettre les balles en place, avec des mains simulées. Il vérifie aussi la physique du ballon : rebond réglementaire
(90 à 110 cm lâché de 2 m), traînée de l'air, courbe due à l'effet, rétro au lâcher, qu'un tir à 38 m/s ne
traverse pas le mur, un tir dans la lucarne gauche du but et un tir à côté, des tirs à 90 km/h sur un poteau et une
cible (ils rebondissent), un tir à 100 km/h que le filet garde, la recherche du pic avec une main qui freine
avant un lâcher détecté 0 à 120 ms trop tard, des bras rigides qui fouettent par-dessus, à 3/4 et à la hanche (aucun
effet parasite, direction exacte au pic, même lâché pile au pic), une roucoulette (le poignet tourne autour de
l'axe du tir : le ballon part avec cette vrille), un tir à rebond avec vrille (il part de côté au rebond, pas sans vrille) et une main qui ne
tourne pas (ballon sans effet). Et les calculs purs : vitesses des
capteurs tournées comme la pose (origine et recentrage), bras de levier, rotation déduite des orientations.

Note technique : la détection continue des collisions de Godot 4.3 fait perdre environ 40 % de la hauteur des
rebonds. Elle est coupée ; à la place, la balle fait son propre balayage (au-delà de 8 cm par pas, elle avance
jusqu'à l'obstacle qui est sur sa route et s'y colle à 2 mm près, d'après le point et la normale du contact, pour
que le moteur fasse le rebond à ce pas-ci) et les murs ont en
plus une collision épaisse de 2 m. Les
cibles et les poteaux, fins, ne sont pas traversés, et le point d'impact affiché est le vrai point de contact.

## Origine des mains

Modèles et poses de doigts de [Godot XR Tools](https://github.com/GodotVR/godot-xr-tools) 4.4.0 (compatible Godot 4.3),
par DigitalN8m4r3 (Miodrag Sejic), licence CC0 : [assets/hands/LICENCE-CC0.md](assets/hands/LICENCE-CC0.md).
Seuls les modèles, deux textures et cinq poses sont repris (pas les scripts GDScript du kit). La texture de base a été
passée en gris neutre (`gant_albedo.png`) pour la teinte graphite.

## État

1re version essayée au casque par jules le 18/12 : « c'est bien mais c'est pas top » côté sensation. 2e version
(tir et ballon de handball) essayée le 18/12 au soir : balle qui tombe tout de suite, 45 km/h au plus. 3e version (vitesse
relue sur le suivi des positions, rendu allégé, journal des tirs) à essayer.

## Constats

- 18/12, 1re version : la sensation de tir ne ressemble pas assez à un tir de handball (vitesse amplifiée ×1,3 puis plafonnée à 86 km/h,
  ballon plus petit et léger, rebond à peine à mi-hauteur). D'où la 2e version.
- 18/12, 2e version : jules tire de toutes ses forces, le jeu affiche 45 km/h au plus et la balle tombe tout de suite. Relevé
  sur le casque : 52 i/s au lieu de 72 (GPU à 100 %). Cause probable : la centrale inertielle des manettes sature à 16 g
  (forum Meta : vitesse bloquée ou remise à 0 vers 10-12 m/s), alors qu'une main de handballeur encaisse bien plus au pic.
  3e version : le pic est aussi lu sur les positions suivies (écart sur 2 images) et gardé quand il dépasse la centrale de
  15 % ; MSAA 2x et ombres dures au casque ; lâcher pendant une perte de suivi : pic d'avant la coupure (avant : vitesse
  nulle). Chaque tir est écrit dans le journal (`adb logcat -s godot | findstr Tir`), avec les 30 dernières images
  (ms avant le lâcher : vitesse centrale / vitesse suivi / hauteur), et le nombre d'images par seconde toutes les 5 s.
- À remplir après le 3e essai : vitesses mesurées sur les vrais tirs de jules (un tir de handballeur amateur est
  autour de 70-90 km/h), lâcher par chute de pression ou main ouverte, fenêtres d'attrape.
