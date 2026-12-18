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

Toutes en **CC0** (domaine public) : aucun crédit obligatoire, mais on crédite volontiers les auteurs
dans le jeu. Licence vérifiée sur la page de chaque ressource **et** dans le `License.txt` fourni,
le 10/12/2026. Version gratuite (« FREE ») de chaque pack, sous-ensemble glTF uniquement.

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg (www.kaylousberg.com) | https://kaylousberg.itch.io/kaykit-medieval-hexagon | CC0 1.0 | `Assets/Models/KayKit_MedievalHexagon/` (tuiles, décor, bâtiments neutres et bleus) | Facultatif (souhaité par l'auteur) |
| KayKit Forest Nature Pack 1.0 | Kay Lousberg | https://kaylousberg.itch.io/kaykit-forest | CC0 1.0 | `Assets/Models/KayKit_Forest/` | Facultatif |
| KayKit Character Pack : Adventurers 2.0 | Kay Lousberg | https://kaylousberg.itch.io/kaykit-adventurers | CC0 1.0 | `Assets/Models/KayKit_Adventurers/` (personnages + armes) | Facultatif |
| KayKit Character Animations 1.1 | Kay Lousberg | https://kaylousberg.itch.io/kaykit-character-animations | CC0 1.0 | `Assets/Models/KayKit_Animations/` (squelette Rig_Medium) | Facultatif |
| Wolf (Animated Animal Pack) | Quaternius (quaternius.com) | https://poly.pizza/m/P1gU3Qkr9r | CC0 1.0 | `Assets/Models/Quaternius/monstre_loup.glb` | Facultatif |
| Green Blob, Pink Slime (Ultimate Monsters) | Quaternius | https://poly.pizza/m/y4kJh8EeYS · https://poly.pizza/m/AyP8sQmDLh | CC0 1.0 | `Assets/Models/Quaternius/monstre_slime_*.glb` | Facultatif |

## Modèles 3D générés

Créés par Claude le 17/12/2026, de deux façons :

- **Tuiles, arbres, rochers, bâtiments du village** : construits par un script écrit pour le projet,
  `Tools/blender/generer_decor.py` (relancé par `Tools/generer-decor.bat`). Création originale ; Blender
  est sous GPL, mais ce qu'il produit appartient à qui le crée : aucune restriction sur les fichiers.
- **Objets organiques** (outil « Médias 3D » de l'instance Open WebUI mise à disposition de l'auteur,
  puis allégés et recadrés par `Tools/preparer-modele.bat`) : TripoSR (Stability AI et VAST/Tripo), **licence MIT**, usage commercial permis
  (https://github.com/VAST-AI-Research/TripoSR). L'image intermédiaire (texte vers image) est créée par
  **Wan2.2** (Alibaba, **licence Apache 2.0**, usage commercial permis, https://github.com/Wan-Video/Wan2.2),
  confirmé par l'administrateur de l'instance le 18/12/2026.

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Tuiles (herbe, prairie fleurie, herbe piétinée, eau), arbres, bosquets, rochers ; maisons, auberge, chapelle, forge, marché, puits, tableau de la guilde, mannequin, porche, barrière | Générés (script Blender du projet) | `Tools/blender/generer_decor.py` | Création originale, libre | `Assets/Models/Generated/{tiles,nature,village}/` | Non requis |
| Feu de camp, arche en ruine, base de tour effondrée | Générés (TripoSR) | Descriptions rédigées par Claude | MIT (TripoSR) ; image intermédiaire Apache 2.0 (Wan2.2) | `Assets/Models/Generated/props/` | Facultatif (mention « modèles générés avec TripoSR » conseillée) |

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
| Fond du menu principal | Générée (FLUX.2 [klein] 4B) | Prompt rédigé par Claude | Idem | `Assets/Textures/menu_background.png` | Facultatif |
| Portraits du héros, du loup et du slime | Générés (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Portraits/` (256×256) | Facultatif |
| Icônes du butin (peau, croc, gelée), icône du jeu, 4 cartes d'épée refaites avec une épée en bois (12/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Items/`, `icon.png`, `Assets/CardArt/sword_{straight_strike,backhand,lunge,parry}.png` | Facultatif |
| Icônes de la relique ancienne et de la pièce ancienne, emblème des combats lointains (13/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/Textures/Items/{ancient_relic,old_coin}.png`, `Assets/Textures/marker_combat.png` | Facultatif |
| 18 illustrations de cartes (arc, bouclier, carte hybride, Estoc plongeant, Loup alpha, Limon venimeux, statuts) et 7 icônes (consommables, crinière d'alpha, épée courte, arc, bouclier) (14/12/2026) | Générées (FLUX.2 [klein] 4B) | Prompts rédigés par Claude | Idem | `Assets/CardArt/`, `Assets/Textures/Items/` | Facultatif |

## Polices

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Exo 2 (police variable) | Natanael Gama, The Exo 2 Project Authors | https://github.com/google/fonts/tree/main/ofl/exo2 (Google Fonts) | SIL OFL 1.1 | `Assets/Fonts/Exo2/Exo2-Variable.ttf`, `OFL.txt` | Oui : joindre le texte de l'OFL (`OFL.txt`) au jeu |

## Musique

_Aucune pour l'instant._

Format de crédit pour Kevin MacLeod (CC BY 4.0) :

> « Titre » Kevin MacLeod (incompetech.com)
> Licensed under Creative Commons: By Attribution 4.0 License
> http://creativecommons.org/licenses/by/4.0/

## Effets sonores

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Interface Sounds 1.0 | Kenney (www.kenney.nl) | https://kenney.nl/assets/interface-sounds | CC0 1.0 (vérifiée sur la page et dans `License.txt`, 10/12/2026) | `Assets/Sfx/Kenney_InterfaceSounds/` (100 sons .ogg) | Facultatif (souhaité par Kenney) |

## Outils de développement (non distribués avec le jeu)

| Élément | Source | Licence | Remarque |
|---|---|---|---|
| Beckett Lite (MCP Godot) | AssetLib de Godot, recherche « Beckett » | MIT | Outil d'éditeur pour Claude Code. À exclure des exports du jeu. |
