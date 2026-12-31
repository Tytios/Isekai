# Futur Jeu : plan de production des assets

Ce que l'auteur doit créer, étape par étape, et en quelle quantité. Claude met ce plan à jour à chaque étape.
Dernière mise à jour : 22 décembre 2026.

## Mise à jour du 22 décembre 2026 : modèles 3D originaux

À la demande de l'auteur, **tous les modèles des packs ont été retirés** et remplacés par des modèles
low poly originaux, construits par les scripts de `Tools/blender/` (style : `charte-graphique.md`, §6).
Les sons et les animations des packs sont conservés. Le tableau du 10 décembre ci-dessous reste comme
historique : ses lignes sur les modèles KayKit et Quaternius ne sont plus d'actualité.

Restent à créer : une animation de hurlement pour le loup, un crachat pour le slime, une épée en bois,
et les petits modèles de butin au sol.

## Mise à jour du 10 décembre 2026 : ressources libres adoptées

À la demande de l'auteur, l'étape 1 s'appuie d'abord sur des packs CC0 (détail et licences dans
`CREDITS.md`, style visuel dans `charte-graphique.md`) :

| Besoin de l'étape 1 | Couvert par | Reste à faire |
|---|---|---|
| Tuiles (herbe, eau, pentes, rivières, routes, côtes) | KayKit Medieval Hexagon | — |
| Décor (arbres, rochers, collines, buissons, herbes) | KayKit Medieval Hexagon + Forest Nature | — |
| Héros + animations générales | KayKit Adventurers (Knight…) + Character Animations | Choisir le personnage de base (neutre, « sans classe ») |
| Animations d'épée (coup, revers, estoc, parade) | KayKit Character Animations (CombatMelee) | Fait : chaque carte indique son animation dans ses données |
| Slime (idle, marche, attaque, coup reçu, mort) | Quaternius Green Blob / Pink Slime (recoloré en vert gelée) | Crachat : réutilise le saut, en attendant mieux |
| Loup (idle, marche, course, attaque, coup reçu, mort) | Quaternius Wolf | Animation « hurlement » : à trouver ou à créer |
| Épée en bois | — (épées métalliques KayKit en attendant) | Modèle à créer ou à trouver |
| Butin (peau, croc, gelée) | Icônes générées (FLUX.2 [klein] 4B), objets dans `Data/Items/` | Fait côté jeu (tirage, sac au feu de camp, sauvegarde) ; 3 petits modèles au sol restent à faire |
| Vie du monde : aventuriers et ruines | Modèles KayKit déjà présents (Barbarian, Mage, Ranger, Rogue, Rogue_Hooded ; building_destroyed, fence_stone_straight, resource_stone) ; relique et pièce : icônes générées | Fait côté jeu ; un vrai modèle de ruine (et des PNJ propres à l'univers) restent à faire par l'auteur |
| Illustrations de cartes (17) | Générées avec FLUX.2 [klein] 4B (Apache 2.0, voir `CREDITS.md`) | Fait le 11/12/2026 : `Assets/CardArt/<id>.png`, à remplacer par les rendus de l'auteur si souhaité |
| Portraits (héros, loup, slime) | Générés avec FLUX.2 [klein] 4B | Fait le 11/12/2026 : `Assets/Textures/Portraits/`, champ « Portrait » du héros et des monstres |
| Sons d'interface | Kenney Interface Sounds (CC0) | — |
| Police | Exo 2 (Google Fonts, OFL) | — |

Les modèles de l'auteur pourront remplacer n'importe lequel de ces éléments plus tard, en
respectant les normes ci-dessous (les packs KayKit les respectent déjà : tuile de 2 m, pointe
en haut, pivot au sol).

## Règle d'or

Ne pas peaufiner trop tôt. Pour chaque étape, faire d'abord des versions simples qui fonctionnent en jeu, puis améliorer ce qui reste. En attendant tes modèles, Claude utilise des formes grises (placeholders), donc le code n'est jamais bloqué par les assets, ni l'inverse.

## Normes techniques (à respecter pour tous les assets)

- **Outil** : Blender (gratuit).
- **Format d'export** : .glb (glTF binaire), que Godot importe nativement.
- **Échelle** : 1 unité = 1 mètre. Héros d'environ 1,8 m.
- **Tuile hexagonale** : orientation « pointe en haut » (pointy-top), 2 m de largeur d'un côté plat à l'autre. Le pivot est au centre, au niveau du sol.
- **Pivot des objets et personnages** : au centre de la base, au sol.
- **Orientation** : les personnages regardent vers l'avant (-Z dans Godot ; Blender gère la conversion à l'export glTF).
- **Couleurs** : une seule petite texture « palette » partagée (par ex. 256×256, des carrés de couleur), avec les UV posées sur les couleurs. Un seul matériau pour tout le décor = très bonnes performances.
- **Budgets indicatifs (triangles)** :
  - Tuile de terrain : 50 à 300
  - Petit objet (rocher, buisson) : 50 à 400
  - Arbre : 200 à 800
  - Bâtiment : 500 à 3 000
  - Héros / PNJ : 1 500 à 4 000
  - Monstre : 1 000 à 5 000 selon la taille
- **Animations** : squelette (armature) dans le même .glb, une action Blender par animation, nommées en minuscules : `idle`, `marche`, `coup_droit`, etc.
- **Nommage des fichiers** : `categorie_nom_variante.glb`, par ex. `tuile_herbe_01.glb`, `monstre_loup.glb`, `arbre_chene_02.glb`.
- **Illustrations de cartes (2D)** : format portrait, par ex. 512×768 px, PNG. Un cadre commun par famille (arme, compétence rare, statut) sera fait par Claude ; l'auteur ne fournit que l'illustration centrale. Solution de secours : Claude génère l'illustration en faisant un rendu du modèle 3D dans la bonne pose, ou avec le générateur d'images FLUX.2 [klein] 4B (fait pour les 17 premières cartes ; le fichier porte l'identifiant de la carte et se branche dans son champ « Illustration »).

## Étape 1 : version jouable minimale (vertical slice)

But : un bout de forêt, le héros qui s'y déplace lentement en temps réel case par case, deux espèces de monstres avec une vraie IA, un combat au tour par tour avec deck de cartes, des cartes qui gagnent de l'XP.

### Terrain : environ 10 tuiles

| Asset | Quantité | Remarque |
|---|---|---|
| Herbe | 3 variantes | Évite l'effet de répétition |
| Terre / chemin | 2 | |
| Eau | 1 | Peu profonde, infranchissable ou lente |
| Rocher / falaise | 2 | Case bloquante |
| Pente (dénivelé d'un niveau) | 2 | Indispensable pour l'IA tactique (hauteur) |

### Décor : environ 10 objets

| Asset | Quantité |
|---|---|
| Arbres | 3 (2 feuillus, 1 conifère) |
| Buissons | 2 |
| Rochers | 3 (petit, moyen, gros) |
| Touffes d'herbe / fleurs | 2 |

### Héros : 1 modèle, 12 animations

Une base neutre, sans classe : vêtements simples d'aventurier débutant.

- Animations générales : `idle`, `marche`, `coup_recu`, `mort`, `recolte` (se pencher, ramasser), `esquive`.
- Animations d'épée (une par carte de l'Épée en bois) : `coup_droit`, `revers`, `estoc`, `coup_prepare_charge` (posture de préparation, en boucle), `coup_prepare_frappe`, plus une pour la 6e carte de l'épée (à définir ensemble).
- Prévoir un os de main droite et de main gauche (pour y accrocher les armes en jeu).

### Monstres : 2 espèces très contrastées

Choisies pour tester deux types d'IA opposés. Chaque attaque de monstre est une carte, donc une animation.

| Espèce (exemple) | Rôle IA testé | Animations |
|---|---|---|
| Petit prédateur de meute (loup, gobelin…) | Encerclement, harcèlement, fuite quand blessé, chef de meute | `idle`, `marche`, `course`, `attaque`, `coup_recu`, `mort`, `hurlement` (appel à l'aide, et carte de compétence rare) |
| Slime | Cartes de statut (Crachat), contrôle du déplacement | `idle`, `marche` (rebond), `attaque`, `crachat`, `coup_recu`, `mort` |

Pour la meute, une simple variante de couleur ou de taille pour le chef suffit (même modèle).

Le gros solitaire territorial (sanglier, ours, golem…) passe à l'étape 2.

### Objets : 4

- Arme : Épée en bois (1).
- Butin : 3 petits objets au sol (peau, croc, gelée de slime).

### Miniatures 3D (27/12/2026, tout le reste le 31/12/2026)

Plus aucune image générée hors de l'introduction. Armes et leurs cartes : `studio_miniatures.py`. Portraits et cartes de monstres :
le jeu photographie lui-même ses personnages (`--studio=dossier`), puis `illustrer_photos.py` pose le trait et l'effet du coup.
Objets, magie, statuts, icône : `objets_du_butin.py` et `illustrer_objets.py`. Bandeaux et fond du menu : `--film` et capture.
Relancer le script quand un modèle change, ou y ajouter une ligne pour une nouveauté.

### Illustrations de cartes : 10

- 6 cartes de l'Épée en bois.
- 1 carte de compétence rare : Hurlement (drop du loup).
- 1 carte de statut : Crachat (slime).
- 2 cartes d'attaque de monstre (morsure, attaque du slime), utiles pour l'interface « intention de l'ennemi ».

**Total étape 1 : environ 27 modèles, dont 3 animés, et 10 illustrations de cartes.**

### Ordre conseillé

1. Les tuiles de terrain (débloquent le monde et le pathfinding).
2. Le héros et ses animations de base (idle, marche), puis l'Épée en bois.
3. Le slime (modèle simple, idéal pour tester le combat et les cartes de statut).
4. Le décor.
5. Le loup, le butin, les animations d'épée restantes.
6. Les illustrations de cartes (placeholders texte en attendant).

## Étape 2 : premier village et PNJ (commencée)

Commencée le 12/12/2026 côté jeu : le village (guilde, marchand, auberge) utilise pour l'instant les
bâtiments KayKit bleus (taverne, marché, puits, forge, beffroi, maisons). Rien n'est bloquant pour
l'auteur ; ses bâtiments et PNJ remplaceront ceux-ci quand ils seront prêts.

Ordre de grandeur :

- Bâtiments : 4 à 6 (maison ×2 variantes, auberge, forge, échoppe, tour de garde).
- Éléments de village : 10 à 15 (puits, barrières, étals, caisses, tonneaux, lanternes, panneau).
- Tuiles : pavés, place, rempart.
- PNJ : 1 base homme + 1 base femme, avec 3 à 4 tenues interchangeables, et des animations de routine (parler, travailler, assis, dormir).
- Le gros monstre solitaire territorial (charge, défense du territoire).
- Une 2e arme (6 cartes, 6 animations, 6 illustrations).

Point au 14/12/2026 côté jeu : l'arc de chasse et le bouclier rond (modèles KayKit), le Loup alpha (modèle
du loup agrandi et assombri), le Limon venimeux (slime recoloré) et trois habitants (personnages KayKit)
sont en place. Leurs illustrations (cartes, objets) sont générées avec FLUX.2 [klein]. À remplacer par
tes modèles quand tu le souhaites : un loup alpha, un arc, un bouclier, les PNJ du village.

### Ajouts du 16/12/2026 : dynamisme et village visitable

Voir les notes de conception §4.1, §7.10 à §7.12 et §11.1. Rien n'est bloquant : Claude commence avec des
effets générés dans Godot et des ressources libres (CC0), à remplacer quand tu veux.

- **Effets visuels (VFX)** : impact d'arme, étincelles de parade, poussière de pas et de charge, éclaboussure
  de slime, poison, montée de niveau de carte. Claude les fait avec les particules de Godot ; des textures
  d'effets CC0 (Kenney Particle Pack) peuvent suffire.
- **Sons (SFX)** : coups (3 à 4 variantes par arme), impacts sur chair, bois et métal, cris de monstres,
  parade réussie et parfaite, sons des cartes (survol, jouée, refusée). Packs CC0 en attendant mieux.
- **Animations du héros** : une **parade** et une **esquive** courtes (réaction en temps réel), et des gestes
  d'attaque avec un temps d'armement lisible chez les monstres (le joueur apprend leur rythme pour parer).
- **Village visitable** : le hameau devient une scène à part. Il faut :
  - un plan de village (place, rues, 4 à 6 bâtiments) ;
  - des intérieurs simples : auberge, guilde ;
  - les animations de routine des habitants (marcher, parler, travailler, s'asseoir, dormir), déjà prévues
    plus haut.

## Étape 3 : monde ouvert et multijoueur (prévisionnel)

- 1 à 2 nouveaux biomes, chacun ≈ étape 1 en volume (tuiles + décor + 2 à 3 monstres).
- Un second héros jouable (ou une personnalisation du premier) pour le jeu à deux.

## Étapes suivantes

Équipement visible, montures et transports, donjons, nouveaux biomes, armes supplémentaires. À définir au fur et à mesure.

## Coût de production à garder en tête

Chaque nouvelle arme = 1 modèle + environ 6 animations du héros + 6 illustrations de cartes. Chaque évolution de carte = 1 illustration (et éventuellement 1 animation). C'est le poste qui grossira le plus : prévoir de réutiliser des animations entre armes du même type (toutes les épées partagent leurs animations).

## Refonte des modèles (24/12/2026)

Demande de l'auteur : **low poly, mais très poli et agréable à regarder** ; corps, âges et couleurs de peau variés.
**Aucun signe religieux réel**, nulle part (la croix du clocher est devenue une girouette, la chapelle un beffroi).

**Style retenu : grands plans francs**, comme l'image de référence de l'auteur (minotaure et guerrière à l'épée, tutoriels
Grant Abbitt). Peu de faces, mais bien placées ; le détail vient des formes (mèches, sangles, pans, dents), pas du lissé.
S'en inspirer, ne jamais recopier ces deux personnages.

- **Deux façons de faire, selon la zone** (`atelier.py`) :
  - dessiné plan par plan et jamais réduit : visage (`FACE_ROWS`, `FACE_TURNS`), coiffure, barbe, chapeau, tablier, cape (`Mesh.carved`) ;
  - modelé puis taillé par `facet` : corps, vêtements, bêtes. Arête franche dès que deux plans tournent de plus de `PLANE` degrés.
  - `peel` retire les couches cachées sous un vêtement ; sans cela, elles le percent une fois taillées.
- **Cheveux** : quelques grosses masses, pas des fils. Sous un chapeau : `chapeau=True`. **Lèvres et contour des yeux** : colorés.
- **Espèces mises de côté** (`Data/Monsters/Anciens/`) : au même niveau que les autres, d'après leurs portraits (gobelins à capuche,
  à couronne et à crête, spectre, deux squelettes, golem moussu, sanglier, araignée des bois, limon de braise). Le bandit aussi.
  Pour les voir en jeu : `--parade=shade,boar,bandit`.
- **Personnages** (`generer_personnages.py`, `corps.py`) : 51, de 10 000 à 20 000 triangles ; gros, minces, costauds, jeunes et vieux.
- **Héros** (`heros_1`, `heros_2`) : deux corps, treize coiffures, cinq barbes, quatre cicatrices, cinq formes à doser.
- **Monstres et bêtes** (`generer_monstres.py`, `generer_creatures.py`, `betes_a_part.py`) : 900 à 25 000 triangles.
- **Trophées** (`generer_taverne.py`) : tirés des bêtes. Les refaire quand une bête change.
- **Mains** (`generer_mains.py`) : même taille, 1 200 triangles de peau.
- **Objets et bâtiments** (`atelier.chisel`) : arêtes chanfreinées et ombres de contact peintes dans les sommets.
  Toits en tuiles posées une à une, pans de bois, moellons, appuis de fenêtre, ferrures.
- `world_prop.gdshader` multiplie sa teinte par la couleur des sommets : c'est ce qui affiche ces ombres.
- Contrôle en jeu : `--parade=monstre,monstre…` aligne des espèces immobiles devant la caméra.
- **Famille du héros et maire** (`garin`, `ysane`, `maire`) et lance du garde (`lance`) : mêmes scripts, ajoutés le 24/12/2026.
