# Crédits et licences des ressources tierces

Registre de **toutes** les ressources et bibliothèques tierces du projet. Toute nouvelle ressource
est inscrite ici **au moment où elle entre dans le projet** (voir `regles-techniques.md`, §6).

Le jeu est destiné à être **vendu** : seules les licences compatibles avec un usage commercial
sont acceptées (CC0, CC BY, MIT, OFL pour les polices, licences explicitement commerciales). Les ressources sous
licence **CC BY** doivent apparaître dans l'écran de crédits du jeu.

**Écran de crédits du jeu** : menu principal, bouton CRÉDITS, contenu dans `Data/credits.tres`. À mettre à
jour en même temps que ce fichier (les licences de Godot et de ses composants tiers y sont ajoutées
automatiquement par le moteur).

## Moteur et bibliothèques

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Godot Engine 4.7.2 (.NET) | Juan Linietsky, Ariel Manzur et les contributeurs de Godot | https://godotengine.org | MIT | moteur | **Oui** : la licence MIT de Godot doit figurer dans le jeu (texte complet, voir https://godotengine.org/license) |
| Steamworks.NET 2025.165.0 | Riley Labrecque | https://github.com/rlabrecque/Steamworks.NET (commit `ea51b02`) | MIT | `Libraries/Steamworks.NET/Steamworks.NET.dll`, `LICENSE.txt` | Oui (texte de licence MIT) |
| Steamworks API 1.65 (`steam_api64.dll`) | Valve Corporation | Steamworks SDK, redistribuable fourni avec Steamworks.NET | Steamworks SDK Access Agreement (redistribution autorisée avec un jeu publié sur Steam) | `Libraries/Steamworks.NET/steam_api64.dll` | Non requis |

## Modèles 3D

**Tous les modèles 3D du jeu sont originaux** (depuis le 22/12/2026) : construits par des scripts
Blender écrits pour le projet, dans `Tools/blender/` (relancés par `Tools/generer-modeles.bat`). Les
packs de modèles KayKit et Quaternius, ainsi que les objets TripoSR, ont été retirés. Blender est sous
GPL, mais ce qu'il produit appartient à qui le crée : aucune restriction sur les fichiers.

| Élément | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|
| Héros, 11 aventuriers, 4 habitants | `generer_personnages.py` | Création originale | `Assets/Models/Generated/characters/` | Non requis |
| 28 monstres du bestiaire du 24/12/2026 | `generer_monstres.py`, `betes_a_part.py` | Création originale | `Assets/Models/Generated/{characters,creatures}/` | Non requis |
| Loup, loup alpha, cerf de brume, slime, limon venimeux | `generer_creatures.py` | Création originale | `Assets/Models/Generated/creatures/` | Non requis |
| Épée courte, dague, hache, bâton, arc, bouclier, fourreau, carquois | `generer_armes.py` | Création originale | `Assets/Models/Generated/weapons/` | Non requis |
| Icônes des 24 compétences (26/12/2026) | `Tools/generer_competences.py` | Création originale | `Assets/Textures/Skills/` | Non requis |
| Tuiles, arbres, rochers, collines, village, camp, ruines | `generer_decor.py` | Création originale | `Assets/Models/Generated/{tiles,nature,village,props}/` | Non requis |
| Hall de la guilde : salle, mobilier, tableau, mains, chope | `generer_hall.py` | Création originale | `Assets/Models/Generated/hall/` | Non requis |

## Animations

Conservées à la demande de l'auteur, avec les squelettes qu'elles pilotent (les corps, eux, sont
originaux). Licence vérifiée sur la page de chaque ressource **et** dans son `License.txt`, le 10/12/2026.
Fichiers sources, sans modèle : `Tools/blender/animations/` (non distribués avec le jeu).

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| KayKit Character Animations 1.1, adaptées à des proportions adultes | Kay Lousberg (www.kaylousberg.com) | https://kaylousberg.itch.io/kaykit-character-animations | CC0 1.0 | `Assets/Models/Generated/characters/personnages_animations.glb` | Facultatif (souhaité par l'auteur) |
| Universal Animation Library [Standard] : marche, course, sprint, garde à l'épée, transférées sur notre squelette (23/12/2026) | Quaternius | https://quaternius.itch.io/universal-animation-library | CC0 1.0 (page et `License.txt`) | incluses dans `characters/personnages_animations.glb` | Facultatif |
| Universal Animation Library 1 et 2 [Standard] : coups d'épée et de poing, jet, roulade, chutes, morts-vivants, transférés sur notre squelette (25/12/2026) ; les autres gestes sont originaux (`Tools/blender/combats.py`) | Quaternius | https://quaternius.itch.io/universal-animation-library et https://quaternius.itch.io/universal-animation-library-2 | CC0 1.0 (`License.txt` de chaque pack) | incluses dans `characters/personnages_animations.glb` | Facultatif |
| Allures des quadrupèdes, retravaillées et complétées par nos gestes (`Tools/blender/quatre_pattes.py`) | Quaternius (quaternius.com) | loup https://poly.pizza/m/P1gU3Qkr9r, cheval https://poly.pizza/m/qvTrSG9pZF, cerf https://poly.pizza/m/tQdzbZ1Cmw, taureau https://poly.pizza/m/a8PIIYwF7r | CC0 1.0 | incluses dans les quadrupèdes de `creatures/` | Facultatif |
| Animations des slimes (Ultimate Monsters) | Quaternius | https://poly.pizza/m/y4kJh8EeYS | CC0 1.0 | incluses dans `creatures/{slime,limon_venimeux}.glb` | Facultatif |

## Images générées

Générées par Claude le 11/12/2026 avec le modèle **FLUX.2 [klein] 4B** (Black Forest Labs), servi par
le ComfyUI de l'instance Open WebUI mise à disposition de l'auteur. Ce modèle est sous **licence
Apache 2.0**, qui autorise l'usage commercial ; la fiche du modèle précise que les images produites
peuvent servir à des fins commerciales (https://huggingface.co/black-forest-labs/FLUX.2-klein-4B,
vérifié le 11/12/2026). Attention : la variante 9B, elle, est sous licence non commerciale : ne pas
l'utiliser. Images retouchées ensuite (bords rognés, redimensionnement à 384×576).

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Illustrations des 17 cartes | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Modèle Apache 2.0, images libres d'usage commercial | `Assets/CardArt/<id de la carte>.png` | Facultatif (mention « images générées avec FLUX.2 [klein] » conseillée) |
| Portraits du héros, du loup et du slime | Générés (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Portraits/` (256×256) | Facultatif |
| Icônes du butin (peau, croc, gelée), icône du jeu, 4 cartes d'épée refaites avec une épée en bois (12/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Items/`, `icon.png`, `Assets/CardArt/sword_{straight_strike,backhand,lunge,parry}.png` | Facultatif |
| Icônes de la relique ancienne et de la pièce ancienne (13/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Items/{ancient_relic,old_coin}.png` | Facultatif |
| 18 illustrations de cartes (arc, bouclier, carte hybride, Estoc plongeant, Loup alpha, Limon venimeux, statuts) et 7 icônes (consommables, crinière d'alpha, épée courte, arc, bouclier) (14/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/CardArt/`, `Assets/Textures/Items/` | Facultatif |

**Depuis le 31/12/2026, plus aucune image générée hors de l'introduction.** Portraits, cartes, objets, bandeaux des fenêtres, fond du menu et
icône sont des créations originales : photographies des personnages du jeu (`--studio`, `illustrer_photos.py`), petits modèles Blender
(`illustrer_objets.py`, `objets_du_butin.py`, `studio_miniatures.py`) et vues du jeu sans interface (`--film`). Les lignes qui suivent et celles du
dessus décrivent d'anciennes versions, remplacées ; restent générés les **dix dessins de l'introduction** et quelques objets 3D de récolte.

Images de la page « Images et vidéos » de la plateforme Trismega (https://ia.thotcomputed.com), le 23/12/2026.
**La page n'indique pas le modèle utilisé : modèle et licence à confirmer avant toute vente du jeu.** Règle
de la plateforme : ne pas retirer ni altérer le marquage des images. Les fichiers restent donc intacts, et le
recadrage se fait à l'affichage.

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Dix dessins de l'introduction (24 et 28/12/2026) | Générés puis retouchés (Trismega) ; ambiance d'encre inspirée d'*Enshrouded*, aucune image reprise | Prompts et choix de Claude et de l'auteur | **À confirmer** | `Assets/Story/` (10 images) | À décider selon la licence |
| 7 bannières de menus | Générés (Trismega) | Prompts rédigés par Claude | **À confirmer** | `Assets/Textures/Menus/` (`banner_*`, 7 images) | À décider selon la licence |
| Fond du menu principal (forêt sombre) | Générée (FLUX.2 [klein] 4B) | Prompt rédigé par Claude | Modèle Apache 2.0, images libres d'usage commercial (https://huggingface.co/black-forest-labs/FLUX.2-klein-4B) | `Assets/Textures/Menus/menu_background.png` | Facultatif (mention conseillée) |

Le portrait, la carte et l'icône du cerf de brume sont des rendus de son modèle original
(`Tools/blender/illustrer_creature.py`) : création originale.

Mêmes conditions, le 23/12/2026 : icônes d'équipement, d'objets et de ressources (`Assets/Textures/Items/`),
cartes de consommables (`Assets/CardArt/item_*.png`), bannières `banner_*` (`Assets/Textures/Menus/`), portraits
de l'instructrice et du soigneur (`Assets/Textures/Portraits/`), et objets 3D de `Assets/Models/Generated/gather/`
(plantes, minerai, bûches, établi, table d'alchimie), convertis par `Tools/blender/facettes_trismega.py`.
**Modèle et licence à confirmer** comme ci-dessus. Toutes les illustrations de cartes (`Assets/CardArt/`) ont été
revues ce jour-là ; celles qui étaient incohérentes (mains, armes déformées) ont été refaites de la même façon
et remplacent les versions FLUX.2 citées plus haut.

Le 23/12/2026 encore, mêmes conditions (**modèle et licence à confirmer**) : illustrations des cartes de bâton, dague,
hache et magie, des cartes des douze nouvelles espèces et des statuts Brûlure et Engourdissement
(`Assets/CardArt/{axe,dagger,magic,staff}_*.png`, `status_{burn,chill}.png`, cartes de monstres), leurs portraits
(`Assets/Textures/Portraits/`), et les icônes des nouvelles armes et du nouveau butin (`Assets/Textures/Items/`).

Le 24/12/2026, mêmes conditions (trismega, **modèle et licence à confirmer**) : portraits et cartes des 28 espèces du nouveau
bestiaire, 17 icônes de butin, cartes Balayage et Garde du bâton. Les univers de référence (wiki de *Solo Leveling*) n'ont
servi qu'à classer les puissances : aucun nom propre, image ni personnage n'en est repris.

Le 25/12/2026 : icônes de l'ardoise du meunier, des casques de mineurs, du registre et de la petite lame
(`Assets/Textures/Items/{mill_tally,miner_helmets,garrison_register,small_blade}.png`), création originale
(`Tools/blender/illustrer_objets.py`), sans IA générative. De même pour la soupe, le pain, le festin, les trois fioles, la
broigne, l'amulette, le manteau et le bois de cœur
(`{root_soup,ale_bread,road_feast,tonic,strong_potion,vigor_elixir,banded_vest,moon_charm,shadow_cloak,heartwood}.png`).

Le 24/12/2026 toujours, mêmes conditions (**modèle et licence à confirmer**) : portraits de l'archère et du chef des bandits
(`Assets/Textures/Portraits/bandit_*.png`), icônes de bière, tissu, farine, sel, outils, carcasse et cheval
(`Assets/Textures/Items/`).

Le 27/12/2026 : images des 31 armes, des 43 cartes d'armes (`Assets/CardArt/{sword,axe,lance,bow,dagger,staff,shield,hybrid}_*.png`)
et portraits de onze bêtes (les neuf de région, le loup maigre et le cerf des brumes) **remplacés** par des photographies de nos propres modèles 3D
(`Tools/blender/studio_miniatures.py`), sans IA générative. Les lignes plus haut qui citent ces fichiers décrivent les
anciennes versions, qui ne sont plus dans le jeu. Le même jour, 53 portraits de monstres et 63 cartes d'attaque de
bêtes (morsures, charges, cris…) ont été **redessinés par trismega à partir de photographies de nos modèles 3D**
(« Retouche d'une image » ; **modèle et licence à confirmer**, comme plus haut) : ils remplacent les précédents, y compris
ces onze portraits photographiés. Épées de bois, usée et d'acier, flèche : `generer_armes.py`.

Cheval, carriole, écurie, entrée et salles du repaire, dalles de grotte : création originale
(`Tools/blender/generer_route.py`, `Tools/blender/generer_expedition.py`). Sceau et barre de l'écran de chargement : shaders écrits pour le projet.

Modèles 3D des douze nouvelles espèces, des nouvelles armes et des outils : création originale
(`Tools/blender/generer_monstres.py`, `generer_armes.py`). Mains, outils, enclume, foyer et pièces à marteler : idem
(`generer_mains.py`, `generer_gestes.py`). Geste de cueillette : création originale (`poses.py`).
Parents du héros, maire et lance du garde : création originale (`generer_personnages.py`, `generer_armes.py`).

## Polices

`Assets/Fonts/coins.ttf` (les quatre pièces) est une création du projet : `Tools/fabriquer_police_pieces.py`.

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Exo 2 (police variable) | Natanael Gama, The Exo 2 Project Authors | https://github.com/google/fonts/tree/main/ofl/exo2 (Google Fonts) | SIL OFL 1.1 | `Assets/Fonts/Exo2/Exo2-Variable.ttf`, `OFL.txt` | Oui : joindre le texte de l'OFL (`OFL.txt`) au jeu |
| Marck Script (écriture des érudits) | Denis Masharov, Marck Fogel | https://github.com/google/fonts/tree/main/ofl/marckscript (Google Fonts) | SIL OFL 1.1 | `Assets/Fonts/MarckScript-Regular/` | Oui : `OFL.txt` |
| Patrick Hand (écriture des gens du pays) | Patrick Wagesreiter | https://github.com/google/fonts/tree/main/ofl/patrickhand (Google Fonts) | SIL OFL 1.1 | `Assets/Fonts/PatrickHand-Regular/` | Oui : `OFL.txt` |
| Caveat Brush (écriture pressée) | Google Inc. (Pablo Impallari) | https://github.com/google/fonts/tree/main/ofl/caveatbrush (Google Fonts) | SIL OFL 1.1 | `Assets/Fonts/CaveatBrush-Regular/` | Oui : `OFL.txt` |

## Musique

Vingt morceaux de Kevin MacLeod, téléchargés sur incompetech.com les 23, 24 et 27/12/2026, sous **CC BY 4.0** (crédit
obligatoire, présent dans l'écran de crédits). Modifications à signaler : conversion en Ogg et niveau sonore ajusté.

| Titre | Fichier | Usage |
|---|---|---|
| Hitman | `Assets/Music/menu.ogg` | Menu principal |
| Ascending the Vale | `Assets/Music/explore_day.ogg` | Exploration de jour |
| Lord of the Land | `Assets/Music/explore_dusk.ogg` | Aube et crépuscule |
| Shores of Avalon | `Assets/Music/explore_night.ogg` | Nuit |
| Thatched Villagers | `Assets/Music/village.ogg` | Hameau |
| Five Armies | `Assets/Music/combat.ogg` | Combat |
| Crossing the Chasm | `Assets/Music/combat_grim.ogg` | Combat mal engagé |
| Clash Defiant | `Assets/Music/boss.ogg` | Chef de meute, vétéran |
| Minstrel Guild | `Assets/Music/tavern.ogg` | La barde de la taverne du village (passé en mono) |
| Master of the Feast | `Assets/Music/tavern_feast.ogg` | La barde de la taverne du village (passé en mono) |
| Midnight Tale | `Assets/Music/lute_midnight.ogg` | Le barde du hall de la guilde (passé en mono) |
| Teller of the Tales | `Assets/Music/lute_teller.ogg` | Le barde du hall de la guilde (passé en mono) |
| Angevin | `Assets/Music/dungeon.ogg` | Donjons |
| Ossuary 1 - A Beginning | `Assets/Music/deep.ogg` | La carrière éteinte et la citerne |
| Court of the Queen | `Assets/Music/capital.ogg` | La capitale |
| Frozen Star | `Assets/Music/snow.ogg` | Exploration sous la neige |
| The Britons | `Assets/Music/feast_britons.ogg` | Fêtes d'été et d'automne (passé en mono) |
| Fiddles McGinty | `Assets/Music/feast_fiddles.ogg` | Fêtes de printemps et d'été (passé en mono) |
| Folk Round | `Assets/Music/feast_round.ogg` | Fêtes d'hiver (passé en mono) |
| Suonatore di Liuto | `Assets/Music/lute_suonatore.ogg` | Le barde du hall de la guilde (passé en mono) |

Format de crédit pour Kevin MacLeod (CC BY 4.0) :

> « Titre » Kevin MacLeod (incompetech.com)
> Licensed under Creative Commons: By Attribution 4.0 License
> http://creativecommons.org/licenses/by/4.0/

## Effets sonores

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Interface Sounds 1.0 | Kenney (www.kenney.nl) | https://kenney.nl/assets/interface-sounds | CC0 1.0 (vérifiée sur la page et dans `License.txt`, 10/12/2026) | `Assets/Sfx/Kenney_InterfaceSounds/` (100 sons .ogg) | Facultatif (souhaité par Kenney) |
| RPG Sound Effects (50) | Kenney | https://opengameart.org/content/50-rpg-sound-effects | CC0 1.0 (page, 23/12/2026) | extraits découpés dans `Assets/Sfx/Field/` | Facultatif |
| Casino Audio (dés) | Kenney | https://opengameart.org/content/54-casino-sound-effects-cards-dice-chips | CC0 1.0 (page, 24/12/2026) | lancers de dés `dice_*.ogg` dans `Assets/Sfx/Field/` | Facultatif |
| 100 CC0 SFX | rubberduck | https://opengameart.org/content/100-cc0-sfx | CC0 1.0 (page, 23/12/2026) | extraits découpés dans `Assets/Sfx/Field/` | Facultatif |
| Man hurt sounds | Aharabada | https://opengameart.org/content/man-hurt-sounds | CC0 1.0 (page, 23/12/2026) | extraits découpés dans `Assets/Sfx/Field/` | Facultatif |
| Grunts of male death and pain | voir la page | https://opengameart.org/content/grunts-male-death-and-pain | CC0 1.0 (page, 23/12/2026) | extraits découpés dans `Assets/Sfx/Field/` | Facultatif |
| Different steps on wood, stone, leaves, gravel and mud | voir la page | https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud | CC0 1.0 (page, 23/12/2026) | extraits découpés dans `Assets/Sfx/Field/` | Facultatif |
| 80 CC0 creature SFX | rubberduck | https://opengameart.org/content/80-cc0-creature-sfx | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| 80 CC0 RPG SFX | rubberduck | https://opengameart.org/content/80-cc0-rpg-sfx | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| 40 CC0 water / splash / slime SFX | rubberduck | https://opengameart.org/content/40-cc0-water-splash-slime-sfx | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| 100 CC0 metal and wood SFX | rubberduck | https://opengameart.org/content/100-cc0-metal-and-wood-sfx | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| 20 Sword Sound Effects | StarNinjas | https://opengameart.org/content/20-sword-sound-effects-attacks-and-clashes | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| Monster Sound Pack, Volume 1 | Ogrebane | https://opengameart.org/content/monster-sound-pack-volume-1 | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| Battle Sound Effects | Ogrebane | https://opengameart.org/content/battle-sound-effects | CC0 1.0 (page, 23/12/2026 ; publié sous plusieurs licences, la CC0 est retenue) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| Swish - bamboo stick weapon swooshes | qubodup | https://opengameart.org/content/swish-bamboo-stick-weapon-swhoshes | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| 37 hits/punches | qubodup | https://opengameart.org/content/37-hitspunches | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| RPG Sound Pack | artisticdude | https://opengameart.org/content/rpg-sound-pack | CC0 1.0 (page, 23/12/2026) | extraits mélangés dans `Assets/Sfx/Field/` et `Assets/Sfx/Voices/` | Facultatif |
| Crowd Shouting/Speaking Ambience | StarNinjas | https://opengameart.org/content/crowd-shoutingspeaking-ambience | CC0 1.0 (page, 23/12/2026) | `Assets/Sfx/Field/hall_crowd_1.ogg` | Facultatif |
| Do You Remember Laughter? | Supergeek | https://opengameart.org/content/do-you-remember-laughter | CC0 1.0 (page, 24/12/2026) | `Assets/Sfx/Field/laugh_1.ogg` à `laugh_3.ogg` (découpés) | Facultatif |
| Group giggling | Nocturnal_Vanguard | https://opengameart.org/content/group-giggling | CC0 1.0 (page, 24/12/2026) | `Assets/Sfx/Field/laugh_4.ogg` et `laugh_5.ogg` (découpés) | Facultatif |
| Applause in a large hall or church | eXpl0it3r | https://opengameart.org/content/applause-in-a-large-hall-or-church | CC0 1.0 (page, 24/12/2026) | `Assets/Sfx/Field/applause_1.ogg` et `applause_2.ogg` (découpés) | Facultatif |
| Fire Crackling | AntumDeluge | https://opengameart.org/content/fire-crackling | CC0 1.0 (page, 23/12/2026) | `Assets/Sfx/Field/hall_fire_1.ogg` | Facultatif |
| Various Paper Sound Effects | Luckius | https://opengameart.org/content/various-paper-sound-effects | CC0 1.0 (page, 23/12/2026) | `Assets/Sfx/Field/paper_*.ogg` | Facultatif |
| Pluie, vent de neige et tonnerre | Fabriqués pour le jeu (`Tools/blender/generer_sons_meteo.py`) | aucune | Création originale | `rain_loop`, `snow_wind_loop`, `thunder_1` et `thunder_2` dans `Assets/Sfx/Field/` | Sans objet |
| Ambient Bird Sounds | isaiah658 | https://opengameart.org/content/ambient-bird-sounds | CC0 1.0 (page, 26/12/2026) | extraits découpés dans `Assets/Sfx/Nature/` | Facultatif |
| Crickets Ambient Noise | Wolfgang_ | https://opengameart.org/content/crickets-ambient-noise-loopable | CC0 1.0 (page, 26/12/2026) | extraits découpés dans `Assets/Sfx/Nature/` | Facultatif |
| Park Ambiences (rivière) | Thimras | https://opengameart.org/content/park-ambiences | CC0 1.0 (page, 26/12/2026) | extraits découpés dans `Assets/Sfx/Nature/` | Facultatif |
| Loopable Dungeon Ambience | JaggedStone | https://opengameart.org/content/loopable-dungeon-ambience | CC0 1.0 (page, 26/12/2026) | extraits découpés dans `Assets/Sfx/Nature/` | Facultatif |
| Blacksmith's Hammer | VishwaJai | https://opengameart.org/content/blacksmiths-hammer | CC0 1.0 (page, 26/12/2026) | extraits découpés dans `Assets/Sfx/Nature/` | Facultatif |
| Eau, bouchon, moulinet et poisson qui tire | Fabriqués pour le jeu (`Tools/blender/generer_sons_eau.py`) | aucune | Création originale | `splash_*`, `plop_*`, `fish_pull_*` et `reel_*` dans `Assets/Sfx/Field/` | Sans objet |
| Feuillages, cigales, chouettes, gouttes et cloche | Fabriqués pour le jeu (`Tools/blender/generer_sons_nature.py`) | aucune | Création originale | `Assets/Sfx/Nature/` | Sans objet |

## Outils de développement (non distribués avec le jeu)

| Élément | Source | Licence | Remarque |
|---|---|---|---|
| Beckett Lite (MCP Godot) | AssetLib de Godot, recherche « Beckett » | MIT | Outil d'éditeur pour Claude Code. À exclure des exports du jeu. |
| Skills `godot-shaders` | `.claude/skills/godot-shaders/` | Apache 2.0 (`LICENSE` joint) | Aide à la programmation, non distribuée. |
| Skills `rendering-pipeline`, `particles-vfx`, `blender-core`, `blender-asset-qa` | `.claude/skills/` | MIT (`LICENSE` joint à chacune) | Idem. |
