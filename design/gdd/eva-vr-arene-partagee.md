# Dogeball VR EVA : l'arène partagée

> **Status**: In Design
> **Author**: jules + Claude (fil « Concevoir le Knockout City VR d'EVA », 19/12/2026)
> **Last Updated**: 2026-12-19
> **Last Verified**: 2026-12-19
> **Implements Pillar**: Knockout City en vrai, avec son corps ; un jeu unique (VR EVA et PC)

## Summary

Le mode VR EVA de Dogeball : 2v2 (puis 4v4) sur Meta Quest, chaque joueur seul dans son quart du terrain EVA de Troyes, mais **tous superposés sur une seule carte de la taille d'un quart**. Dans le jeu on se croise, on se cache, on monte sur des tours ; dans la salle personne ne peut se percuter. Les règles sont celles de Knockout City adaptées au corps : **une balle au centre au coup d'envoi**, **visée auto**, **attrape au timing qui étourdit le lanceur (contre)**, **plus la balle est forte, plus il faut de touches pour la parer**, et des **objets spectaculaires** (balle bombe, bouclier…).

> **Quick reference** — Layer: `Core` · Priority: `Vertical Slice` · Key deps: `Lancer VR (prototype lancer-vr), Zones/recalage, Règles KC (KcRules), Monte-charge (LiftController), Réseau hôte`

C'est **un seul jeu** : le prototype handball (`prototypes/lancer-vr`, PR #45) est le banc d'essai du geste ; son modèle de lancer est repris tel quel dans ce mode (§ Detailed Design, « Lancer »).

![Le terrain EVA en 4, une seule carte](img/eva-vr/remap.png)

## Overview

À EVA, la salle de Troyes est coupée en 4 quarts (15 × 8 m chacun dans nos cartes actuelles, **à mesurer sur place**). Les casques Quest ne partagent pas de repère commun : deux joueurs dans le même espace risqueraient de se percuter. Chaque joueur reste donc **dans son quart**, et le jeu **place les 4 quarts au même endroit** : la carte fait la taille d'un quart, la position de chaque joueur sur la carte est sa position dans son propre quart. On obtient un vrai free-roam à 4 sur une carte continue, avec couverts, tours et passerelle, sans aucun risque de collision réelle. Par-dessus, les règles de Knockout City (2 cœurs, paliers, passes, attrapes parfaites, contres) et une couche arcade d'objets qui font « waouh ».

## Player Fantasy

« Je suis dans Knockout City. » Je marche vraiment derrière un étal pour me cacher, je m'accroupis, je monte sur une tour et je tire d'en haut. Je vois le bras de l'adversaire armer, je ferme la main **au dernier moment**, je chope la balle, il est sonné, et je lui renvoie dans la foulée : **CONTRE !** Une bombe arrive : il faut les deux mains et les deux gâchettes pour la désamorcer et la renvoyer avant qu'elle explose. On rit, on crie, on se fait des passes : c'est un jeu de timing et d'équipe, pas de précision au millimètre.

## Detailed Design

### Core Rules

**1. Le terrain en 4, une seule carte (remappage)**

- La salle EVA est découpée en 4 quarts identiques, avec une bande neutre entre quarts (1,5 m, choix de jules du 22/10, déjà dans `demo_2v2`).
- La carte de jeu fait **exactement la taille d'un quart** (`zoneWidth` × `zoneDepth` de la carte JSON). Marge de sécurité de 0,5 m sur le pourtour : la zone jouable fait 14 × 7 m.
- Chaque casque est recalé sur le coin de son quart (recalage existant : 2 gâchettes tenues 2 s entre les manches, `ZoneCalibration`, borné à 0,5 m / 5°). Sa position dans le jeu est sa position dans le quart (formule F1). Les 4 quarts ont **la même orientation** : le « nord » de la carte est le même mur réel pour tout le monde, ce qui simplifie le briefing des joueurs.
- Conséquence : deux avatars peuvent occuper le même point de la carte. **Les avatars se traversent** (aucune collision entre joueurs). Un avatar à moins de 0,6 m de la tête d'un autre joueur devient translucide pour lui (pas d'avatar dans les yeux).
- **Les décors ne peuvent pas arrêter le corps** (le sol réel est vide). Une **main dans un décor** est désactivée (ni attrape, ni lancer, ni parade à travers un pan de bois). À 0,15 m d'un décor, son contour s'allume et la manette la plus proche vibre doucement : on ne s'y appuie pas. Entrer dans un décor solide met le joueur **hors jeu** : le test se fait sur une **colonne de 0,3 m de rayon du sol à la tête** (on ne suit que la tête et les mains ; la colonne évite de traverser un étal debout) : vue en contours, mains grisées, ni attrape ni lancer, silhouette lumineuse visible par tous à travers les murs, et il **reste touchable**. Il en sort en reculant ; l'état tombe 0,3 s après la sortie. Ça ne protège jamais : se cacher *dans* un mur est pire que derrière.
- Bord de la carte = bord du quart. L'alerte de bord existante (vibrations, clic grave) se déclenche aujourd'hui à 1,5 m du bord : sur une carte de 15 × 8 m, cela ferait vibrer la moitié de la surface. Ici elle est **graduée** : douce à 1,0 m du bord réel (0,5 m avant la limite de la zone jouable), forte à 0,5 m (limite de la zone jouable), et dessinée au sol (bande hachurée). C'est un changement de sécurité à valider avec EVA et jules (§ Open Questions). Hors de la zone jouable, mains désactivées.

**2. Format et déroulé d'une manche**

- Format VR EVA décidé par jules : **5 manches de 2 min**, manche gagnée à **3 KO**, à 2:00 l'équipe qui a le plus de KO gagne la manche, prolongation de 30 s à mort subite seulement en cas d'égalité, pause 20 s entre manches (recalage pendant la pause).
- **Coup d'envoi : une seule balle** au centre. Le compte à rebours de 3 s ne part que quand les 4 joueurs sont sur leur marque de départ (ou au bout de 15 s d'attente ; un absent garde les mains coupées jusqu'à ce qu'il touche sa marque) (orange à l'ouest, bleu à l'est, à 1,6 m du bord pour rester hors de l'alerte de bord) ; quitter sa marque avant GO le relance. À GO, la balle monte du plot à 1,1 m et peut être prise : les 4 joueurs y arrivent **en marchant vite** (6,3 m, ≈ 3,2 s à 2 m/s). Une vitesse de marche au-delà de 2,0 m/s (vitesse horizontale de la tête lissée sur 0,5 s, pour ne pas punir un accroupi ou un pas d'esquive) coupe les mains (« On marche ! » sur la montre) : la course au centre est le premier moment fort, sans pousser à sprinter.
- À **15 s**, les deux plots latéraux s'allument (balles 2 et 3, faisceau turquoise visible de partout). Un plot vidé se recharge en **10 s**. **Jamais plus de 3 balles normales** en jeu à 4 joueurs : la possession compte.
- **Aucune balle ne reste au sol** : une balle posée plus de 1,5 s sous 0,6 m remonte en flottant à 1 m (comme dans Sparc, personne ne se penche au ras du sol). Une balle immobile 5 s ailleurs que dans une main (tour, passerelle, coin) retourne au plot le plus proche.
- **On tient une seule balle.** Tant qu'on tient une balle, **on ne peut pas attraper** (règle KC) : la main libre ne peut que parer de la paume.
- À **1:00**, une **balle spéciale** est annoncée 5 s à l'avance (voix + compte à rebours au-dessus du centre) puis larguée au centre.
- Sur chaque tour, une **caisse surprise** apparaît à **20 s** de jeu, puis 20 s après chaque prise : elle donne un objet (§ Objets). Chaque équipe a « sa » tour près de son départ. **Une caisse ne peut être prise que par un joueur monté par le monte-charge de sa tour** (passer par la passerelle ne suffit pas) : aller voler la caisse adverse oblige à traverser la carte jusqu'au monte-charge adverse (≈ 10 m), c'est un raid voulu, risqué et payant.
- 2 cœurs par joueur, 1 cœur par coup. **KO en free-roam** (on ne peut pas téléporter un corps réel) : le joueur devient **fantôme** (intouchable, mains coupées, décor en gris partiel, décision du 22/10) et **rentre à pied** dans sa bande de départ, guidé par une ligne au sol. Il revient en jeu en y entrant, 3 s au plus tôt après le KO (≈ 4 s depuis le centre, proche des 5 s de KC). S'il n'y est pas au bout de 10 s, il revient sur place avec 2 s d'invulnérabilité. Régénération d'un cœur après 10 s sans être touché (décision n° 5 du 22/10).

**3. Lancer : le geste du prototype + la visée auto**

- **Force et effet viennent du corps** : on reprend le modèle du prototype handball (pic de vitesse du point de la balle dans les 200 ms avant le lâcher, effet = rotation de la main). Rien n'est réglé à la main : un lancer mou part mou, un lancer fort part fort.
- **La cible vient du jeu (visée auto)** : au lâcher, le jeu cherche l'adversaire **en ligne de vue** le plus proche de la direction du lancer dans un cône de 25° (F2). S'il y en a un, la balle est **verrouillée** : elle garde la vitesse du geste (bornée, F3) et s'infléchit vers lui en vol, **mais plus du tout dans les 0,3 dernières secondes** (F4) : un vrai pas de côté au dernier moment fait rater. Hors du cône ou sans ligne de vue, la balle suit la physique pure : on peut toujours rater exprès, faire une cloche par-dessus un étal, faire rebondir sur un mur. Se cacher marche donc vraiment.
- **Pas de tir à bout portant** : **toute** balle met au moins 0,45 s à atteindre un adversaire situé dans son axe (cône de 30°) : elle est ralentie au lâcher (F3). Sous 1,2 m il n'y a pas de verrou. Se coller dans l'avatar adverse (on se traverse) ne donne donc aucun coup imparable, et c'est symétrique : celui qu'on colle lance mollement sur le colleur, mais normalement sur son coéquipier. Le vol minimal est de 0,45 s au lieu des 0,5 s de la référence KC (`04` § 3.0) parce que la carte ne fait que 14 m.
- **Passe** : même chose vers un coéquipier (cône de 35°), balle en cloche guidée, +1 palier plafonné au palier 1 (décision n° 1 du 22/10). Une passe s'intercepte par n'importe quelle attrape adverse (décision n° 3).
- **Tir chargé** : tenir la balle derrière l'épaule, gâchette enfoncée 0,8 s (comme la PR #35) : +1 palier.
- **Feinte** : armer le bras sans lâcher (grip gardé). **L'armé** = main tenant une balle qui passe derrière le plan des épaules puis repart vers l'avant à plus de 2 m/s, alors qu'un adversaire est dans le cône. Le menacé voit l'alerte de menace partir sur l'armé ; un lancer qui n'a pas d'armé (par en dessous, cloche) déclenche l'alerte au lâcher. **Fermer la main pour attraper pendant qu'une menace est active, sans qu'aucune balle n'arrive dans la fenêtre, compte comme un raté** (bloqué 0,6 s) : c'est ce qui donne son intérêt à la feinte, et c'est le moment où le coéquipier du feinteur tire.
- **Perché** (en haut d'une tour ou de la passerelle) : la première balle lancée d'en haut prend +1 palier (règle existante de La Fosse).
- Paliers 0 à 3 : chaque palier **raccourcit la fenêtre d'attrape normale** (0,45 / 0,40 / 0,35 / 0,30 s ; la parfaite reste à 0,20 s), selon la décision n° 2 du 22/10, avec des fenêtres plus larges que la VR actuelle (0,35 et 0,15 s) pour un public de salle qui découvre le jeu, mais encore plus serrées que KC (0,58 et 0,33 s) parce que l'élan du vrai bras se lit tôt. Le palier se lit à la traînée **et au son** de la balle (sifflement de plus en plus aigu) et change la couleur de la traînée (blanc, orange, lime, flamme). Vitesse plafonnée à 16 m/s en VR : la carte fait 14 m, il faut garder du temps de réaction.

**4. Défense : un jeu de timing, plus la balle est forte, plus il faut de touches**

![Défense](img/eva-vr/defense.png)

| Balle qui arrive | Pour l'attraper | Fenêtre | Parfaite |
|---|---|---|---|
| Normale, palier 0-1, passe | **1 main** : grip fermé au contact | 0,45 s (palier 0), 0,40 s (palier 1) avant l'impact | 0,20 s |
| Chargée (palier 2-3), balle géante | **2 mains** : les 2 grips, mains à moins de 40 cm l'une de l'autre | 0,35 s (palier 2), 0,30 s (palier 3), 0,45 s (géante) | 0,20 s |
| Bombe | **2 mains** pour la prendre (une attrape à une main, ou la bombe qui touche le corps ou la main, la fait exploser) (fenêtre 0,45 s), **puis les 2 gâchettes tenues 0,5 s** pendant que le bip s'accélère : c'est le désamorçage, 4 touches en deux temps | 0,45 s + 0,5 s | aucune (la bombe ne se surcharge pas) |

- **Une ou deux mains** : aux paliers 0-1, attraper à deux mains marche mais **ne donne jamais de parfaite** (la parfaite récompense la prise à une main) : « toujours deux mains » n'est pas une stratégie gagnante.
- **Seul compte l'instant où la main se ferme** : garder le grip serré ne prolonge pas la fenêtre.
- **Attrape réussie = le lanceur est étourdi** : 1,2 s (normale) ou 1,7 s (parfaite). C'est un ajout à KC (où l'attrape n'étourdit pas), demandé par jules pour créer le « reverse ». Une **passe interceptée** n'étourdit pas le passeur (la passe resterait sinon trop risquée). Étourdi = mains grisées, étoiles au-dessus de la tête (visibles par tous), vibration longue, **ni attrape, ni parade de la paume, ni lancer** ; le corps reste libre (on ne bloque jamais le corps d'un joueur en VR) : il peut encore s'esquiver d'un pas ou se cacher. Ces durées tiennent compte du temps réel d'un renvoi en VR (armer et lâcher ≈ 0,5 s, vol ≈ 0,5 s : frise F6).
- **Contre** : pendant 1,5 s après une attrape, le renvoi de celui qui a attrapé est verrouillé sur le lanceur étourdi et part 20 % plus vite, **au-delà du plafond** (jusqu'à 19 m/s) et **sans le ralentissement anti bout portant** (le lanceur étourdi n'a de toute façon pas de mains). Bandeau « CONTRE ! » posé dans le monde au-dessus du lanceur, son de foule. Une attrape parfaite donne en plus +1 palier (qui cumule, décision n° 2).
- **Raté** : fermer trop tôt, fermer sur une feinte (menace active, pas de balle), ou pas assez de touches pour la balle qui arrive (1 main sur une balle chargée), compte comme une tentative ratée : **bras bloqués 0,6 s à partir de la fin de la fenêtre** (≈ 1,05 s depuis l'appui, comme les 0,92 s de KC ; décision n° 4) et le coup est pris.
- **Garde du corps** : un coéquipier peut attraper ou parer un contre visé sur son partenaire étourdi (il doit être sur la trajectoire). C'est voulu.
- **Volumes** : on est touché dans une capsule de 0,25 m de rayon de la tête au bassin (tête comprise, bras non). On attrape dans le volume existant de la main (0,3 m + aimant de 0,5 m, `Assist`).
- **Parade** : la paume ouverte qui frappe la balle la dévie (existant) ; le **bouclier** (objet) aussi. Une parade évite le coup mais ne gagne pas la balle et n'étourdit personne.
- **Esquive** : un vrai pas de côté ou s'accroupir. La visée auto n'infléchit plus la balle dans les 0,3 dernières secondes (F4) : un pas de côté de 0,5 m à ce moment-là fait rater.
- **Latence** : l'hôte est un Quest, les autres jouent avec 50 à 100 ms de retard. Le casque qui attrape **prédit** son attrape (la balle colle tout de suite à la main, vibration) et l'hôte la **valide en rembobinant** la position de la balle de la latence mesurée (rembobinage borné en temps à la latence mesurée, 150 ms au plus, puis tolérance de 0,5 m ; la tolérance actuelle « vitesse × 0,12 s, 2 m » est trop large à 16 m/s). Refus de l'hôte = la balle repart de la main, « raté » affiché.

**5. La carte « Les Pans de Bois »**

![Plan de la carte](img/eva-vr/plan.png)

Un clin d'œil à Troyes : place de marché aux maisons à pans de bois, couleurs vives, dans la DA Knockout City (PBR stylisé). Carte **symétrique par rotation de 180°** autour du centre (équité entre équipes). Coordonnées en mètres, origine au centre, x vers l'est, z vers le sud :

| Élément | Où | Hauteur | Rôle |
|---|---|---|---|
| Départs orange / bleu | bandes x ∈ [−7 ; −5,6] et [5,6 ; 7], marques de départ en (∓5,9 ; ∓2,2) et (∓5,9 ; ±2,2) | sol | coup d'envoi et retour des fantômes, protégés par un pan de bois |
| Pans de bois (4) | un entre les deux marques de chaque départ, et 2 au centre décalés | 2,2 m | cache debout, coupe les lignes de tir longues |
| Étals (4) | autour du centre | 1,2 m | cache accroupi (tête accroupie ≈ 1,1 m), invite aux cloches |
| Tours (2) | centres (−3,5 ; −1,8) et (3,5 ; 1,8), 2,2 × 2,2 m, à 1,1 m du bord réel | 2,4 m | cache + perchoir, caisse surprise en haut |
| Monte-charges (2) | collés à chaque tour, x ∈ [−4,6 ; −3,4], z ∈ [−0,7 ; 0,5] et leur symétrique, 1,2 × 1,2 m | sol → 2,4 m | seule façon de monter |
| Passerelle | du coin (−2,4 ; −0,7) au coin (2,4 ; 0,7), en diagonale au-dessus du centre, 5 m de long, 1 m de large | 2,4 m | traverser la carte en hauteur, exposé |
| Plot central | (0 ; 0) | balle à 1,1 m | coup d'envoi, largage de la balle spéciale |
| Plots latéraux (2) | (−4,2 ; 2,5) et (4,2 ; −2,5) | balle à 1,1 m | balles 2 et 3, à partir de 15 s |

**6. La verticalité sur un sol réel tout plat**

![Coupe](img/eva-vr/coupe.png)

- Le sol réel ne bouge jamais ; seul le sol **virtuel** change de hauteur. Pas de rampe ni d'escalier (monter une pente qu'on ne sent pas sous ses pieds donne la nausée).
- **Monter** : se mettre sur le monte-charge et s'accroupir 0,8 s (règle déjà codée pour La Fosse, seuil d'accroupi à 72 % de la taille du joueur). La plateforme monte en 1,5 s à vitesse constante, vignette légère.
- **En haut** : on marche normalement sur la tour et sur la passerelle (même hauteur partout), garde-corps translucides. **Un seul joueur à la fois sur le dessus de chaque tour** (compté par l'hôte, quel que soit le chemin) : si la tour est occupée, son monte-charge reste rouge et l'accès depuis la passerelle est fermé (le franchir = hors jeu, comme un décor). La passerelle peut porter plusieurs joueurs.
- **Redescendre** : revenir sur le monte-charge et s'accroupir (il redescend en 1,5 s), ou au bout de 8 s, ou en passant un garde-corps : **fondu au noir de 0,3 s, on se retrouve au sol, fondu de retour de 0,3 s** (aucun mouvement vertical vu, donc pas de nausée). La position au sol est la même (le sol réel n'a pas bougé) : si l'on se retrouve dans le bloc de la tour ou dans un décor, on est hors jeu jusqu'à en sortir, une flèche au sol montre la sortie la plus courte (1,1 m au plus pour la tour).
- Passer un garde-corps donne d'abord 1 s d'avertissement (garde-corps qui s'allume, vibration) avant le fondu : on ne tombe jamais par surprise.
- Après une redescente, le monte-charge ne reprend le même joueur qu'au bout de 5 s (pas de camping).
- Pourquoi monter : la caisse surprise est en haut, et le premier tir d'en haut prend +1 palier. Pourquoi ne pas rester : on est visible de partout et sans cache sur la passerelle.

**7. Objets (caisses surprise)**

Prendre la caisse (grip dessus) donne un objet au hasard, **pondéré en faveur de l'équipe menée** (F5). L'objet s'affiche sur la montre du poignet gauche, à côté des cœurs.

| Objet | Effet | Pour le waouh | Lot |
|---|---|---|---|
| **Balle bombe** | minuterie de 4 s qui ne court **que dans une main** (bip qui accélère) ; figée en vol et pendant le désamorçage (le bip devient une note tenue qui monte) ; une bombe lancée garde au moins 1,5 s ; une bombe attrapée étourdit son lanceur comme une autre balle ; une bombe sur un bouclier s'y colle et explose 0,5 s plus tard sans blesser personne, le bouclier est détruit ; explose au contact d'un joueur, ou 1,5 s après s'être collée au décor ; 1 cœur à tous les adversaires dans **2 m** (≈ 13 m², pas de tir allié en VR) ; se désamorce en 4 touches (2 mains puis 2 gâchettes tenues 0,5 s) et repart avec 3 s | mèche qui crépite, bip qui accélère, explosion à la couleur du lanceur, éclaboussure de peinture sur le décor | démo |
| **Bouclier** | disque d'énergie sur l'avant-bras d'une main, 8 s ou 1 coup ; **cette main ne peut ni attraper ni tenir de balle** (l'autre main peut tenir et lancer) ; le renvoi au bouclier n'étourdit personne ; dévie la balle ; si le choc arrive dans les 0,15 s après avoir **levé** le bouclier (main du bouclier qui avance de plus de 1 m/s vers la balle, bouclier face à elle à moins de 45°) : **renvoi** verrouillé sur le lanceur | éclats de verre, gong, renvoi en flamme | démo |
| **Balle géante** | balle de 3× la taille, 12 m/s ; 2 mains obligatoires pour l'attraper | elle écrase les étals au passage (effet visuel), son lourd | démo |
| **Bulle de ralenti** | lancée comme une balle, s'ouvre en bulle de 3 m pendant 4 s : toutes les balles adverses y vont à 40 % | ralenti visible, sons étirés, idéal pour les contres | démo |
| Leurre | un double holographique reste à sa place 5 s ; la visée auto adverse peut le choisir | le double « se brise » quand il est touché | lot 2 |
| Multi | 3 balles : 2 reviennent dans la main après chaque lancer (0,4 s) | son de flipper | lot 2 |
| Gel (la cage de KC) | la victime ne peut plus lancer pendant 2 s, mains prises dans la glace | givre sur les mains | lot 2 |
| Balle fantôme | traverse les décors, ne se surcharge pas | balle translucide qui « nage » dans les murs | lot 2 |

**8. Les petits trucs qui ajoutent du fun**

- **Annonceur** : « CONTRE ! », « DOUBLÉ ! », « PARFAIT ! », « BOMBE ! », voix courtes.
- **Arrêt sur image** de 80 ms au moment d'un coup ou d'une attrape parfaite (sur la balle et la traînée, jamais sur la caméra).
- **Peinture d'équipe** : chaque KO laisse une éclaboussure sur le décor, qui reste jusqu'à la fin de la manche ; à la fin, la carte raconte la manche.
- **Traînées par palier**, flamme au palier 3, et ralenti local sur la dernière attrape d'une manche.
- **Tribune** : foule autour de la place qui réagit aux contres et aux KO.
- Tout effet lumineux respecte l'option `reduce_flashes` de l'opérateur (`eva.cfg`).

### States and Transitions

**Joueur** :

| État | Entrée | Sortie |
|---|---|---|
| En jeu | réapparition, fin d'un autre état | — |
| Hors jeu (dans un décor) | tête dans un volume solide | tête hors du volume depuis 0,3 s → En jeu |
| Étourdi | sa balle (hors passe) est attrapée | 1,2 s (normale) ou 1,7 s (parfaite) → En jeu |
| Bloqué | attrape ratée sur une balle adverse, ou main fermée pendant une menace active sans balle (feinte) ; jamais sur un plot ou une balle au sol | 0,6 s → En jeu |
| Perché | monte-charge (accroupi 0,8 s) | retour au monte-charge, garde-corps passé ou 8 s → En jeu (fondu 0,3 + 0,3 s) |
| KO (fantôme) | 2e cœur perdu | entrée dans sa bande de départ après 3 s, ou 10 s → réapparition sur place, 2 s d'invulnérabilité |
| Hors zone | tête hors de la zone jouable | retour dans la zone → En jeu |
| Suivi perdu | le casque signale la perte de suivi | suivi revenu → En jeu ; au-delà de 5 s, un bot le remplace |

Étourdi et Bloqué n'empêchent jamais de marcher. Hors jeu et Hors zone désactivent les mains et laissent le joueur **touchable** (sinon reculer d'un pas hors de la zone servirait d'esquive). Seule une **perte de suivi signalée par le casque** rend intouchable (état Suivi perdu).

**Attrape** (commune, durées ci-dessus) : Prêt → Armé (grip, ou 2 grips, ou 2 grips + 2 gâchettes) → Attrapé (contact dans la fenêtre avec assez de touches) ou Bloqué (fenêtre écoulée alors qu'une balle adverse arrivait). C'est la machine à états de `04-gameplay-complet.md` § 3.9, avec le nombre de touches en plus.

### Interactions with Other Systems

- **Lancer (prototype)** : fournit vitesse au lâcher, effet et instant du lâcher ; ce système ajoute la cible (verrou) et l'infléchissement.
- **Réseau** : l'hôte tranche tout (verrou, attrapes, étourdis, objets, monte-charges). Le message de lancer porte en plus l'identifiant de la cible et le type de défense ; l'état d'objet tenu passe dans l'état du joueur.
- **Zones** : la carte partagée remplace la disposition « une zone par joueur » de `demo_2v2` ; la sécurité de bord reste par quart.
- **KcRules / MatchRules** : paliers, cœurs, manches, réapparition : inchangés.
- **Feedback / BallFx / sons** : nouvelles entrées pour contre, étourdi, objets, annonceur.

## Formulas

**F1. Remappage d'un casque sur la carte**

`p_jeu = R(θ) · (p_salle − O_q) + C` avec `O_q` le coin nord-ouest du quart *q* et `C` le coin nord-ouest de la carte (−7,5 ; −4) dans le repère de la salle (recalé), `θ` l'orientation commune (0 si tous les quarts ont la même orientation). Avec le recalage existant, le repère local du casque *est* déjà le repère du quart : `p_jeu = p_local + C`. Exemple : un joueur à 1,5 m du mur ouest et 2 m du mur nord de son quart est en (−6 ; −2) sur la carte, quel que soit son quart. Variables : `p_salle` (m), `O_q` (m), `θ` (°). Plages : |x| ≤ 7,5 m, |z| ≤ 4 m.

**F2. Choix de la cible (visée auto)**

Pour chaque adversaire *i* **en ligne de vue** depuis la main au lâcher (rayon vers le torse non coupé par un décor), et à plus de 1,2 m, `α_i = angle(v̂_lâcher, (c_i − p_lâcher))` avec `c_i` le centre du torse (tête − 0,35 m). Cible = argmin `α_i + 0,5°/m × d_i` parmi les adversaires avec `α_i ≤ θ_lock` (25°) et `d_i ≤ 15 m` (le terme de distance départage deux cibles proches en angle). Aucune cible : physique pure. Exemple : lancer à 10° de B1 (6 m) et à 13° de B2 (3 m) → 10 + 3 = 13 contre 13 + 1,5 = 14,5 : B1. La distance ne départage que des cibles presque alignées.

**F3. Vitesse d'une balle verrouillée**

`v = min( clamp(|v_lâcher|, 8, 16) × k, d / t_min )` en m/s, avec `k` = 1,2 pour un contre (plafond porté à 19 m/s) sinon 1, `d` la distance à la cible et `t_min` = 0,45 s. **Balle non verrouillée** : `v = min(|v_lâcher|, d_min / t_min)` avec `d_min` la distance au lâcher jusqu'au torse de l'adversaire le plus proche **parmi ceux à moins de 30° de la direction du lancer** (aucun : pas de ralentissement). **Renvoi de contre** : pas de `d / t_min`. La vitesse ne monte pas avec le palier en VR (c'est la fenêtre qui raccourcit). Un lancer plus mou que 8 m/s n'est pas verrouillé (lob ou passe ratée). Exemples : geste à 18 m/s vers une cible à 10 m → 16 m/s, 0,63 s de vol ; geste à 18 m/s vers une cible à 4 m → 8,9 m/s, 0,45 s de vol.

**F4. Infléchissement en vol**

Tant que le temps d'arrivée estimé `t_rest = d_restante / v` est supérieur à `t_libre` = 0,3 s, la direction tourne d'au plus `ω_h × Δt` (`ω_h` = 90°/s) vers le **point anticipé** `torse + v_cible × t_rest`, avec `v_cible` la vitesse horizontale de la cible lissée sur 0,3 s ; pendant cette phase la balle verrouillée ne subit pas la gravité. En dessous de 0,3 s, plus de virage, gravité 0,3 g normale (chute ≈ 0,13 m : le point visé est donc 0,15 m au-dessus du centre du torse). Le verrou tombe aussi si la ligne de vue est coupée 0,2 s. Exemple : cible à 10 m, balle à 16 m/s (0,63 s) : la balle suit pendant 0,33 s (jusqu'à 30° de virage) en visant là où la cible sera, puis file droit pendant 0,3 s. Marcher régulièrement ne protège donc pas ; **changer de direction** ou faire un pas de côté de 0,5 m pendant les 0,3 dernières secondes déplace le torse de 0,5 m par rapport au point visé, alors que le volume de touche fait 0,25 m de rayon : la balle passe à côté. L'effet du poignet (courbe) ne s'applique que pendant la phase libre des 0,3 dernières secondes, sinon le suivi l'effacerait ; il sert surtout aux balles non verrouillées.

**F5. Tirage des objets**

`w(objet) = w_base(objet) × (1 + 0,5 × écart)` pour les objets « forts » (bombe, bulle), `w = w_base` pour les autres, puis `P(objet) = w(objet) / Σ w`. `écart` = KO de retard de l'équipe dans la manche, de 0 à 2 (plafonné). Poids de base démo : bombe 30, bouclier 30, géante 20, bulle 20. Exemple à 2 KO de retard : bombe 60, bulle 40, bouclier 30, géante 20 → bombe 40 %, bulle 27 %, bouclier 20 %, géante 13 % (au lieu de 30/20/30/20).

**F6. Étourdi et contre**

![Frise du contre](img/eva-vr/contre.png)

Fenêtre de contre `t_contre` = 1,5 s depuis l'attrape. `t_étourdi` = 1,2 s (attrape normale) ou 1,7 s (parfaite). Frise d'un contre à 8 m : attrape à t = 0 ; réagir, armer et lâcher en VR ≈ 0,5 s (l'élan seul dure 0,2 à 0,3 s, `04` § 3.0) ; vol à 16 × 1,2 = 19 m/s (le contre ignore `t_min`) ≈ 0,42 s ; arrivée à t ≈ 0,92 s. Après une attrape normale, il reste ≈ 0,3 s de marge à 8 m, 0,12 s à 11 m, et plus rien au-delà de 13,3 m (diagonale 15,6 m) : de loin, le contre après une attrape normale peut être rattrapé, c'est assumé (il faut relancer vite et de près). Une **bombe** attrapée ajoute 0,5 s de désamorçage : son contre n'aboutit qu'après une attrape parfaite. Après une parfaite, ≈ 0,8 s de marge : un vrai « CONTRE ! ». Le lanceur étourdi peut toujours s'esquiver d'un pas (0,3 s de vol libre en fin de trajectoire, F4).

## Edge Cases

- **Deux joueurs au même endroit** (un de chaque équipe) : ils se traversent ; une balle qui arrive sur ce point touche **la cible verrouillée** seulement ; si aucune cible, le premier volume touché selon l'hôte.
- **Deux attrapes sur la même balle** (deux joueurs superposés) : l'hôte donne la balle au premier contact valide ; à égalité, la parfaite gagne, puis la cible verrouillée.
- **La cible meurt, passe hors jeu ou hors zone pendant le vol** : le verrou tombe, la balle continue tout droit (physique pure).
- **Viser quelqu'un qui est dans un décor (hors jeu)** : il reste touchable et verrouillable (la ligne de vue vers lui ignore le décor où il se trouve) ; la balle passe à travers ce décor uniquement pour cette cible (sinon on s'y cacherait).
- **Tir à bout portant** (avatars superposés) : pas de verrou sous 1,2 m, et la balle ralentie à `d / 0,45 s` reste attrapable.
- **Passe interceptée** : l'intercepteur gagne la balle (+1 palier si parfaite), le passeur n'est pas étourdi.
- **Joueur arrivé par la passerelle sur une tour libre** : il peut s'y tenir (il occupe alors la tour), mais pas prendre sa caisse.
- **Attraper en tenant une balle** : impossible ; la main libre peut seulement parer de la paume.
- **Bombe désamorcée à moitié** (2 mains mais gâchettes lâchées avant 0,5 s) : elle explose dans les mains, 1 cœur au porteur seulement.
- **Lancer depuis l'intérieur d'un décor** : impossible (mains grisées).
- **Balle au sol** : remonte en flottant à 1 m après 1,5 s. **Balle immobile 5 s ailleurs** (tour, passerelle, coin) : retour au plot le plus proche.
- **Balle hors de la carte** : réapparaît au plot central.
- **Étourdi en tenant une balle** : il la garde mais ne peut pas lancer avant la fin de l'étourdissement.
- **Bombe qui explose dans les mains** (minuterie écoulée) : 1 cœur au porteur seulement.
- **Bombe sur un joueur avec le bouclier** : il ne peut pas la désamorcer (une main prise) ; il peut la bloquer au bouclier (explosion sans dégâts, bouclier détruit).
- **Monte-charge pris par deux joueurs superposés** : un seul monte (réservation hôte), l'autre voit le monte-charge en rouge (occupé).
- **Perte de suivi du casque** : état Suivi perdu (intouchable, mains désactivées) jusqu'au retour du suivi ; trop long (> 5 s) = remplacé par un bot jusqu'à son retour. **Sortir de la zone jouable** n'est pas une perte de suivi : on reste touchable.
- **Fin des 8 s au milieu de la passerelle, au-dessus d'un étal** : fondu, on se retrouve au sol dans l'étal, donc hors jeu jusqu'à en sortir (flèche au sol).
- **Dérive du recalage** : recalage entre chaque manche ; décalage borné à 0,5 m / 5° (existant).
- **Joueur qui court** : vitesse de marche au-delà de 2,0 m/s (lissée 0,5 s) = mains coupées tant qu'il court (« On marche ! ») ; l'alerte de bord reste la sécurité. Règle de salle EVA à confirmer (§ Open Questions).
- **Moins de 4 joueurs** : les places vides sont prises par des bots (bots existants, qui devront apprendre le monte-charge).

## Dependencies

| Système | Sens | Ce qu'il apporte |
|---|---|---|
| Lancer VR (`prototypes/lancer-vr`, PR #45) | amont | vitesse, effet et instant du lâcher ; à intégrer au jeu une fois validé au casque |
| Zones et recalage (`ZoneManager`, `ZoneCalibration`) | amont | repère de chaque casque sur son quart, alerte de bord |
| Règles KC (`KcRules`, `MatchRules`) | amont | cœurs, paliers, manches, réapparition |
| Monte-charge (`LiftController`) | amont | montée, réservation, accroupi, durée max |
| Réseau hôte (`NetSession`, protocole) | amont | autorité sur verrou, attrapes, objets ; champ « cible » à ajouter |
| Mains et HUD au poignet (`GripGlove`, cœurs au dos de la main) | amont | cœurs et objet affichés sur la main gauche |
| Bots (`Bot`) | aval | doivent jouer sur la carte partagée et utiliser les tours |
| Game feel (`Feedback`, `BallFx`, sons) | aval | effets contre, étourdi, objets, annonceur |
| Mannequin Quaternius UAL | amont | avatars des joueurs |

## Tuning Knobs

Tous dans le bloc `rules` de la carte JSON (règle du projet : réglages de jeu dans les données), noms proposés :

| Réglage | Défaut | Plage sûre | Effet |
|---|---|---|---|
| `sharedQuarter` | true | — | active la carte partagée |
| `lockConeDegrees` | 25 | 15-35 | largeur de la visée auto |
| `passConeDegrees` | 35 | 25-45 | visée des passes |
| `homingDegreesPerSecond` | 90 | 45-150 | force de l'infléchissement (au-delà, plus d'esquive) |
| `lockMinSpeed` / `vrMaxBallSpeed` | 8 / 16 m/s | 6-10 / 12-20 | bornes de vitesse verrouillée |
| `minFlightSeconds` / `noLockUnder` / `minFlightCone` | 0,45 s / 1,2 m / 30° | 0,4-0,6 / 1-3 / 20-45 | anti bout portant |
| `homingFreeSeconds` | 0,3 s | 0,2-0,45 | fin de l'infléchissement avant l'impact (esquive) |
| `maxWalkSpeed` | 2,0 m/s (horizontale, lissée 0,5 s) | 1,8-2,5 | au-delà, mains coupées |
| `edgeSoft` / `edgeHard` | 1,0 / 0,5 m du bord réel | à valider avec EVA | alerte de bord graduée |
| `catchWindowByTier` / `perfectWindow` | 0,45 ; 0,40 ; 0,35 ; 0,30 / 0,20 s | ± 0,1 / 0,12-0,25 | difficulté de l'attrape par palier |
| `bombDefuseHold` / `bombRadius` | 0,5 s / 2 m | 0,3-0,8 / 1,5-3 | difficulté et puissance de la bombe |
| `twoHandTier` | 2 | 1-3 | palier à partir duquel il faut 2 mains |
| `twoHandMaxGap` | 0,4 m | 0,3-0,6 | écart max des mains pour l'attrape à 2 mains |
| `stunSeconds` / `perfectStunSeconds` | 1,2 / 1,7 | 0,9-1,5 / 1,4-2,2 | punition du lanceur (frise F6) |
| `counterWindow` / `counterSpeedFactor` / `counterMaxSpeed` | 1,5 s / 1,2 / 19 m/s | 1-2 / 1,0-1,3 / 16-20 | puissance du contre |
| `respawnMinSeconds` / `respawnWalkMaxSeconds` | 3 / 10 s | 2-5 / 6-15 | retour à pied du fantôme |
| `missedCatchLock` | 0,6 s | 0,4-0,9 | punition du raté |
| `kickoffBalls` / `kickoffCountdown` | 1 / 3 s | 1-2 / 2-5 | coup d'envoi en marchant |
| `sideBallsAt` / `padRecharge` / `maxBalls` | 15 s / 10 s / 3 | 5-30 / 6-20 / 2-4 | économie des balles |
| `specialDropAt` | 60 s | 30-90 | moment de la balle spéciale |
| `firstCrateAt` / `crateRespawn` | 20 s / 20 s | 10-40 / 15-40 | fréquence des objets |
| `perchMaxSeconds` / `liftCooldown` | 8 s / 5 s | 5-12 / 3-10 | temps en haut, anti-camping |
| `ghostInsideSolids` | true | — | règle « hors jeu dans un décor » |

## Visual/Audio Requirements

- Menace : liseré et marque à la couleur de l'équipe qui menace (décision du 22/10), qui s'allume **à l'armé du bras** de l'adversaire qui nous a dans son cône.
- Étourdi : étoiles au-dessus de la tête, mains grises, son « dong » ; visible de toute la carte.
- Hors jeu : silhouette lumineuse à travers les murs, vue en contours pour le joueur concerné.
- Objets : chacun a une silhouette et un son uniques, lisibles de 15 m.
- DA : Knockout City (PBR stylisé), pans de bois colorés ; palette d'équipes orange `#f2612d` / bleu `#2e86de`, lime `#d2f53c` en accent (DA Affiche).

## Game Feel

- Le **contre** est le moment roi : arrêt sur image 80 ms à l'attrape, vibration forte, bandeau et foule.
- Attrape parfaite : vibration courte et sèche, son clair, palier visible sur la balle.
- Une bombe dans les mains doit faire peur : bip qui accélère, vibration qui monte avec la minuterie.
- Jamais de secousse de caméra en VR (vignette à la place, existant).

## UI Requirements

- **Montre au poignet gauche** : 2 cœurs au dos de la main (interface aimée de jules), objet tenu, chrono de la manche.
- **Panneaux muraux** de score au bord de la carte (existant, chiffres de 25 à 30 cm).
- Annonces (balle spéciale, contre) posées **dans le monde**, jamais collées à la vue.

## Cross-References

- `/mnt/project-files/masterclasse/knockout-city/04-gameplay-complet.md` (règles KC, timings, matrice des contre-jeux, 7 décisions du 22/10)
- `/mnt/project-files/masterclasse/knockout-city/02-adaptation-vr-eva.md` (gestes et affichage VR)
- `docs/CHOIX-REGLES.md` (La Fosse, monte-charge, sécurité en salle)
- `prototypes/lancer-vr/` (PR #45, banc d'essai du geste)
- `maps/demo_2v2.json` (taille des quarts, bande neutre)

## Acceptance Criteria

1. Avec 4 casques dans 4 quarts, deux joueurs qui marchent vers le même point de la carte se croisent dans le jeu ; aucun ne sort de son quart (vérifié par le journal de positions).
2. Test automatique (lancers rejoués, sans casque, **effet du poignet à 0**) : 100 lancers à 14 m/s, écart angulaire tiré uniformément entre 0 et 20° (direction autour de l'axe uniforme), vers un mannequin immobile à 8 m en ligne de vue : au moins 90 touchent. Les mêmes lancers derrière un pan de bois : 0 verrou. Hors du cône : trajectoire identique à la physique pure à 1 cm près.
3. Test automatique : cible à 10 m, lancers verrouillés à 16 m/s (0,63 s de vol), mannequin qui fait un pas de côté de 0,5 m en 0,3 s. Pas déclenché à 0,25 s de l'impact : au plus 20 % de touches sur 100 lancers ; pas déclenché à 0,6 s de l'impact (juste après le lâcher) : au moins 80 % de touches (la balle le suit). Mannequin qui marche en continu à 1,5 m/s : au moins 80 % de touches ; le même qui fait demi-tour à 0,25 s de l'impact : au plus 40 %.
4. Une attrape réussie étourdit le lanceur (1,2 s, 1,7 s si parfaite ; ni attrape ni parade possible ; aucun étourdi sur une passe interceptée) ; un renvoi dans les 1,5 s part verrouillé sur lui, 20 % plus vite (jusqu'à 19 m/s), sans ralentissement de bout portant. Test rejoué : contre à 8 m lâché 0,5 s après l'attrape, arrivée avant la fin de l'étourdi 10 fois sur 10.
4 quater. Fermer la main pendant une menace active sans balle (feinte) bloque 0,6 s ; fermer la main sans menace (plot, balle au sol) ne bloque jamais.
4 quinquies. KO : le fantôme est intouchable ; il revient en jeu en entrant dans sa bande de départ, jamais avant 3 s ; à 10 s, il revient sur place avec 2 s d'invulnérabilité.
4 bis. Avec 100 ms de latence simulée entre l'hôte et un casque, une attrape faite 0,10 s avant l'impact est reconnue parfaite au moins 9 fois sur 10 (prédiction locale + rembobinage).
4 ter. Hors contre, aucune balle n'atteint un adversaire situé dans un cône de 30° autour du lancer en moins de 0,45 s, même lancée à 1 m de lui ; un adversaire à 2 m sur le côté (hors cône) ne ralentit pas un tir lointain.
5. Une balle chargée (palier 2) prise à une main est un raté : coup pris et bras bloqués 0,6 s ; à deux mains, elle est attrapée.
6. Une bombe n'est désamorcée qu'avec 2 grips dans sa fenêtre puis les 2 gâchettes tenues 0,5 s ; elle repart avec 3 s de minuterie ; lâcher trop tôt la fait exploser dans les mains (1 cœur au porteur).
6 bis. Bouclier : il dévie toute balle pendant 8 s ou 1 coup ; levé dans les 0,15 s avant le choc, il renvoie la balle verrouillée sur le lanceur. Balle géante : refusée à une main. Bulle : une balle adverse y va à 40 % de sa vitesse.
6 ter. Tirage F5 sur 10 000 caisses simulées : à 0 KO de retard, 30/30/20/20 % à ± 2 % ; à 2 KO de retard, 40/20/13/27 % (bombe/bouclier/géante/bulle) à ± 2 %.
7. Entrer dans un décor (colonne de 0,3 m du sol à la tête) met le joueur hors jeu, y compris en traversant un étal debout (ni attrape, ni lancer, toujours touchable) ; en sortir rend les mains en 0,3 s.
8. Le monte-charge fait monter en 1,5 s après 0,8 s accroupi ; jamais deux joueurs sur le dessus d'une même tour, même en arrivant par la passerelle ; au bout de 8 s ou après un garde-corps passé (1 s d'avertissement), fondu 0,3 + 0,3 s et retour au sol ; le premier tir d'en haut porte +1 palier, le second non.
9 bis. En maquette grise, le trajet de marche le plus court de chaque marque de départ jusqu'au centre (en contournant les décors) diffère de moins de 0,5 m entre les deux coéquipiers.
9. Une manche commence avec une seule balle au centre, prenable à GO ; un joueur qui marche de sa marque à la balle à 1,9 m/s n'a jamais les mains coupées (compte à rebours de 3 s lancé quand les 4 sont sur leur marque) ; les balles 2 et 3 n'apparaissent qu'à 15 s ; jamais plus de 3 balles normales ; une balle au sol remonte à 1 m en 1,5 s.
10. Sortir de la zone jouable coupe les mains et laisse touchable ; seule une perte de suivi rend intouchable.
11. Télémétrie de chaque partie (journal hôte) : KO par manche, part des KO sur contre, taux d'attrapes réussies par palier, taux de feintes qui bloquent, temps moyen sans balle par joueur, part des manches en prolongation. Cibles de départ pour la démo : 30 à 60 % d'attrapes réussies au palier 0, au moins 1 KO sur 5 sur contre, temps sans balle < 40 %.
12. Playtest à EVA, au moins 3 séances de 4 joueurs (12 joueurs ou plus) : au moins 75 % disent avoir réussi un contre, aucun ne signale de nausée en montant ou en redescendant d'une tour, aucun contact avec un mur ou un autre joueur dans la salle.

## Open Questions

| Question | Défaut pris en attendant | Qui tranche |
|---|---|---|
| Taille réelle du terrain de Troyes et de ses quarts | 15 × 8 m par quart (nos cartes actuelles) ; la carte se recalcule depuis `zoneWidth`/`zoneDepth` | mesure sur place, jules |
| Alerte de bord graduée (1,0 / 0,5 m au lieu de 1,5 m) | proposée ici, le code garde 1,5 m tant que ce n'est pas validé | EVA et jules |
| Hôte : un Quest joueur ou un PC dédié sur le réseau d'EVA ? (prises de plot et course au coup d'envoi sans rembobinage) | Quest hôte comme aujourd'hui ; un PC dédié est recommandé pour la salle | lead-programmer, jules |
| Bouclier + balle en main (parer et lancer en même temps) | permis avec l'autre main | playtest |
| Fréquence des objets (≈ 1 objet par joueur toutes les 40 s) | 2 tours actives, 20 s | playtest : baisser `crateRespawn` ou une seule tour active à la fois |
| Les débutants lisent-ils le palier assez vite pour choisir 1 ou 2 mains ? | traînée + son | télémétrie : taux de « pas assez de touches » |
| Comment EVA colocalise ses casques dans ses propres jeux (espace partagé ?) | carte d'un quart ; si EVA sait colocaliser des Quest, la carte pourrait grandir | question à EVA |
| Courir est-il permis dans les quarts EVA ? | non : mains coupées au-delà de 2,0 m/s, alerte de bord ; le coup d'envoi se fait en marchant | EVA |
| Règles des jeux maison d'EVA (murs traversables, ascenseurs, étages) | nos règles « hors jeu » et monte-charge | relevé sur place |
| Visée auto contre « physique pure » du prototype | la physique décide de la force et de l'effet, la visée auto de la cible (cône réglable, 0 = physique pure) | jules au casque |
| Vertige sur la passerelle à 2,4 m | garde-corps translucides, sol opaque ; passer à 1,8 m si des joueurs se figent | playtest |
| Les objets avantagent-ils trop l'équipe menée ? | +50 % par KO de retard, plafond 2 | playtest |
| 4v4 : 8 joueurs sur une carte d'un quart, c'est trop serré ? | 4v4 = 2 joueurs par quart (zones de 7,5 × 8 m) ; à retravailler | après la démo 2v2 |
