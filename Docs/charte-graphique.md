# Charte graphique

Rédigée par Claude le 10 décembre 2026, **refondue le 23 décembre 2026** : l'interface « système »
bleue et holographique laisse la place au carnet d'un aventurier (proposition acceptée par l'auteur).

## 1. Intention

**Du papier plutôt que des hologrammes.** Tout ce qu'on lit semble avoir été écrit, cousu ou cloué par
quelqu'un : les menus sont les pages d'un carnet usé, les panneaux de jeu sont en cuir, les avis sont des
billets punaisés. Rien de neuf, rien de droit, rien de propre.

**Le bleu est réservé à la magie.** Comme il ne sert plus ailleurs, il redevient marquant.

De l'ambiance des manhwas d'éveil, on garde le contraste fort et le poids de chaque progrès ; on ne reprend
aucune de leurs fenêtres, phrases ou icônes. Signature propre : l'**hexagone** de la grille, le **papier usé**
et un monde **low poly à facettes**.

## 2. Palette

| Rôle | Nom | Hex | Usage |
|---|---|---|---|
| Feuille | Parchemin | `#CCB385` | Pages, billets, cartes |
| Encre | Encre | `#29180E` | Texte sur papier |
| Encre passée | Encre pâle | `#664D36` | Aides et légendes sur papier |
| Encre rouge | Sceau | `#991A12` | Curseur de choix, manques, mensonges |
| Encre verte | Mousse d'encre | `#21571F` | Fait, prêt, appris |
| Encre ocre | Ocre | `#85450A` | Primes, prix |
| Panneau | Cuir | `#291A10` | Panneaux de jeu, couverture, cases d'objets |
| Texte sur cuir | Crème | `#F2E3C4` | Texte sur cuir ou sur le monde |
| Accent sur cuir | Paille | `#FFCC6B` | PD, choix, récompenses |
| Danger | Sang | `#DB3D30` | PV, ennemis, cases de fuite |
| Ferrures | Laiton | `#BD8F4D` | Coins des fenêtres |
| **Magie** | Bleu d'éveil | `#4DADFF` | **Magie seulement** : cartes, sorts, cristaux |
| Rare / menace | Améthyste | `#8A5CFF` | Élite, évolutions, statuts imposés |

En code : `Inks` (une seule liste). Pas de blanc pur ni de noir pur.

## 3. Typographie

- **Texte et boutons : Patrick Hand.** **Titres : Caveat Brush.** **Quêtes** : trois écritures selon l'auteur
  (Marck Script, Patrick Hand, Caveat Brush). **Exo 2** prend le relais pour les signes absents (◆, →).
  Toutes sous licence SIL OFL 1.1, voir `CREDITS.md`.
- Taille courante : 18 à 23 px à 1600×900 ; jamais moins de 15 px (texte des cartes).
- Sur le papier, la couleur d'un texte se règle par `label.Tint(...)`, **jamais par `Modulate`** : multiplier
  de l'encre sombre par une couleur claire la rend illisible.

## 4. Formes et composants

`WindowDressing.Dress(fenêtre, Look)` habille toute fenêtre :

- **Page** (menus) : feuille usée posée sur sa couverture de cuir cousue, coins de laiton rivetés, tache de
  chope au hasard, deux pointes d'encre rouge autour du choix.
- **Leather** (panneaux de jeu) : cuir cousu, texte crème.
- **Note** (avis, propositions) : billet punaisé.

Autres éléments :

- **Bouton** : trait de plume aux coins inégaux ; survolé, l'encre fonce et le papier s'éclaire ; choisi, il
  est rempli d'encre.
- **Bandeau de titre** : l'illustration devient un lavis d'encre (shader ; l'image d'origine reste intacte).
- **Cartes** : vraies cartes de papier. **Cases d'objets** : cuir sombre.
- **Illustrations** : leur fond bleu nuit est réchauffé à l'affichage (`WarmArt`), sauf pour la magie.

Deux thèmes, `isekai_theme.tres` (cuir, par défaut) et `notebook_theme.tres` (papier), sont fabriqués par
`Tools/generer_themes.py` : modifier le script, pas les fichiers. Shader : `notebook.gdshader`, qui partage
l'usure du papier avec le tableau de quêtes (`paper_look.gdshaderinc`).

## 5. Mouvement

- Une fenêtre s'ouvre en fondu rapide (≈ 0,2 s), ses coins se posent.
- Notification de gain : brève, son court, disparition seule après quelques secondes.
- Pas d'animation gratuite : chaque mouvement annonce une information.

### 5.1 Combat et cartes (16/12/2026, voir notes de conception §4.1, §7.10 à §7.12)

« Pas d'animation gratuite » ne veut pas dire « figé » : en combat, chaque action doit répondre
tout de suite.

- **Cartes en main** :
  - éventail légèrement courbé ;
  - au survol : la carte se soulève et grossit (≈ ×1,25 en 0,08 s), ses voisines s'écartent ;
  - au glisser : flèche courbe crème jusqu'à la cible ;
  - jouée : elle file vers la barre d'actions ;
  - trop chère : grisée, petit tremblement si on insiste.
- **Jauge d'XP** : fin trait ocre en bas de chaque carte. Elle se remplit en douceur en fin
  de combat, et la carte éclate de lumière quand elle monte de niveau.
- **Fantôme** : silhouette du héros couleur paille, translucide (≈ 50 %).
- **Barre d'actions** (bas) et **barre d'initiative** (haut) : vignettes encadrées.
- **Impact** : arrêt sur image bref, tremblement de caméra, flash blanc de la cible. Chiffres de
  dégâts en grosses lettres, qui jaillissent et retombent : blanc pour les dégâts, crème pour le
  bloc, vert pour le poison, or pour un coup parfait.
- **QTE** (parade, esquive, enchaînement) : anneau crème qui se resserre sur la cible ; cercle
  doré au moment parfait ; mention « PARFAIT » brève.

## 6. Le monde 3D

- **Style des modèles (22/12/2026)** : low poly « première PlayStation », facettes franches, aplats de
  couleur sans texture, proportions humaines réalistes (6 à 7 têtes). Environ 1 500 à 1 800 triangles
  par personnage, 1 200 pour un loup, moins de 300 pour un slime ou une arme.
- **Mélange avec l'ambiance d'éveil** : tissus, cuirs et pierres sombres et froids ; un seul accent
  lumineux par modèle, en Bleu d'éveil (yeux, cristaux, gorge d'une lame, ourlet d'une robe).
  L'améthyste signale le rare ou le menaçant (loup alpha, limon venimeux, Nell l'Ombre).
- Les créatures ordinaires gardent une couleur lisible de loin (slime vert, comme son portrait).
- Palette commune dans `Tools/blender/atelier.py` (êtres et armes) et `generer_decor.py` (décor).
- L'interface et les effets de jeu (sélection de case, portée, cases de fuite, intentions
  ennemies) utilisent les teintes chaudes ci-dessus (paille, crème, sang) : le bleu au sol annonce toujours de la magie.
- Ambiance : lumière légèrement froide, brouillard bleuté au loin, ombres franches. Le combat
  assombrit légèrement le décor pour faire ressortir les fenêtres.
- **Ton adulte (23/12/2026)** : couleurs désaturées, contrastes forts, brume, nuits vraiment sombres
  trouées de lumières chaudes. On veut un groupe qui part à l'aventure, pas une bande dessinée pour enfants.
- **Signes de la traque** : cône de vision Bleu d'éveil, puis Or quand la créature se méfie ; « ! » Braise.
- Pas de faces superposées dans les modèles (scintillement) : nettoyage systématique dans les scripts Blender.
- **Animations des humains (23/12/2026)** : tout le corps doit vivre. En marche et en course, bassin et épaules
  tournent en sens opposés ; jamais un buste figé sur des jambes qui bougent. Trois allures (marche, course,
  sprint), transférées par `Tools/blender/allures.py`.

### 6.1 Contour des objets interactifs (23/12/2026, demandé par l'auteur)

- Un trait souligne la silhouette de tout ce avec quoi on peut interagir : **Or** pour ce qui se ramasse, **Crème** pour les gens, le feu, les étals et les panneaux, **Sang** pour un monstre à portée d'attaque.
- **Fin** (2 px) à proximité ; **épais et animé** (4 px) sur l'objet que la touche « interagir » vise. Un seul objet (ou groupe) épais à la fois.
- L'épaisseur est en pixels : la même de près et de loin. Plus loin que le contour, un losange Or signale les ressources.
- Code : `Contour.cs` et `Assets/Shaders/contour.gdshader`.
