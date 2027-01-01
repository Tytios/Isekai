# Futur Jeu : règles techniques et conventions

Règles fixées par l'auteur le 10 décembre 2026. Elles s'appliquent à tout le code et à toutes les ressources du projet. Claude les relit avant chaque session de développement. Le dépôt contient aussi `CLAUDE.md` (résumé pour Claude Code) et `README.md`.

## 1. Moteur et outils

| Élément | Choix | Remarque |
|---|---|---|
| Nom de code | Isekai (même nom pour le dossier et le code) | Titre commercial à trouver plus tard (trop de jeux « Isekai… » sur Steam) |
| Dépôt | `C:\Users\tophe\Documents\GODOT_PROJECTS\Isekai`, relié à github.com/Tytios/Isekai (branche main) | |
| Moteur | Godot 4.7.2 stable, édition .NET | Installé dans `Documents\GODOT\Godot_v4.7.2-stable_mono_win64` |
| Langage | C# (pas de GDScript, sauf si un outil tiers l'impose) | |
| .NET | SDK .NET 8 ou plus récent | Projets en net8.0 |
| Tests | xUnit, sur la logique pure | `dotnet test` |
| Gestion de versions | Git | |
| Modélisation | Blender (gratuit) | Export .glb |
| Pilotage par Claude | Claude Code sur le PC + MCP Beckett Lite (MIT) | Installé par l'auteur depuis l'AssetLib, dans `addons/beckett/` |

## 2. Principes d'architecture

Objectif : un code professionnel, lisible et maintenable par un humain, qui peut évoluer sans refonte à chaque nouvelle fonctionnalité.

- **Séparer la logique du jeu de l'affichage.**
  - La logique (règles de combat, cartes, PD, fatigue, moral, IA, simulation du monde, grille hexagonale) vit dans la bibliothèque `Source/Isekai.Simulation`, en C# pur, sans aucune référence à Godot.
  - L'affichage (scènes, nœuds, animations, interface) et les services liés au moteur vivent dans `Scripts/`. Ils lisent l'état de la logique et réagissent à ses événements.
  - Pourquoi : le serveur dédié fait tourner la logique sans affichage, la logique est testable automatiquement, et on peut refaire l'interface sans toucher aux règles.
- **Piloté par les données.** Cartes, armes, monstres, quêtes, paliers d'XP sont des ressources Godot (.tres) éditables dans l'éditeur, sans programmer. Ajouter une carte ou un monstre ne doit demander aucun nouveau script dans le cas courant.
- **Composition plutôt qu'héritage profond.** Exemple : une carte est une liste d'effets réutilisables (Dégâts, Déplacement, Ajouter une carte de statut, Préparation…).
- **Classes parentes pour ce qui est vraiment commun.** Exemple : `Combatant` (joueur, monstre, allié PNJ) ; `GameState` pour les états du jeu.
- **Managers et services clairs, peu nombreux.**
  - Un seul singleton : l'autoload `Game`, qui crée, met à jour et arrête les services, et y donne accès (`Game.Instance.Scenes`, `.Platform`, `.Flow`, `.Events`).
  - `SceneService` : chargement asynchrone des scènes.
  - `GameFlow` : machine à états globale (Boot, MainMenu, Exploration ; à venir SafeZone, Combat).
  - `EventBus` : événements C# typés pour la communication entre systèmes.
  - Tout service implémente `IGameService` (Initialize / Update / Shutdown).
- **Abstraire les dépendances externes.** Steam passe par `IPlatformService` ; les amis et les invitations par `ISocialService`, la liaison entre deux jeux par `INetworkTransport`. Changer de plateforme, c'est écrire ces trois-là, et rien d'autre.
- **Le serveur fait autorité sur le monde, le client fait foi en combat** (voir notes de conception §12).
- **Pas d'optimisation prématurée**, mais des choix sains dès le départ (ex. MultiMesh pour les tuiles). On mesure avant d'optimiser.

## 3. Organisation des dossiers (en place)

```
Isekai/
├─ project.godot · Isekai.csproj · Isekai.sln · Directory.Build.props · .editorconfig
├─ README.md · CLAUDE.md · CREDITS.md · steam_appid.txt (480, développement uniquement)
├─ Scripts/                    ← C# côté Godot
│  ├─ Core/                    ← Game, IGameService, SceneService, GameFlow, InputActions, Log, événements
│  │  └─ States/               ← états globaux (BootState, MainMenuState, ExplorationState…)
│  ├─ Platform/                ← IPlatformService, Steam, hors ligne, fabrique
│  └─ Presentation/            ← UI/, World/, Cameras/
├─ Source/Isekai.Simulation/  ← logique pure, sans Godot (Common/, Hex/, puis Combat/, Cards/, World/, AI/…)
├─ Tests/Isekai.Simulation.Tests/ ← tests xUnit
├─ Scenes/                     ← Boot.tscn, UI/, World/
├─ Data/                       ← fichiers .tres (cartes, armes, monstres…)
├─ Assets/                     ← Models/, Textures/, Music/, Sfx/, Fonts/, CardArt/
└─ Libraries/Steamworks.NET/   ← bibliothèque précompilée + DLL native de Valve
```

- `Source/`, `Tests/` et `Libraries/` contiennent un fichier `.gdignore` : Godot ne les analyse pas.
- Un sous-dossier n'est créé que s'il contient plusieurs fichiers. Pas de multiplication de petits scripts imbriqués sans nécessité.
- Une classe publique par fichier, nom du fichier = nom de la classe (exception assumée : catalogues d'événements).

## 4. Style de code

- Conventions C# standard de Microsoft, imposées par `.editorconfig` : PascalCase pour types, méthodes, propriétés et constantes, `_camelCase` pour les champs privés, camelCase pour les variables locales, espaces de noms en une ligne.
- Noms de code en anglais. Commentaires en français.
- Espaces de noms : `Isekai.Core`, `Isekai.Platform`, `Isekai.Presentation.*`, `Isekai.Simulation.*`.
- Chaque classe importante a un commentaire `/// <summary>` qui explique son rôle.
- Le code compliqué est commenté de façon verbeuse : pourquoi on fait ainsi.
- Nullable activé ; pas de valeurs magiques : les constantes d'équilibrage vivent dans les données.
- Toute nouvelle logique de `Isekai.Simulation` est accompagnée de tests xUnit.
- Avant de terminer une tâche : build sans avertissement, tests au vert, lancement headless sans erreur, commit Git.

## 5. Steam

- Intégré dès le départ, derrière `IPlatformService` : `SteamPlatformService` (Steamworks.NET) et `OfflinePlatformService`. `PlatformServiceFactory` tente Steam et bascule en hors ligne si Steam est absent.
- Bibliothèque : Steamworks.NET 2025.165.0 (MIT), compilée depuis les sources officielles pour Windows x64, + `steam_api64.dll` (Steamworks SDK 1.65). Pas de NuGet ni de version spéciale de Godot.
- Option de lancement `--offline` pour forcer le mode hors ligne (serveur dédié, tests).
- Pendant le développement : AppID de test 480 (« Spacewar ») dans `steam_appid.txt`. L'AppID définitif s'obtient via Steam Direct (frais de publication par jeu). `steam_appid.txt` ne doit pas être livré.
- `Tools\version-a-installer.bat` fabrique la version à donner et y joint `steam_api64.dll` ; `steam_appid.txt` n'y est que pour les essais.

## 6. Ressources tierces et licences

Le jeu sera vendu : chaque ressource tierce doit être légalement exploitable commercialement.

**Originalité d'abord (règle de l'auteur, 23/12/2026) :** les images et les modèles 3D sont faits avec
**trismega** (https://ia.thotcomputed.com, page « Images et vidéos »). Depuis le 31/12/2026, les images (portraits, cartes, objets, fonds de fenêtres) sont prises sur les modèles du jeu, sans génération, hors introduction. On évite au maximum les packs
d'images et de modèles des autres. Les objets 3D passent ensuite par `Tools/blender/facettes_trismega.py`
(quelques centaines de facettes, couleurs unies). Là où trismega donne un résultat trop mou, comme pour les
bâtiments, on construit le modèle par script Blender. Le marquage des images générées n'est jamais retiré.

**Licences acceptées :**

- CC0 (domaine public) : aucune obligation. Ex. Quaternius, Kenney, KayKit.
- CC BY 3.0 / 4.0 : usage commercial autorisé, crédit obligatoire. Ex. Kevin MacLeod (incompetech.com).
- SIL Open Font License 1.1 (OFL) pour les polices : usage commercial autorisé, la police peut être embarquée dans le jeu ; interdit de la vendre seule. Texte de licence à joindre. Ex. Google Fonts. (Ajoutée par l'auteur le 10/12/2026.)
- MIT pour le code et les bibliothèques (texte de licence à inclure).
- Licences maison explicitement commerciales (ex. licence Pixabay), après lecture.

**Licences refusées :** tout ce qui porte NC, ND ou SA, les licences GPL pour des ressources, les ressources sans licence claire, les ressources « éditoriales ».

**Règles :**

- Toute ressource tierce est inscrite dans `CREDITS.md` au moment où elle entre dans le projet.
- Les ressources CC BY et les licences MIT (dont Godot lui-même) sont reproduites dans l'écran de crédits du jeu.
- Format de crédit pour Kevin MacLeod : « Titre » Kevin MacLeod (incompetech.com) — Licensed under Creative Commons: By Attribution 4.0 License — http://creativecommons.org/licenses/by/4.0/
- On vérifie la licence sur la page de chaque ressource, pas seulement sur la page générale du site.

## 7. Musique

- Bibliothèque principale : Kevin MacLeod (incompetech.com), CC BY 4.0, crédit obligatoire (voir §6).
- Kevin MacLeod ne propose que de la musique. Bruitages : autre source gratuite et légale, en CC0 (Kenney, OpenGameArt).
- Trois bus : `Music`, `Effects`, `Interface`, chacun avec son curseur dans les options. Les sons d'interface restent discrets (−20 dB environ).
- La musique suit la situation (`MusicPicker`) : heure, village, capitale, donjon, neige, combat, combat mal engagé, chef. Dans une salle, elle vient du barde (`HallBard`), placée dans l'espace sur le même bus. Morceaux ramenés vers −20 dB RMS avant import.
- Format dans le projet : .ogg pour la musique (boucles), .wav ou .ogg pour les effets.

## 8. Commandes utiles

- Compiler : `dotnet build Isekai.sln`
- Tester : `dotnet test`
- Lancer depuis l'éditeur : F5. Options après `--` : `--start=Exploration`, `--offline`.
- Headless (vérification automatique) : `Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . --quit-after 300 -- --start=Exploration`

## Fluidité : rien de lourd dans une image

- Ce qui servira en jeu se prépare **sous l'écran de chargement** : `WorldController.Rehearse` y joue d'avance un terrain de
  combat, les effets de coup, les contours et une sauvegarde. Un nouvel effet ou une nouvelle matière s'y ajoute.
- Une matière créée à la volée passe par `UnitView.Kept`, pour que la carte graphique ne la prépare qu'une fois.
- Un long calcul pur (combat lointain, rapport, lissage) se fait dans une `Task`, **sans toucher aux objets de Godot** ;
  pour lire des fichiers d'avance, `ResourceLoader.LoadThreadedRequest`, jamais `Load` depuis une `Task`.
- Mesurer : `--show=tour:walk` (ou `run`, `tavern`, `places`, `den`, `fight`, `menus`), un seul à la fois ; tout ce qui
  dépasse 16 ms est écrit au journal.
- Objectif : plus de 100 images par seconde partout, en 2560×1440 et tout au maximum, sur l'ordinateur de l'auteur
  (mesure : `--show=tour:walk`, `menus`, `fight`… et `--show=cost`, une seule à la fois).

## Rien ne se traverse, rien ne flotte

- Ordre de mise en place du monde : d'abord tout ce qui est posé (villages, ruines, lampadaires, cour de Hilda), ensuite les
  arbres qui gênaient, enfin les plantes et les filons. `WorldController.Solids()` dit ce que la nature doit éviter :
  tout nouvel objet du monde doit y figurer (`_obstacles` s'il arrête le héros, `_rubble` sinon).
- Penser à ce qui viendra plus tard au même endroit : travaux, fêtes, cour de Hilda retournée.
- Sur une terre inconnue, le sol ne se voit pas : un objet posé à la main y paraîtrait suspendu. Le cacher, ou le voiler
  (`Grid.Veil`, `Grid.Tower`, `HamletView.ShowVeil`).
- Un endroit logique : pas de plante sur un chemin, pas de caisse dans un étal, pas de wagonnet en l'air sans ses rails.
- Contrôles : `--probe=4` (départ et villages dans tous leurs états), `--overlaps=1/3` (tous les lieux du monde).

## HDR

- Sous Windows, Godot ne sort du HDR qu'avec Direct3D 12. Le jeu reste sous Vulkan ; allumer « HDR » écrit `user://pilote.cfg`,
  lu au lancement suivant (`config/project_settings_override`).
- En HDR, l'interface se dessine en lumière « linéaire ». Tout nouvel effet `canvas_item` inclut
  `Assets/Shaders/eye_light.gdshaderinc` : `eye()` sur les couleurs lues, `shown()` sur le résultat. Sinon il pâlit.
- Interdits, car limités à l'image ordinaire : rendus Filmic et ACES, lueur « Soft Light ».
