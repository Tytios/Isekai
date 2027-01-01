# Instructions pour Claude (sessions Claude Code sur ce dépôt)

Projet : **Isekai** (nom de code), RPG tactique au tour par tour en Godot 4.7.2 .NET / C#.
L'auteur s'occupe du lore et des modèles 3D ; Claude écrit tout le code.

## Avant de coder

- Relire les documents de conception dans `Docs/` : `regles-techniques.md` (règles obligatoires),
  `notes-de-conception.md` (game design), `plan-de-production.md` (assets),
  `charte-graphique.md` (style de l'interface, thème `Assets/UI/isekai_theme.tres`).
  Copies du projet Claude « Futur Jeu » : si l'un manque ou semble périmé, le signaler à l'auteur.
- Respecter `README.md` (structure) et `.editorconfig` (style).

## Tableau de suivi (automatique)

`SUIVI.md` est le pense-bête de l'auteur. Sans qu'il le demande, **à chaque fois qu'on attaque quelque chose** : ajouter ou
passer la ligne en 🟡 avec la date ; **à la fin** : la passer en ✅ dans « Fait ». Ce qui reste à faire est toujours en haut,
le plus important d'abord. Une ligne courte par sujet, sans détail technique ; regrouper les points proches, y compris les
anciens « Fait », pour que chaque tableau tienne en une dizaine de lignes.

## Règles essentielles

- **C# uniquement.** Noms de code en anglais, commentaires en français.
- **Logique pure dans `Source/Isekai.Simulation`**, sans aucune référence à Godot.
  `Scripts/` = affichage, interface, services liés au moteur.
- **Piloté par les données** : cartes, armes, monstres en ressources `.tres`, pas en dur.
- **Composition** plutôt qu'héritage profond ; classes parentes seulement pour ce qui est vraiment commun.
- Un seul singleton : `Game` (autoload). Les services passent par lui (`Game.Instance.Scenes`…).
- Communication entre systèmes par **événements typés** (`Game.Instance.Events`).
- Pas de multiplication de petits scripts sans nécessité. Code compliqué = commentaires détaillés (le « pourquoi »).
- **Images : prises sur le jeu lui-même**, presque jamais générées (l'auteur, 31/12/2026). Personnages et bêtes : `--studio` puis
  `Tools/blender/illustrer_photos.py`. Objets : petit modèle dans `Tools/blender/objets_du_butin.py`. Décors : `--film` et capture.
  Générer seulement si la 3D est vraiment laide. Les dessins de l'introduction et la forêt du
  menu principal (`menu_background.png`) ne bougent pas.
- **Modèles 3D** : script Blender maison ou trismega (https://ia.thotcomputed.com) puis `facettes_trismega.py`. Pas de packs des autres :
  le jeu doit paraître original.
- **Musique : Kevin MacLeod** (crédit obligatoire). **Bruitages : autre source CC0** (Kenney, OpenGameArt).
- **Deux langues** : tout nouveau texte affiché s'écrit en français et reçoit son anglais dans `Locale/en.po`
  (voir README, « Traduction »). Un texte dessiné à la main passe par `GameTranslation.Say`.
- Toute ressource tierce : licence compatible usage commercial, inscrite dans `CREDITS.md`.

## Commandes

Scripts Windows prêts à l'emploi dans `Tools/` (le chemin de Godot est défini une seule fois dans `Tools/godot-path.bat`) :

- `Tools\verifier.bat auto` : import Godot, compilation, tests, lancement court sans fenêtre, sondes (`--probe`). **À exécuter avant de terminer chaque tâche.**
- `Tools\lancer-jeu.bat [exploration]` : compile et lance le jeu.
- `Tools\ouvrir-editeur.bat` : ouvre l'éditeur.

Équivalents manuels :

- Compiler : `dotnet build Isekai.sln` · Tester : `dotnet test`
- Godot : `C:\Users\tophe\Documents\GODOT\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
  - Importer : `<godot> --headless --path . --import`, puis compiler avec `dotnet build`
    (éviter `--build-solutions --quit` : il reste parfois bloqué sans se fermer).
  - Lancer quelques secondes et lire les logs : `<godot> --headless --path . --quit-after 1500 -- --start=Exploration`
  - Voir le rendu : lancer l'exe console **sans** `--headless` avec `-- --start=Exploration --screenshot=Captures/x.png`,
    puis lire l'image (le jeu se ferme seul après la capture).
- MCP Godot : Beckett Lite (voir `README.md`).

## Avant de terminer une tâche

1. `Tools\verifier.bat auto` entièrement au vert (build sans avertissement, tests, lancement sans erreur).
2. Ajouter des tests pour toute nouvelle logique de `Isekai.Simulation`.
3. Commit Git avec un message clair, en français.
