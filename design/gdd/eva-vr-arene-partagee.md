# Dogeball VR EVA : l'arène partagée

> **Status**: In Design
> **Author**: jules + Claude (fil « Concevoir le Knockout City VR d'EVA », 19/12/2026)
> **Last Updated**: 2026-12-19
> **Last Verified**: 2026-12-19
> **Implements Pillar**: Knockout City en vrai, avec son corps ; un jeu unique (VR EVA et PC)

## Summary

Le mode VR EVA de Dogeball : 2v2 (puis 4v4) sur Meta Quest, chaque joueur seul dans son quart du terrain EVA de Troyes, mais **tous superposés sur une seule carte de la taille d'un quart**. Dans le jeu on se croise, on se cache, on monte sur des tours ; dans la salle personne ne peut se percuter. Les règles sont celles de Knockout City adaptées au corps : **on arme le bras et la balle verrouille l'adversaire qu'on regarde**, **on charge en gardant le bras armé**, **l'attrape est une action à recharge qui punit le trop tôt et étourdit le lanceur quand elle réussit (contre)**, **trois niveaux de jeu sur un sol réel plat**, **plus la balle est forte, plus il faut de touches pour la parer**, et des **objets spectaculaires** (balle bombe, bouclier…).

> **Quick reference** — Layer: `Core` · Priority: `Vertical Slice` · Key deps: `Lancer VR (prototype lancer-vr), Zones/recalage, Règles KC (KcRules), Monte-charge (LiftController), Réseau hôte`

C'est **un seul jeu** : le prototype handball (`prototypes/lancer-vr`, PR #45) est le banc d'essai du geste ; son modèle de lancer est repris tel quel dans ce mode (§ Detailed Design, « Lancer »).

![Le terrain EVA en 4, une seule carte](img/eva-vr/remap.png)

## Overview

À EVA, la salle de Troyes est coupée en 4 quarts (15 × 8 m chacun dans nos cartes actuelles, **à mesurer sur place**). Les casques Quest ne partagent pas de repère commun : deux joueurs dans le même espace risqueraient de se percuter. Chaque joueur reste donc **dans son quart**, et le jeu **place les 4 quarts au même endroit** : la carte fait la taille d'un quart, la position de chaque joueur sur la carte est sa position dans son propre quart. On obtient un vrai free-roam à 4 sur une carte continue, avec couverts, tours et passerelle, sans aucun risque de collision réelle. Par-dessus, les règles de Knockout City (verrou au regard, charge, 2 cœurs, paliers, passes, attrapes parfaites, contres) et une couche arcade d'objets qui font « waouh ». Plus tard, si EVA l'accepte, tous les joueurs partageront le même terrain réel : les règles sont déjà faites pour que personne ne coure au même endroit (§ 9).

## Player Fantasy

« Je suis dans Knockout City. » Je regarde un adversaire, je mets le bras en arrière : clic, il est verrouillé ; je garde le bras armé, la balle s'allume, et je lâche : elle part sur lui. Je marche vraiment derrière un étal pour me cacher, je m'accroupis, je monte sur une tour et je tire d'en haut. Je vois le bras de l'adversaire armer, je ferme la main **au dernier moment**, je chope la balle, il est sonné, et je lui renvoie dans la foulée : **CONTRE !** Une bombe arrive : il faut les deux mains et les deux gâchettes pour la désamorcer et la renvoyer avant qu'elle explose. On rit, on crie, on se fait des passes : c'est un jeu de timing et d'équipe, pas de précision au millimètre.

## Detailed Design

### Core Rules

**1. Le terrain en 4, une seule carte (remappage)**

- La salle EVA est découpée en 4 quarts identiques, avec une bande neutre entre quarts (1,5 m, choix de jules du 22/10, déjà dans `demo_2v2`).
- La carte de jeu fait **exactement la taille d'un quart** (`zoneWidth` × `zoneDepth` de la carte JSON). Marge de sécurité de 0,5 m sur le pourtour : la zone jouable fait 14 × 7 m.
- Chaque casque est recalé sur le coin de son quart (recalage existant : 2 gâchettes tenues 2 s entre les manches, `ZoneCalibration`, borné à 0,5 m / 5°). Sa position dans le jeu est sa position dans le quart (formule F1). Les 4 quarts ont **la même orientation** : le « nord » de la carte est le même mur réel pour tout le monde, ce qui simplifie le briefing des joueurs. Les dragonnes des manettes sont obligatoires au briefing (on lance face au quart voisin).
- Conséquence : deux avatars peuvent occuper le même point de la carte. **Les avatars se traversent** (aucune collision entre joueurs). Un avatar à moins de 0,6 m de la tête d'un autre joueur devient translucide pour lui (pas d'avatar dans les yeux).
- **Les décors ne peuvent pas arrêter le corps** (le sol réel est vide). Une **main dans un décor** est désactivée (ni attrape, ni lancer, ni parade à travers un pan de bois). À 0,15 m d'un décor, son contour s'allume et la manette la plus proche vibre doucement : on ne s'y appuie pas. Entrer dans un décor solide met le joueur **hors jeu** : le test se fait sur une **colonne de 0,3 m de rayon du sol à la tête** (on ne suit que la tête et les mains ; la colonne évite de traverser un étal debout) : vue en contours, mains grisées, ni attrape ni lancer, silhouette lumineuse visible par tous à travers les murs, et il **reste touchable**. Il en sort en reculant ; l'état tombe 0,3 s après la sortie. Ça ne protège jamais : se cacher *dans* un mur est pire que derrière.
- Bord de la carte = bord du quart. L'alerte de bord existante (vibrations, clic grave) se déclenche aujourd'hui à 1,5 m du bord : sur une carte de 15 × 8 m, cela ferait vibrer la moitié de la surface. Ici elle est **graduée** : douce à 1,0 m du bord réel (0,5 m avant la limite de la zone jouable), forte à 0,5 m (limite de la zone jouable), et dessinée au sol (bande hachurée). C'est un changement de sécurité à valider avec EVA et jules (§ Open Questions). Hors de la zone jouable, mains désactivées.

**2. Format et déroulé d'une manche**

- Format VR EVA décidé par jules : **5 manches de 2 min**, manche gagnée à **3 KO**, à 2:00 l'équipe qui a le plus de KO gagne la manche, prolongation de 30 s à mort subite seulement en cas d'égalité (encore à égalité : l'équipe qui a le plus d'attrapes dans la manche gagne, puis pile ou face), match au meilleur des 5 (fin à 3 manches gagnées), pause 20 s entre manches (recalage pendant la pause).
- **Coup d'envoi sans ruée.** Une balle au centre que tout le monde court chercher ne marche pas dans le mode « tous sur le même terrain » (§ 9) : les joueurs se rentreraient dedans. Le coup d'envoi est donc le même dans les deux modes : **chaque équipe démarre avec une balle déjà dans la main d'un de ses joueurs** (A1 et B1 à la manche 1, A2 et B2 à la manche 2, et ainsi de suite). Le compte à rebours de 3 s ne part que quand les 4 joueurs sont sur leur marque de départ (orange à l'ouest, bleu à l'est, à 1,6 m du bord pour rester hors de l'alerte de bord), ou au bout de 15 s d'attente (un absent garde les mains coupées jusqu'à ce qu'il touche sa marque). À GO, tout le monde avance : le premier moment fort est un **duel de positionnement et de feintes**, pas une course.
- **Balle 3** : à **15 s**, le **lanceur central** (un canon sur le plot central) l'envoie en cloche vers le plot de l'équipe qui a le moins de balles (à égalité : l'équipe menée, sinon à tour de rôle). **Jamais plus de 3 balles normales** en jeu à 4 joueurs : la possession compte.
- **Réservation de balle** : une balle libre qui apparaît (plot, lanceur, balle remontée du sol) est **réservée 2 s au joueur le plus proche** de l'équipe à qui elle est destinée : elle brille à sa couleur, elle porte un cadenas gris hachuré pour les autres (pas de rouge, trop proche de l'orange d'équipe), et eux ne peuvent pas la prendre. Personne ne se dispute une balle au même endroit, ce qui protège le mode terrain commun.
- **Plots d'équipe** : un plot de chaque côté (§ 5). Quand il y a moins de balles en jeu que le maximum (`maxBalls` = 2 avant la balle 3 du lanceur à 15 s, 3 ensuite), une balle réapparaît au bout de 5 s sur le plot de l'équipe qui en a le moins.
- **Aucune balle ne reste au sol** : une balle posée plus de 1,5 s sous 0,6 m remonte en flottant à 1 m (comme dans Sparc, personne ne se penche au ras du sol). Une balle immobile 5 s ailleurs que dans une main (tour, passerelle, coin) retourne au plot de l'équipe qui a le moins de balles. Hauteurs comptées depuis le sol virtuel sous la balle.
- **Compter les balles d'une équipe** : une balle tenue ou en vol appartient à son dernier porteur ; une balle libre (au sol, qui flotte, sur un plot) n'appartient à personne.
- **Pas de balle gardée** : après 6 s dans la même main sans lancer, la balle clignote et bipe ; à 8 s elle s'échappe et retourne au plot adverse (règle anti-attente, le contre-pouvoir de l'étourdi qui rend le tir risqué).
- **On tient une seule balle.** Tant qu'on tient une balle, **on ne peut pas attraper** (règle KC) : la main libre ne peut que parer de la paume.
- À **1:00**, une **balle spéciale** est annoncée 5 s à l'avance (voix + compte à rebours au-dessus du lanceur central), puis le lanceur l'envoie (en démo, c'est toujours une **balle bombe**, hors du compte de `maxBalls`, et seulement à partir de la manche 3 comme les autres objets) vers le plot de l'équipe menée (à égalité, à tour de rôle), avec la même réservation de 2 s.
- Sur chaque tour, une **caisse surprise** apparaît à **20 s** de jeu, puis 20 s après chaque prise : elle donne un objet (§ Objets). Chaque équipe a « sa » tour près de son départ. **Une caisse ne peut être prise que par un joueur monté par le monte-charge de cette tour** (passer par la passerelle ne suffit pas) : aller voler la caisse adverse oblige à traverser la carte jusqu'au monte-charge adverse (≈ 10 m), c'est un raid voulu, risqué et payant.
- 2 cœurs par joueur, 1 cœur par coup. **KO en free-roam** (on ne peut pas téléporter un corps réel) : le joueur devient **fantôme** (intouchable, mains coupées, décor en gris partiel, décision du 22/10) et **rentre à pied** dans sa bande de départ, guidé par une ligne au sol. Il revient en jeu en y entrant, 3 s au plus tôt après le KO (≈ 4 s depuis le centre, proche des 5 s de KC). S'il n'y est pas au bout de 10 s, il revient sur place avec 2 s d'invulnérabilité. Régénération d'un cœur après 10 s sans être touché (décision n° 5 du 22/10).
- **Mains coupées si l'on court** : au-delà de 2,0 m/s (vitesse horizontale de la tête lissée sur 0,5 s, pour ne pas punir un accroupi ou un pas d'esquive), « On marche ! » s'affiche sur la montre.

**3. Lancer : armer, verrouiller, charger, lâcher (comme Knockout City)**

![Lancer](img/eva-vr/lancer.png)

Le cycle est celui de KC, fait avec le bras :

1. **Armer** : la main qui tient la balle passe derrière le plan des épaules (le bras part en arrière) **et reste au-dessus de « tête − 0,35 m »** (se pencher en avant n'arme pas). Le « plan des épaules » est le plan vertical qui passe par la tête, orienté par le seul lacet du regard (les épaules ne sont pas suivies). La charge est figée dès que la main repart vers l'avant à plus de 1 m/s : le geste de lancer ne la remet jamais à zéro. Hystérésis contre la dérive du suivi (la main est hors des caméras du Quest 2) : armé à 5 cm derrière le plan, désarmé seulement à 15 cm devant pendant 0,1 s ; la charge est gardée si le suivi de la manette décroche moins de 0,5 s.
2. **Verrouiller** : dès l'armé, le jeu verrouille **l'adversaire que l'on regarde** : le plus proche du centre du regard (direction du casque) dans un cône de 20°, **en ligne de vue** et à moins de 15 m (F2). Un cercle à la couleur de l'équipe s'affiche sur lui, avec un petit son de verrou ; lui voit l'alerte de menace. Regarder ailleurs (plus de 25° pendant 0,2 s) change de cible. Un **obstacle** entre la main et la cible coupe le verrou : le cercle devient gris barré, « bloqué ».
3. **Charger** : garder le bras armé fait monter la balle d'un palier toutes les 0,5 s, jusqu'au **palier 2 en 1 s** ; le palier 2 tenu plus de 1,5 s **surchauffe** et retombe au palier 1 (la charge a un coût, l'alerte adverse ne reste pas allumée gratuitement) (vibration à chaque palier, un anneau de plus autour de la balle). Le palier 3 ne vient que de l'attrape parfaite ou du perché, ajoutés à la charge (comme le « surchargé » de KC) ; une passe ne monte jamais au-delà du palier 1. Plus le palier est haut, **plus la balle part vite** (F3) : c'est la règle de KC, on ne raccourcit pas la fenêtre d'attrape.
4. **Lâcher** : le geste vers l'avant lance. Si une cible est verrouillée et que le geste part vers elle (à moins de 60° de sa direction), la balle **part droit vers le point anticipé** de la cible (la hauteur de départ vient du geste), puis la suit en vol (F4) ; sinon elle suit la physique pure du geste (cloche par-dessus un étal, rebond sur un mur, lancer à l'aveugle). En vol, la balle verrouillée ne contourne rien : un décor sur sa route **l'arrête**, et se cacher marche.

- **Force et effet viennent du corps** : on reprend le modèle du prototype handball (pic de vitesse du point de la balle dans les 200 ms avant le lâcher, effet = rotation de la main). La vitesse du geste compte (un lancer mou part mou) ; la charge la multiplie (F3).
- **Esquive** : la balle verrouillée ne vire plus dans les 0,3 dernières secondes (F4) : un vrai pas de côté au dernier moment fait rater.
- **Pas de tir à bout portant** : **toute** balle met au moins 0,45 s à atteindre un adversaire situé dans son axe (cône de 30°) : elle est ralentie au lâcher (F3). Sous 1,2 m il n'y a pas de verrou. Une balle est **intangible pour les joueurs sur son premier 1,2 m** : se coller dans l'avatar adverse (on se traverse) ne donne aucun coup imparable, et se placer dans l'axe d'un lanceur ne ralentit pas ses tirs (le ralentissement ne compte que les adversaires à plus de 1,2 m). Le vol minimal est de 0,45 s au lieu des 0,5 s de la référence KC (`04` § 3.0) parce que la carte ne fait que 14 m.
- **Passe** : regarder un coéquipier en armant (cône de 35°) verrouille la passe : balle en cloche guidée vers ses mains (vitesse de vol `v_passe` = clamp(|v_lâcher|, 6, 10) m/s, sommet de la cloche à 0,6 m au-dessus de la droite main-mains ; si le receveur tient déjà une balle, la passe n'est pas verrouillée et suit la physique pure), +1 palier plafonné au palier 1 (décision n° 1 du 22/10). Une passe s'intercepte par n'importe quelle attrape adverse (décision n° 3). **Passe décisive** : celui qui reçoit et relance dans la seconde a un verrou au regard **immédiat**, sans attendre l'armé ni la charge, dans un cône de 30° (tir croisé). **Recevoir une passe** : elle se prend sans recharge, en fermant une main libre quand elle arrive à moins de 0,5 m ; un grip trop tôt ne désarme pas.
- **Feinte** : armer et faire le geste sans lâcher (grip gardé) ; la charge est remise à zéro. L'adversaire verrouillé voit l'alerte de menace dès l'armé ; un lancer sans armé (par en dessous, cloche) déclenche l'alerte au lâcher. Une feinte fait perdre son attrape à celui qui la tente trop tôt (§ 4) : c'est le moment où le coéquipier du feinteur tire.
- **Perché** (en haut d'une tour ou de la passerelle) : la première balle lancée d'en haut prend +1 palier (règle existante de La Fosse) ; le bonus revient à chaque nouvelle montée.
- **Lecture du palier** : codée par la **forme** (0, 1, 2 anneaux autour de la balle, flamme au palier 3) et le son, pas par la couleur, qui est réservée aux équipes (lisible pour les daltoniens) ; traînée de plus en plus longue, et sifflement de plus en plus aigu. Vitesses en VR de 8 à 17 m/s (F3), 19 m/s pour un contre : la carte fait 14 m, il faut garder du temps de réaction.

**4. Défense : un jeu de timing, plus la balle est forte, plus il faut de touches**

![Défense](img/eva-vr/defense.png)

| Balle qui arrive | Pour l'attraper | Fenêtre | Parfaite |
|---|---|---|---|
| Normale, palier 0-1, passe | **1 main** : grip fermé au contact | 0,45 s avant l'impact | 0,20 s |
| Chargée (palier 2-3), balle géante | **2 mains** : les 2 grips, mains à moins de 40 cm l'une de l'autre | 0,45 s | 0,20 s |
| Bombe | **2 mains** pour la prendre (une attrape à une main, ou la bombe qui touche le corps ou la main, la fait exploser) (fenêtre 0,45 s), **puis les 2 gâchettes tenues 0,5 s** pendant que le bip s'accélère : c'est le désamorçage, 4 touches en deux temps | 0,45 s + 0,5 s | aucune (la bombe ne se surcharge pas) |

- **Parfaite** : l'attrape est parfaite si la main se ferme 0,20 s ou moins avant l'impact (`t_impact − t_fermeture ≤ 0,20 s`).
- **Balle verrouillée et autres joueurs** : elle touche tout adversaire du lanceur sur son trajet, sauf à moins de 0,8 m de la cible, où seule la cible compte.
- **Une ou deux mains** : aux paliers 0-1, attraper à deux mains marche mais **ne donne jamais de parfaite** (la parfaite récompense la prise à une main) : « toujours deux mains » n'est pas une stratégie gagnante.
- **L'attrape est une action à recharge, comme une parade de jeu de combat.** Fermer la main (ou les deux) **ouvre la fenêtre de 0,45 s** ; seul compte l'instant où la main se ferme, garder le grip serré ne la prolonge pas. Si aucune balle n'arrive dans la fenêtre, on est **désarmé** : mains grises pendant 0,6 s (≈ 1,05 s depuis l'appui, comme les 0,92 s de KC), **aucune attrape ni parade possible** : une balle qui entre dans la capsule pendant ce temps **touche à coup sûr** (l'esquive d'un pas reste possible, rien n'aimante la balle). La recharge s'affiche sur la montre (anneau qui se remplit). Partir trop tôt est donc puni ; c'est ce qui fait marcher la feinte.
- Fermer la main **près d'une balle libre** (à moins de 0,3 m, plot ou balle qui flotte) est un ramassage, pas une attrape : aucune recharge. De même, prendre une caisse ou sortir un objet de la montre n'ouvre aucune fenêtre d'attrape et ne désarme jamais.
- **Attrape réussie = le lanceur est étourdi** : 1,2 s (normale) ou 1,7 s (parfaite). C'est un ajout à KC (où l'attrape n'étourdit pas), demandé par jules pour créer le « reverse ». Une **passe interceptée** n'étourdit pas le passeur (la passe resterait sinon trop risquée). Étourdi = mains grisées, étoiles au-dessus de la tête (visibles par tous), vibration longue, **ni attrape, ni parade de la paume, ni lancer** ; le corps reste libre (on ne bloque jamais le corps d'un joueur en VR) : il peut encore s'esquiver d'un pas ou se cacher. Ces durées tiennent compte du temps réel d'un renvoi en VR (armer et lâcher ≈ 0,5 s, vol ≈ 0,5 s : frise F6).
- **Contre** : pendant 1,5 s après une attrape, le renvoi de celui qui a attrapé est verrouillé sur le lanceur étourdi et part à **19 m/s fixes**, au-delà du plafond de 17 m/s, quel que soit le palier, **sans le ralentissement anti bout portant ni la zone intangible du premier 1,2 m** (le lanceur étourdi n'a de toute façon pas de mains). Bandeau « CONTRE ! » posé dans le monde au-dessus du lanceur, son de foule. Une attrape parfaite donne en plus +1 palier à la balle (qui cumule, décision n° 2) : il compte pour un tir hors contre, la vitesse du contre reste 19 m/s.
- **Raté** : fermer trop tôt, fermer sur une feinte, ou pas assez de touches pour la balle qui arrive (1 main sur une balle chargée) : désarmé 0,6 s après la fin de la fenêtre (décision n° 4 du 22/10) et le coup est pris.
- **Garde du corps** : un coéquipier peut attraper ou parer un contre visé sur son partenaire étourdi (il doit être sur la trajectoire). C'est voulu. Mais on ne peut pas attraper une balle verrouillée sur un coéquipier situé à moins de 0,8 m de soi (pas de « bouclier humain » permanent en se superposant).
- **Deux mains** : les deux grips doivent se fermer à 0,1 s d'écart au plus ; la fenêtre part du premier. Une main qui porte le bouclier ne compte pas : avec un bouclier, une balle de palier 2-3 ne peut que se parer au bouclier.
- **Volumes** : on est touché dans une capsule de 0,25 m de rayon de la tête au bassin (tête comprise, bras non), à laquelle s'ajoute le rayon de la balle (0,09 m, taille 3) : une balle touche si son centre passe à moins de 0,34 m de l'axe ; le pas de côté de 0,5 m de F4 reste donc une esquive. Toute balle avance par **test de collision balayé** (ShapeCast) sur l'hôte : à 19 m/s elle fait 0,32 m par pas de physique à 60 Hz, presque l'épaisseur d'un pan de bois (0,35 m) : sans balayage, elle le traverserait de temps en temps. On attrape dans le volume existant de la main (0,3 m + aimant de 0,5 m, `Assist`).
- **Parade** : la paume ouverte qui frappe la balle la dévie (existant) si la main avance vers elle à **1,5 m/s au moins**, sans aimant (contact réel avec le volume de la main) et seulement jusqu'au **palier 2** (au palier 3 et sur la bombe, la paume est touchée comme le corps). La parade (et sa punition) n'est jugée que si une balle adverse doit passer à moins de 1 m de la main dans les 0,45 s : alors une paume qui balaie sans toucher la balle met désarmé 0,6 s, comme une attrape ratée ; le reste du temps, bouger les mains ne compte pas (contre-bras d'un lancer, bras qui se balancent) ; taper partout n'est donc pas une défense gratuite. Le **bouclier** (objet) dévie tout. Une parade évite le coup mais ne gagne pas la balle et n'étourdit personne.
- **Esquive** : un vrai pas de côté, s'accroupir, ou passer derrière un décor (la balle verrouillée ne le contourne pas). La visée auto n'infléchit plus la balle dans les 0,3 dernières secondes (F4) : un pas de côté de 0,5 m à ce moment-là fait rater.
- **Latence** : l'hôte est un Quest, les autres jouent avec 50 à 100 ms de retard. Le casque qui attrape **prédit** son attrape (la balle colle tout de suite à la main, vibration) et l'hôte la **valide en rembobinant** la position de la balle de la latence mesurée (rembobinage borné en temps à la latence mesurée, 150 ms au plus, puis tolérance de 0,5 m ; la tolérance actuelle « vitesse × 0,12 s, 2 m » est trop large à 17 m/s). Refus de l'hôte = la balle repart de la main, « raté » affiché. **Touche contre attrape** : l'hôte ne confirme une touche qu'après un délai de grâce égal à la latence du défenseur (150 ms au plus) ; une attrape valide reçue pendant ce délai l'annule. La fenêtre de 0,45 s est jugée sur **ce que voit le défenseur** (son horloge, balle affichée chez lui), puis validée par le rembobinage : la latence ne la raccourcit pas. Le vol minimal `t_min` reste donc à 0,45 s. Un PC dédié comme hôte sur le réseau d'EVA reste recommandé (moins de latence, Quest joueurs déchargés).

**5. La carte « Les Pans de Bois »**

![Plan de la carte](img/eva-vr/plan.png)

Un clin d'œil à Troyes : place de marché aux maisons à pans de bois, couleurs vives, dans la DA Knockout City (PBR stylisé). Carte **symétrique par rotation de 180°** autour du centre (équité entre équipes). Coordonnées en mètres, origine au centre, x vers l'est, z vers le sud :

| Élément | Où | Hauteur | Rôle |
|---|---|---|---|
| Départs orange / bleu | bandes x ∈ [−7 ; −5,6] et [5,6 ; 7], marques de départ en (∓5,9 ; ∓2,2) et (∓5,9 ; ±2,2) | sol | coup d'envoi et retour des fantômes, protégés par un pan de bois |
| Pans de bois (4) | x ∈ [−5,4 ; −5,05], z ∈ [−1,1 ; 1,1] et symétrique ; x ∈ [−1,6 ; −1,25], z ∈ [−0,2 ; 1,6] et symétrique | 2,2 m | cache debout, coupe les lignes de tir longues |
| Étals (4) | (−3,4…−2,0 ; 0,9…1,4), (−1,6…0 ; −2,8…−2,4) et leurs symétriques | 1,2 m | cache accroupi (tête accroupie ≈ 1,1 m), invite aux cloches |
| Terrasses (2) | x ∈ [0,6 ; 3,4], z ∈ [−3,0 ; −1,6] et sa symétrique | 1,2 m (niveau 1) | balcon intermédiaire : voir par-dessus les étals, cache à mi-hauteur |
| Tuyaux à joueur (2) | bout ouest de la terrasse nord, x ∈ [0,6 ; 1,2], z ∈ [−2,2 ; −1,6], et symétrique | sol ↔ 1,2 m | montée et descente express (§ 6) ; la terrasse y a une **niche ouverte** de 0,6 × 0,6 m : au sol on y entre sans être hors jeu, en haut le couvercle du tuyau fait partie de la terrasse |
| Bouches à balle (2) | une sur chaque terrasse, reliées sous la place | 2,2 m | tir surprise : la balle ressort de l'autre terrasse |
| Tours (2) | centres (−3,5 ; −1,8) et (3,5 ; 1,8), 2,2 × 2,2 m, à 1,1 m du bord réel | 2,4 m | cache + perchoir, caisse surprise en haut |
| Monte-charges (2) | collés à chaque tour, x ∈ [−4,6 ; −3,4], z ∈ [−0,7 ; 0,5] et leur symétrique, 1,2 × 1,2 m | sol → 2,4 m | seule façon de monter |
| Passerelle | du coin (−2,4 ; −0,7) au coin (2,4 ; 0,7), en diagonale au-dessus du centre, 5 m de long, 1 m de large | 2,4 m | traverser la carte en hauteur, exposé |
| Lanceur central | (0 ; 0), sous la passerelle | canon à 1,1 m | envoie la balle 3 à 15 s et la balle spéciale à 1:00 vers un plot d'équipe ; personne n'a de raison d'y aller |
| Plots d'équipe (2) | orange (−4,2 ; 2,5), bleu (4,2 ; −2,5) | balle à 1,1 m | réapparition des balles, avec réservation de 2 s |

**6. La verticalité sur un sol réel tout plat**

![Coupe](img/eva-vr/coupe.png)

- Comme dans KC, la carte se joue sur **trois niveaux** : le sol (niveau 0), les terrasses (niveau 1, 1,2 m) et les tours avec la passerelle (niveau 2, 2,4 m). Chaque niveau voit et cache différemment : un étal cache du sol mais pas d'une terrasse, une terrasse cache du sol mais pas d'une tour.
- Le sol réel ne bouge jamais ; seul le sol **virtuel** change de hauteur. Pas de rampe ni d'escalier (monter une pente qu'on ne sent pas sous ses pieds donne la nausée).
- **Tuyaux à joueur** (les tubes de KC, adaptés) : on entre dans la bouche du tuyau et on s'accroupit 0,5 s (recharge finie ; arriver en haut sur le couvercle ne redéclenche donc rien), on est aspiré (son, vibration, fondu à 50 % de 0,3 s, jamais au noir complet) et on ressort **au même endroit, un niveau plus haut** (ou plus bas en entrant par la bouche du haut), fondu de retour 0,3 s, recharge 3 s. **Pas de tuyau qui déplace à l'horizontale** : le corps réel ne bouge pas, alors un saut horizontal décalerait la carte par rapport au quart réel, et le joueur pourrait marcher vers un mur réel en croyant avoir de la place. La règle vaut aussi pour le mode terrain commun.
- **Terrasses** : on y monte par le tuyau ; on en redescend par le tuyau, en franchissant le bord (1 s d'avertissement, puis fondu à 50 %) ou automatiquement au bout de 10 s (pas de camping).
- **Bouches à balle** : les tuyaux horizontaux transportent **la balle**, pas les joueurs. On lance dans la bouche de sa terrasse, la balle ressort 0,5 s plus tard par la bouche de l'autre terrasse et garde son verrou si la cible est en ligne de vue depuis la sortie. Un tir qui arrive de dos : à surveiller au playtest.
- **Monter** : se mettre sur le monte-charge et s'accroupir 0,8 s (règle déjà codée pour La Fosse, seuil d'accroupi à 72 % de la taille du joueur). La plateforme monte en 1,5 s à vitesse constante, vignette légère.
- **En haut** : on marche normalement sur la tour et sur la passerelle (même hauteur partout), garde-corps translucides. **Un seul joueur à la fois sur le dessus de chaque tour** (compté par l'hôte, quel que soit le chemin) : si la tour est occupée, son monte-charge porte le cadenas gris hachuré et l'accès depuis la passerelle est fermé (le franchir = hors jeu, comme un décor). La passerelle peut porter plusieurs joueurs.
- **Redescendre** : revenir sur le monte-charge et s'accroupir (il redescend en 1,5 s), ou au bout de 8 s, ou en passant un garde-corps : **fondu à 50 % (jamais au noir complet : on marche) de 0,3 s, on se retrouve au sol, retour en 0,3 s** (aucun mouvement vertical vu, donc pas de nausée). La position au sol est la même (le sol réel n'a pas bougé) : si l'on se retrouve dans le bloc de la tour ou dans un décor, on est hors jeu jusqu'à en sortir, une flèche au sol montre la sortie la plus courte (1,1 m au plus pour la tour).
- Passer un garde-corps donne d'abord 1 s d'avertissement (garde-corps qui s'allume, vibration) avant le fondu : on ne tombe jamais par surprise.
- Après une redescente, le monte-charge ne reprend le même joueur qu'au bout de 5 s (pas de camping).
- Pourquoi monter : la caisse surprise est en haut, et le premier tir d'une tour ou de la passerelle prend +1 palier (pas depuis une terrasse, qui sert surtout à voir et à tirer par-dessus les étals). Pourquoi ne pas rester : on est visible de partout et sans cache sur la passerelle.

**7. Objets (caisses surprise)**

Prendre la caisse (grip dessus) donne un objet au hasard, **pondéré en faveur de l'équipe menée** (F5). L'objet s'affiche sur la montre du poignet gauche, à côté des cœurs. **Pour le sortir** : main droite vide, retourner le poignet gauche (montre vers soi) et fermer le grip droit au-dessus de la montre ; la bombe apparaît dans la main droite, le bouclier se fixe sur l'avant-bras gauche. Impossible en tenant une balle (on ne tient qu'un objet ou qu'une balle). Un objet non sorti au bout de 20 s, ou au KO, est perdu. Option « gaucher » : montre et gestes en miroir.

| Objet | Effet | Pour le waouh | Lot |
|---|---|---|---|
| **Balle bombe** | minuterie de 4 s qui ne court **que dans une main** (bip qui accélère) ; figée en vol et pendant le désamorçage (le bip devient une note tenue qui monte) ; une bombe lancée garde au moins 1,5 s ; une bombe attrapée étourdit son lanceur comme une autre balle ; une bombe sur un bouclier s'y colle et explose 0,5 s plus tard sans blesser personne, le bouclier est détruit ; explose au contact d'un joueur, ou 1,5 s après s'être collée au décor ; 1 cœur à tous les adversaires dans **2 m** (≈ 13 m², pas de tir allié en VR) ; se désamorce en 4 touches (2 mains puis 2 gâchettes tenues 0,5 s) et repart avec 3 s | mèche qui crépite, bip qui accélère, explosion à la couleur du lanceur, éclaboussure de peinture sur le décor | démo |
| **Bouclier** | disque d'énergie sur l'avant-bras d'une main, 8 s ou 1 coup ; **cette main ne peut ni attraper ni tenir de balle** (l'autre main peut tenir et lancer) ; le renvoi au bouclier n'étourdit personne ; dévie la balle ; si le choc arrive dans les 0,15 s après avoir **levé** le bouclier (main du bouclier qui avance de plus de 1 m/s vers la balle, bouclier face à elle à moins de 45°) : **renvoi** verrouillé sur le lanceur, à la vitesse de la balle reçue (17 m/s au plus) | éclats de verre, gong, renvoi en flamme | démo |
| **Balle géante** | balle de 3× la taille, 12 m/s ; 2 mains obligatoires pour l'attraper | elle écrase les étals au passage (effet visuel), son lourd | lot 2 |
| **Bulle de ralenti** | lancée comme une balle, s'ouvre en bulle de 3 m pendant 4 s : toutes les balles adverses y vont à 40 % | ralenti visible, sons étirés, idéal pour les contres | lot 2 |
| Leurre | un double holographique reste à sa place 5 s ; la visée auto adverse peut le choisir | le double « se brise » quand il est touché | lot 2 |
| Multi | 3 balles : 2 reviennent dans la main après chaque lancer (0,4 s) | son de flipper | lot 2 |
| Gel (la cage de KC) | la victime ne peut plus lancer pendant 2 s, mains prises dans la glace | givre sur les mains | lot 2 |
| Balle fantôme | traverse les décors, ne se surcharge pas | balle translucide qui « nage » dans les murs | lot 2 |

**Démo progressive** : aux manches 1 et 2, pas de caisses ni de tuyaux ni de bouches à balle (le monte-charge seul fait la verticalité) ; tout s'ouvre à la manche 3, annoncé par la voix. Les débutants apprennent d'abord verrou, charge, attrape et contre.

**8. Les petits trucs qui ajoutent du fun**

- **Annonceur** : « CONTRE ! », « DOUBLÉ ! », « PARFAIT ! », « BOMBE ! », voix courtes.
- **Arrêt sur image** de 80 ms au moment d'un coup ou d'une attrape parfaite (sur la balle et la traînée, jamais sur la caméra).
- **Peinture d'équipe** : chaque KO laisse une éclaboussure sur le décor, qui reste jusqu'à la fin de la manche ; à la fin, la carte raconte la manche.
- **Traînées par palier**, flamme au palier 3, et ralenti local sur la dernière attrape d'une manche.
- **Tribune** : foule autour de la place qui réagit aux contres et aux KO.
- Tout effet lumineux respecte l'option `reduce_flashes` de l'opérateur (`eva.cfg`).

**9. Plus tard : tous sur le même terrain (si EVA l'accepte)**

La démo sépare les joueurs en quarts. Si EVA accepte que les 4 (puis 8) joueurs partagent le même espace réel, il faudra que les casques partagent un repère commun (ancres spatiales partagées, ou la méthode d'EVA pour ses propres jeux). Le design est fait pour passer d'un mode à l'autre sans changer les règles :

| Règle | Démo (quarts superposés) | Terrain commun |
|---|---|---|
| Taille de la carte | 1 quart (15 × 8 m) | tout le terrain (≈ 30 × 16 m) : « Les Pans de Bois » en grand format, ou 2 cartes d'un quart côte à côte |
| Avatars | se traversent | ne se traversent plus : ce sont de vraies personnes |
| Distance entre joueurs | aucune contrainte | **bulle de sécurité** : à moins de 1,5 m d'un autre joueur, vibration et contour de son avatar ; à moins de 0,8 m, mains coupées pour les deux (personne n'a intérêt à se rapprocher) |
| Coup d'envoi | balle dans la main d'un joueur par équipe | identique (aucune ruée) |
| Balles libres, plots, caisses | réservation 2 s au plus proche | identique, **et** jamais deux joueurs réservés sur le même objet |
| Monte-charges, tuyaux | un joueur à la fois | un joueur à la fois, et la bouche est interdite (rouge) si quelqu'un se tient à moins de 1 m |
| Tacle, poussée | aucun | aucun (jamais de contact physique) |
| Décors | traversables, « hors jeu » dedans | identique (ils restent virtuels) |

Tout ce qui attire deux joueurs au même point est donc banni dès la démo : pas de balle au centre à aller chercher, pas d'objet sans réservation, pas de goulot obligatoire.

**10. Autres idées de Knockout City et propositions**

| Idée | En VR | Lot |
|---|---|---|
| **Super tir d'équipe** (l'« Ultimate » de KC, sans lancer de joueur) | en mode quarts superposés, deux coéquipiers peuvent poser la main sur la même balle (ils sont au même point de la carte) : la balle passe au palier 3, s'enflamme et part sur le verrou du lanceur. Unique à notre mode superposé. | lot 2 |
| **Balle Lune** | balle flottante, lente, qui rebondit haut : parfaite pour les cloches par-dessus les étals | lot 2 |
| **Balle Sniper** | le faisceau de visée est visible par tous pendant 1 s au plus ; idéale depuis une tour | lot 2 |
| **Mode Fête** (le « Party » de KC) | toutes les balles sont spéciales, caisses toutes les 10 s | lot 2 |
| **Patate chaude** | une seule bombe en jeu, on se la renvoie ; celui qui la garde en main au bout de la minuterie perd un cœur | lot 3 |
| **Entraînement d'attrape** | un mannequin qui lance, anneau au sol et retour « trop tôt / parfait / trop tard » (le meilleur tutoriel de KC, `04` § 3.9) | démo, obligatoire avant la 1re manche (2 min pendant le briefing : 1 min d'attrape, 1 min de verrou sur cibles ; consigne : « deux mains pour les balles qui brillent et pour la bombe ») |
| **Duel 1v1** | même carte, 2 joueurs, pour les files d'attente courtes à EVA | lot 2 |

### States and Transitions

**Joueur** :

| État | Entrée | Sortie |
|---|---|---|
| En jeu | réapparition, fin d'un autre état | — |
| Hors jeu (dans un décor) | colonne du corps (0,3 m de rayon, du sol à la tête) dans un volume solide | colonne hors du volume depuis 0,3 s → En jeu |
| Étourdi | sa balle (hors passe) est attrapée | 1,2 s (normale) ou 1,7 s (parfaite) → En jeu |
| Désarmé | main fermée pour attraper sans balle dans la fenêtre (trop tôt, feinte, rien qui arrive) ou pas assez de touches ; jamais en ramassant une balle libre | 0,6 s après la fin de la fenêtre → En jeu |
| Sur terrasse (niveau 1) | tuyau à joueur pris par le bas | tuyau repris par le haut, ou bord de terrasse franchi (1 s d'avertissement puis fondu à 50 %), ou 10 s → En jeu au sol |
| Perché | monte-charge (accroupi 0,8 s) | retour au monte-charge, garde-corps passé ou 8 s → En jeu (fondu 0,3 + 0,3 s) |
| KO (fantôme) | 2e cœur perdu | entrée dans sa bande de départ après 3 s, ou 10 s → réapparition sur place, 2 s d'invulnérabilité seulement dans sa moitié de carte (aucune ailleurs) |
| Hors zone | tête hors de la zone jouable | retour dans la zone → En jeu |
| Suivi perdu | le casque signale la perte de suivi | suivi revenu → En jeu ; au-delà de 5 s, un bot le remplace. Une balle déjà verrouillée sur lui touche à sa dernière position connue ; dès le 2e Suivi perdu de la manche, mains coupées 3 s au retour (pas d'esquive en masquant les caméras) |

Les états se rangent en **deux couches** qui se cumulent : **Position** (En jeu, Hors jeu, Hors zone, Sur terrasse, Perché, KO, Suivi perdu ; priorité Suivi perdu > KO > Hors zone > Hors jeu > les autres) et **Mains** (Libres, Garde, Désarmé, Étourdi, Porteur de bombe, Désamorçage ; priorité Étourdi > Désarmé > le reste). **Invulnérable** (2 s après un retour sur place) est un drapeau à part. Une main hors jeu ou étourdie l'emporte toujours sur l'état des mains.

Étourdi et Désarmé n'empêchent jamais de marcher. Hors jeu et Hors zone désactivent les mains et laissent le joueur **touchable** (sinon reculer d'un pas hors de la zone servirait d'esquive). Seule une **perte de suivi signalée par le casque** rend intouchable (état Suivi perdu).

**Attrape** (commune, durées ci-dessus) : Prêt → Garde (grip, ou 2 grips, ou 2 grips + 2 gâchettes ; à ne pas confondre avec le bras armé du lancer) → Attrapé (contact dans la fenêtre avec assez de touches) ou Désarmé (fenêtre écoulée sans balle adverse arrivait). C'est la machine à états de `04-gameplay-complet.md` § 3.9, avec le nombre de touches en plus.

### Interactions with Other Systems

- **Lancer (prototype)** : fournit vitesse au lâcher, effet et instant du lâcher ; ce système ajoute la cible (verrou) et l'infléchissement.
- **Réseau** : l'hôte tranche tout (verrou, attrapes, étourdis, objets, monte-charges). Le message de lancer porte en plus l'identifiant de la cible et le type de défense ; l'état d'objet tenu passe dans l'état du joueur.
- **Zones** : la carte partagée remplace la disposition « une zone par joueur » de `demo_2v2` ; la sécurité de bord reste par quart.
- **KcRules / MatchRules** : paliers, cœurs, manches, réapparition : inchangés.
- **Feedback / BallFx / sons** : nouvelles entrées pour contre, étourdi, objets, annonceur.

## Formulas

**F1. Remappage d'un casque sur la carte**

`p_jeu = R(θ) · (p_salle − O_q) + C` avec `O_q` le coin nord-ouest du quart *q* et `C` le coin nord-ouest de la carte, (−7,5 ; −4) dans le repère de la carte, `θ` l'orientation commune (0 si tous les quarts ont la même orientation). Avec le recalage existant, le repère local du casque *est* déjà le repère du quart : `p_jeu = p_local + C`. Exemple : un joueur à 1,5 m du mur ouest et 2 m du mur nord de son quart est en (−6 ; −2) sur la carte, quel que soit son quart. Variables : `p_salle` (m), `O_q` (m), `θ` (°). Plages : |x| ≤ 7,5 m, |z| ≤ 4 m.

**F2. Choix de la cible (visée auto)**

Le verrou se prend **au regard**, pendant que le bras est armé. Pour chaque adversaire *i* **en ligne de vue** depuis la main (rayon vers le torse non coupé par un décor), à plus de 1,2 m et à moins de 15 m, `α_i = angle(regard, (c_i − p_tête))` avec `regard` la direction avant du casque et `c_i` le centre du torse (tête − 0,35 m). Cible = argmin `α_i + 0,5°/m × d_i` parmi les adversaires avec `α_i ≤ θ_lock` (20°). Changement de cible : la cible courante sort à `α > 25°` pendant 0,2 s. Au lâcher, le verrou n'est gardé que si la direction du geste est à moins de 60° de la cible (sinon physique pure). Exemple : regard à 10° de B1 (6 m) et à 13° de B2 (3 m) → 10 + 3 = 13 contre 13 + 1,5 = 14,5 : B1. La distance ne départage que des cibles presque alignées.

**F3. Vitesse d'une balle (charge et paliers)**

Balle verrouillée : `v = min( clamp(|v_lâcher|, 8, 13) × (1 + 0,1 × palier), v_max, d / t_min )` en m/s, avec `palier` de 0 à 3 (charge : +1 toutes les 0,5 s de bras armé, jusqu'à 2 ; parfaite et perché jusqu'à 3 ; une passe plafonne au palier 1), `v_max` = 17 m/s, `d` la distance à la cible et `t_min` = 0,45 s. L'heure d'arrivée au plus tôt est fixée au lâcher (`t_lâcher + t_min`) ; en vol, la vitesse est plafonnée à chaque pas par `(d_rest − v_rapproch × τ) / τ` avec `τ = max(t_min − t_vol, Δt)` et `v_rapproch` la vitesse de la cible vers la balle : une cible qui fonce sur le lanceur ne raccourcit pas le vol sous 0,45 s, et la balle arrive toujours (à `τ = Δt` le plafond ne freine plus). **Balle non verrouillée** : `v = min(|v_lâcher|, d_min / t_min)` avec `d_min` la distance au lâcher jusqu'au torse de l'adversaire le plus proche **parmi ceux à moins de 30° de la direction du lancer et à plus de 1,2 m** (aucun : pas de ralentissement ; la balle traverse les joueurs sur son premier 1,2 m). **Renvoi de contre** : vitesse fixe `v` = 19 m/s dès que le geste dépasse 8 m/s, quel que soit le palier de la balle attrapée, sans `d / t_min` (lisible et toujours spectaculaire). **Balle attrapée hors contre** : elle repart au palier 0 (+1 après une parfaite) et se charge comme une autre. Comme dans KC, le palier change la vitesse, pas la fenêtre d'attrape (0,45 s) ; au-delà du palier 1 il faut deux mains (§ 4). Un lancer plus mou que 8 m/s n'est pas verrouillé (lob ou passe ratée). Exemples : geste à 15 m/s, palier 0, cible à 10 m → 13 m/s, 0,77 s de vol ; même geste chargé 1 s (palier 2) → 15,6 m/s, 0,64 s ; palier 3 → 16,9 m/s, 0,59 s ; geste à 15 m/s, palier 2, cible à 4 m → 8,9 m/s, 0,45 s.

**F4. Infléchissement en vol**

Tant que le temps d'arrivée estimé `t_rest = d_restante / v` est supérieur à `t_libre` = 0,3 s, la direction tourne d'au plus `ω_h × Δt` (`ω_h` = 90°/s) vers le **point anticipé** `torse + v_cible × t_rest`, avec `v_cible` la vitesse horizontale de la cible lissée sur **0,1 s** (une cible qui s'arrête n'est plus anticipée au bout de 0,1 s : un pas de côté fini avant la phase libre ne fait pas rater) ; pendant cette phase la balle verrouillée ne subit pas la gravité. En dessous de 0,3 s, plus de virage, gravité de jeu 0,3 g (chute ≈ 0,13 m : le point visé est donc 0,15 m au-dessus du centre du torse). Le verrou tombe aussi si la ligne de vue est coupée 0,2 s. Exemple : cible à 10 m, balle chargée au palier 2 à 15,6 m/s (0,64 s) : la balle suit pendant 0,33 s (jusqu'à 30° de virage) en visant là où la cible sera, puis file droit pendant 0,3 s. Marcher régulièrement ne protège donc pas ; **changer de direction** ou faire un pas de côté de 0,5 m pendant les 0,3 dernières secondes déplace le torse de 0,5 m par rapport au point visé, alors que le rayon de touche fait 0,34 m (capsule 0,25 m + balle 0,09 m) : la balle passe à côté. L'effet du poignet (courbe) ne s'applique que pendant la phase libre des 0,3 dernières secondes, sinon le suivi l'effacerait ; il sert surtout aux balles non verrouillées.

**F5. Tirage des objets**

`w(objet) = w_base(objet) × (1 + 0,5 × écart)` pour les objets « forts » (bombe ; bulle au lot 2), `w = w_base` pour les autres, puis `P(objet) = w(objet) / Σ w`. `écart` = KO de retard de l'équipe dans la manche, de 0 à 2 (plafonné). Poids de base démo : bombe 50, bouclier 50 (géante 20 et bulle 20 s'ajoutent au lot 2). Exemple à 2 KO de retard : bombe 100, bouclier 50 → bombe 67 %, bouclier 33 % (au lieu de 50/50).

**F6. Étourdi et contre**

![Frise du contre](img/eva-vr/contre.png)

Fenêtre de contre `t_contre` = 1,5 s depuis l'attrape. `t_étourdi` = 1,2 s (attrape normale) ou 1,7 s (parfaite). Frise d'un contre à 8 m : attrape à t = 0 ; réagir, armer et lâcher en VR ≈ 0,5 s (l'élan seul dure 0,2 à 0,3 s, `04` § 3.0) ; vol à 19 m/s (vitesse fixe du contre, F3 ; le contre ignore `t_min`) ≈ 0,42 s ; arrivée à t ≈ 0,92 s. Après une attrape normale, il reste ≈ 0,3 s de marge à 8 m, 0,12 s à 11 m, et plus rien au-delà de 13,3 m (diagonale 15,6 m) : de loin, le contre après une attrape normale peut être rattrapé, c'est assumé (il faut relancer vite et de près). Une **bombe** attrapée ajoute 0,5 s de désamorçage : son contre n'aboutit qu'après une attrape parfaite. Après une parfaite, ≈ 0,8 s de marge : un vrai « CONTRE ! ». Le lanceur étourdi peut toujours s'esquiver d'un pas (0,3 s de vol libre en fin de trajectoire, F4).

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
- **Balle au sol** : remonte en flottant à 1 m après 1,5 s. **Balle immobile 5 s ailleurs** (tour, passerelle, coin) : retour au plot de l'équipe qui a le moins de balles (§ 2).
- **Balle hors de la carte** : réapparaît sur le plot de l'équipe qui a le moins de balles, réservée 2 s.
- **Joueur qui a la balle de départ et n'est pas sur sa marque** : la balle apparaît dans sa main quand il touche sa marque ; s'il est absent, elle va à son coéquipier.
- **Deux joueurs à égale distance d'une balle réservable** : elle va au joueur de l'équipe qui a le moins de balles, puis au plus bas numéro de joueur.
- **Tuyau à joueur dont la sortie est occupée** (quelqu'un se tient au-dessus) : la bouche porte le cadenas gris hachuré, on ne part pas.
- **Verrou perdu pendant la charge** (cible passée derrière un décor) : la charge continue, le cercle devient « bloqué » ; si le verrou ne revient pas avant le lâcher, la balle part en physique pure.
- **Regarder un coéquipier et un adversaire alignés** : bras armé avec une balle = verrou de tir (adversaire) ; la passe se prend en regardant le coéquipier quand aucun adversaire n'est dans le cône de 20°.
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
| `lockConeDegrees` / `lockKeepDegrees` / `lockReleaseMaxDegrees` | 20 / 25 / 60 | 12-30 / 18-35 / 40-90 | verrou au regard, changement de cible, geste qui garde le verrou |
| `chargeStepSeconds` / `chargeMaxTier` / `tierSpeedBonus` | 0,5 s / 2 / +10 % | 0,3-0,8 / 1-2 / 5-15 % | charge au bras armé |
| `chargeOverheatSeconds` | 1,5 s | 1-3 | palier 2 tenu avant de retomber au palier 1 |
| `passConeDegrees` | 35 | 25-45 | visée des passes |
| `homingDegreesPerSecond` | 90 | 45-150 | force de l'infléchissement (au-delà, plus d'esquive) |
| `lockMinSpeed` / `gestureMaxSpeed` / `vrMaxBallSpeed` | 8 / 13 / 17 m/s | 6-10 / 11-15 / 14-18 | bornes de vitesse |
| `minFlightSeconds` / `noLockUnder` / `minFlightCone` | 0,45 s / 1,2 m / 30° | 0,4-0,6 / 1-3 / 20-45 | anti bout portant |
| `homingFreeSeconds` | 0,3 s | 0,2-0,45 | fin de l'infléchissement avant l'impact (esquive) |
| `maxWalkSpeed` | 2,0 m/s (horizontale, lissée 0,5 s) | 1,8-2,5 | au-delà, mains coupées |
| `edgeSoft` / `edgeHard` | 1,0 / 0,5 m du bord réel | à valider avec EVA | alerte de bord graduée |
| `catchWindow` / `perfectWindow` / `disarmSeconds` | 0,45 / 0,20 / 0,6 s | 0,35-0,58 / 0,12-0,33 / 0,4-0,9 | difficulté et punition de l'attrape |
| `bombDefuseHold` / `bombRadius` | 0,5 s / 2 m | 0,3-0,8 / 1,5-3 | difficulté et puissance de la bombe |
| `twoHandTier` | 2 | 1-3 | palier à partir duquel il faut 2 mains |
| `twoHandMaxGap` | 0,4 m | 0,3-0,6 | écart max des mains pour l'attrape à 2 mains |
| `stunSeconds` / `perfectStunSeconds` | 1,2 / 1,7 | 0,9-1,5 / 1,4-2,2 | punition du lanceur (frise F6) |
| `counterWindow` / `counterSpeed` | 1,5 s / 19 m/s | 1-2 / toujours > `vrMaxBallSpeed`, 20 au plus | puissance du contre |
| `holdWarnSeconds` / `holdMaxSeconds` | 6 / 8 s | 4-8 / 6-12 (max > warn) | balle gardée trop longtemps |
| `floorRiseSeconds` / `floorHeight` | 1,5 s / 0,6 m | 1-3 / 0,4-0,8 | balle au sol qui remonte |
| `terraceMaxSeconds` | 10 s | 6-15 | temps max sur une terrasse |
| `maxBallsBeforeLauncher` | 2 | 2-3 | possession avant la balle 3 |
| `itemExpireSeconds` | 20 s | 10-30 | objet non sorti perdu |
| `palmMinSpeed` / `palmMaxTier` | 1,5 m/s / 2 | 1-2,5 / 1-3 | parade de la paume |
| `twoHandSyncSeconds` | 0,1 s | 0,05-0,2 | écart toléré entre les deux grips |
| `bombFuse` / `bombStickDelay` / `bombRearm` | 4 / 1,5 / 3 s | 3-6 / 1-2 / 2-4 | puissance de la bombe |
| `shieldSeconds` / `shieldParryWindow` | 8 s / 0,15 s | 5-12 / 0,1-0,25 | bouclier |
| `itemWeights` / `comebackBonus` / `comebackCap` | bombe 50, bouclier 50 / +0,5 par KO / 2 | 20-80 / 0-1 / 1-3 | tirage F5 |
| `hitCapsuleRadius` / `lockRange` / `regenSeconds` | 0,25 m / 15 m / 10 s | 0,2-0,3 / 10-15 / 6-15 | touche, portée du verrou, régénération |
| `respawnMinSeconds` / `respawnWalkMaxSeconds` | 3 / 10 s | 2-5 / 6-15 | retour à pied du fantôme |
| `kickoffBallsInHand` / `kickoffCountdown` / `reserveSeconds` | 1 par équipe / 3 s / 2 s | — / 2-5 / 1-3 | coup d'envoi sans ruée, réservation des balles |
| `launcherBallAt` / `padRespawn` / `maxBalls` | 15 s / 5 s / 3 | 5-30 / 3-15 / 2-4 | économie des balles |
| `tubeCooldown` / `ballPipeDelay` | 3 s / 0,5 s | 2-6 / 0,3-1 | tuyaux à joueur et bouches à balle |
| `safetyBubble` (terrain commun) | 1,5 / 0,8 m | à valider avec EVA | alerte et mains coupées entre joueurs |
| `specialDropAt` | 60 s | 30-90 | moment de la balle spéciale |
| `firstCrateAt` / `crateRespawn` | 20 s / 20 s | 10-40 / 15-40 | fréquence des objets |
| `perchMaxSeconds` / `liftCooldown` | 8 s / 5 s | 5-12 / 3-10 | temps en haut, anti-camping |
| `ghostInsideSolids` | true | — | règle « hors jeu dans un décor » |

## Visual/Audio Requirements

- Menace : liseré et marque à la couleur de l'équipe qui menace (décision du 22/10), qui s'allume **à l'armé du bras** de l'adversaire qui nous a dans son cône.
- Étourdi : étoiles au-dessus de la tête, mains grises, son « dong » ; visible de toute la carte.
- Hors jeu : silhouette lumineuse à travers les murs, vue en contours pour le joueur concerné.
- Objets : chacun a une silhouette et un son uniques, lisibles de 15 m.
- **Budget Quest 2** (chaque casque rend la carte entière) : 72 Hz tenus, 150 appels de rendu au plus, éclaboussures de peinture en pool de 12 par manche, foule de la tribune en imposteurs (option désactivable), translucidité réservée aux avatars. Un hôte sur PC dédié décharge les Quest de la physique, du rembobinage et des bots.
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
2. Test automatique (lancers rejoués, sans casque, **effet du poignet à 0**) : regard tiré uniformément entre 0 et 18° d'un mannequin immobile à 8 m en ligne de vue, bras armé, lâcher à 14 m/s dans une direction à moins de 45° de lui : au moins 90 touchent sur 100. Le même mannequin derrière un pan de bois : 0 verrou (cercle « bloqué »). Regard à plus de 25° : pas de verrou, trajectoire identique à la physique pure à 1 cm près. Bras armé tenu 0,5 / 1,0 / 1,5 s : palier 1 / 2 / 2 (plafond de la charge).
3. Test automatique : cible à 10 m, lancers verrouillés au palier 2 (15,6 m/s, 0,64 s de vol), mannequin qui fait un pas de côté de 0,5 m en 0,3 s. Pas déclenché à 0,25 s de l'impact : au plus 20 % de touches sur 100 lancers ; pas déclenché à 0,6 s de l'impact (juste après le lâcher) : au moins 80 % de touches (la balle le suit). Mannequin qui marche en continu à 1,5 m/s : au moins 80 % de touches ; le même qui fait demi-tour à 0,25 s de l'impact : au plus 40 %.
4. Une attrape réussie étourdit le lanceur (1,2 s, 1,7 s si parfaite ; ni attrape ni parade possible ; aucun étourdi sur une passe interceptée) ; un renvoi dans les 1,5 s part verrouillé sur lui à 19 m/s fixes (geste ≥ 8 m/s), sans ralentissement de bout portant ni zone intangible. Test rejoué : contre à 8 m lâché 0,5 s après l'attrape, arrivée avant la fin de l'étourdi 10 fois sur 10.
5. Fermer la main sans balle dans la fenêtre (trop tôt, feinte, ou rien qui arrive) désarme 0,6 s après la fenêtre, et une balle qui arrive pendant le désarmé touche toujours ; fermer la main à moins de 0,3 m d'une balle libre est un ramassage et ne désarme jamais.
6. KO : le fantôme est intouchable ; il revient en jeu en entrant dans sa bande de départ, jamais avant 3 s ; à 10 s, il revient sur place avec 2 s d'invulnérabilité s'il est dans sa moitié de carte, sans invulnérabilité ailleurs.
7. Avec 100 ms de latence simulée entre l'hôte et un casque, une attrape faite 0,10 s avant l'impact est reconnue parfaite au moins 9 fois sur 10 (prédiction locale + rembobinage) ; une touche détectée par l'hôte puis contredite par une attrape arrivée dans les 150 ms est annulée 10 fois sur 10.
8. Hors contre, aucune balle n'atteint un adversaire situé dans un cône de 30° autour du lancer en moins de 0,45 s, même lancée à 1 m de lui ; un adversaire à 2 m sur le côté (hors cône) ne ralentit pas un tir lointain.
9. Une balle chargée (palier 2) prise à une main est un raté : coup pris et désarmé 0,6 s ; à deux mains, elle est attrapée.
10. Une bombe n'est désamorcée qu'avec 2 grips dans sa fenêtre puis les 2 gâchettes tenues 0,5 s ; elle repart avec 3 s de minuterie ; lâcher trop tôt la fait exploser dans les mains (1 cœur au porteur).
11. Bouclier : il dévie toute balle pendant 8 s ou 1 coup ; levé dans les 0,15 s avant le choc, il renvoie la balle verrouillée sur le lanceur. Sortie d'objet : refusée en tenant une balle. (Lot 2 : balle géante refusée à une main ; bulle à 40 %.)
12. Tirage F5 sur 10 000 caisses simulées (démo) : à 0 KO de retard, 50/50 % à ± 2 % ; à 2 KO de retard, 67/33 % (bombe/bouclier) à ± 2 %.
13. Entrer dans un décor (colonne de 0,3 m du sol à la tête) met le joueur hors jeu, y compris en traversant un étal debout (ni attrape, ni lancer, toujours touchable) ; en sortir rend les mains en 0,3 s.
14. Le monte-charge fait monter en 1,5 s après 0,8 s accroupi ; jamais deux joueurs sur le dessus d'une même tour, même en arrivant par la passerelle ; au bout de 8 s ou après un garde-corps passé (1 s d'avertissement), fondu 0,3 + 0,3 s et retour au sol ; le premier tir d'en haut porte +1 palier, le second non.
15. Une manche commence avec une balle dans la main d'un joueur de chaque équipe (A1 et B1 à la manche 1, A2 et B2 à la manche 2…) ; compte à rebours de 3 s lancé quand les 4 sont sur leur marque ; à 15 s, le lanceur central envoie la balle 3 sur le plot de l'équipe qui en a le moins ; jamais plus de 3 balles normales ; une balle posée au sol plus de 1,5 s remonte à 1 m ; un joueur qui marche à 1,9 m/s n'a jamais les mains coupées.
16. Réservation : une balle qui apparaît n'est prenable que par le joueur réservé pendant 2 s (les autres la voient rouge et ne peuvent pas la prendre) ; aucune règle n'envoie deux joueurs vers le même point (vérifié en simulation sur 100 manches de bots : jamais deux joueurs à moins de 1 m d'une même balle libre).
17. Tuyau à joueur : entrer dans la bouche fait monter (ou descendre) d'un niveau à la même position x, z avec un fondu de 0,3 + 0,3 s, recharge 3 s ; bouche à balle : la balle ressort de l'autre terrasse 0,5 s plus tard et garde son verrou si la cible est en ligne de vue de la sortie.
18. Parade de la paume : une paume à 1,5 m/s qui touche une balle de palier 0-2 la dévie ; la même au palier 3 compte comme une touche ; un balayage sans contact alors qu'une balle adverse passe à moins de 1 m dans les 0,45 s met désarmé 0,6 s ; bouger les mains sans balle proche ne désarme jamais.
19. Balle gardée : 6 s en main sans lancer → clignote ; 8 s → elle s'échappe vers le plot adverse.
20. Caisse : un joueur arrivé par la passerelle ne peut pas la prendre ; arrivé par le monte-charge de cette tour, il la prend.
21. Sortir de la zone jouable coupe les mains et laisse touchable ; seule une perte de suivi rend intouchable.
22. Télémétrie de chaque partie (journal hôte) : KO par manche, part des KO sur contre, taux d'attrapes réussies par palier, taux de feintes qui bloquent, temps moyen sans balle par joueur, part des manches en prolongation. Cibles de départ pour la démo : 30 à 60 % d'attrapes réussies au palier 0, 20 à 40 % des KO sur contre (au-delà, raccourcir l'étourdi normal vers 0,8 s), temps sans balle < 40 %.
23. Playtest à EVA, au moins 3 séances de 4 joueurs (12 joueurs ou plus) : au moins 75 % disent avoir réussi un contre, aucun ne signale de nausée en montant ou en redescendant d'une tour, aucun contact avec un mur ou un autre joueur dans la salle.

## Open Questions

| Question | Défaut pris en attendant | Qui tranche |
|---|---|---|
| Taille réelle du terrain de Troyes et de ses quarts | 15 × 8 m par quart (nos cartes actuelles) ; la carte se recalcule depuis `zoneWidth`/`zoneDepth` | mesure sur place, jules |
| Alerte de bord graduée (1,0 / 0,5 m au lieu de 1,5 m) | proposée ici, le code garde 1,5 m tant que ce n'est pas validé. Plan B si EVA garde 1,5 m : la même carte réduite à 12 × 5 m (cotes × 0,8 en x, × 0,62 en z, tours ramenées à 1,8 × 1,8 m). Côté bande neutre entre deux quarts, marge de 1,0 m au moins dans tous les cas (deux bras en extension) | EVA et jules |
| Hôte : un Quest joueur ou un PC dédié sur le réseau d'EVA ? (prises de plot et course au coup d'envoi sans rembobinage) | Quest hôte comme aujourd'hui ; un PC dédié est recommandé pour la salle | lead-programmer, jules |
| Bouclier + balle en main (parer et lancer en même temps) | permis avec l'autre main | playtest |
| Fréquence des objets (≈ 1 objet par joueur toutes les 40 s) | 2 tours actives, 20 s | playtest : baisser `crateRespawn` ou une seule tour active à la fois |
| Les débutants lisent-ils le palier assez vite pour choisir 1 ou 2 mains ? | traînée + son | télémétrie : taux de « pas assez de touches » |
| Comment EVA colocalise ses casques dans ses propres jeux (espace partagé ?) | carte d'un quart ; si EVA sait colocaliser des Quest, la carte pourrait grandir | question à EVA |
| EVA accepte-t-il le terrain commun, et comment partager le repère des casques ? | démo en quarts superposés ; règles déjà compatibles (§ 9) | EVA |
| Bouches à balle : un tir qui arrive de dos est-il frustrant ? | 2 bouches, sortie lumineuse 0,3 s avant | playtest |
| Courir est-il permis dans les quarts EVA ? | non : mains coupées au-delà de 2,0 m/s, alerte de bord ; le coup d'envoi se fait en marchant | EVA |
| Règles des jeux maison d'EVA (murs traversables, ascenseurs, étages) | nos règles « hors jeu » et monte-charge | relevé sur place |
| Visée auto contre « physique pure » du prototype | la physique décide de la force et de l'effet, la visée auto de la cible (cône réglable, 0 = physique pure) | jules au casque |
| Vertige sur la passerelle à 2,4 m | garde-corps translucides, sol opaque ; passer à 1,8 m si des joueurs se figent | playtest |
| Les objets avantagent-ils trop l'équipe menée ? | +50 % par KO de retard, plafond 2 | playtest |
| 4v4 : 8 joueurs sur une carte d'un quart, c'est trop serré ? | 4v4 = 2 joueurs par quart (zones de 7,5 × 8 m) ; à retravailler | après la démo 2v2 |
