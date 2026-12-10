# Crédits et licences des ressources tierces

Registre de **toutes** les ressources et bibliothèques tierces du projet. Toute nouvelle ressource
est inscrite ici **au moment où elle entre dans le projet** (voir `regles-techniques.md`, §6).

Le jeu est destiné à être **vendu** : seules les licences compatibles avec un usage commercial
sont acceptées (CC0, CC BY, MIT, licences explicitement commerciales). Les ressources sous
licence **CC BY** doivent apparaître dans l'écran de crédits du jeu.

## Moteur et bibliothèques

| Élément | Auteur | Source | Licence | Fichiers | Crédit en jeu |
|---|---|---|---|---|---|
| Godot Engine 4.7.2 (.NET) | Juan Linietsky, Ariel Manzur et les contributeurs de Godot | https://godotengine.org | MIT | moteur | **Oui** : la licence MIT de Godot doit figurer dans le jeu (texte complet, voir https://godotengine.org/license) |
| Steamworks.NET 2025.165.0 | Riley Labrecque | https://github.com/rlabrecque/Steamworks.NET (commit `ea51b02`) | MIT | `Libraries/Steamworks.NET/Steamworks.NET.dll`, `LICENSE.txt` | Oui (texte de licence MIT) |
| Steamworks API 1.65 (`steam_api64.dll`) | Valve Corporation | Steamworks SDK, redistribuable fourni avec Steamworks.NET | Steamworks SDK Access Agreement (redistribution autorisée avec un jeu publié sur Steam) | `Libraries/Steamworks.NET/steam_api64.dll` | Non requis |

## Modèles 3D

_Aucun pour l'instant. Tuiles et décor provisoires générés par le code._

## Musique

_Aucune pour l'instant._

Format de crédit pour Kevin MacLeod (CC BY 4.0) :

> « Titre » Kevin MacLeod (incompetech.com)
> Licensed under Creative Commons: By Attribution 4.0 License
> http://creativecommons.org/licenses/by/4.0/

## Effets sonores

_Aucun pour l'instant._

## Outils de développement (non distribués avec le jeu)

| Élément | Source | Licence | Remarque |
|---|---|---|---|
| Beckett Lite (MCP Godot) | AssetLib de Godot, recherche « Beckett » | MIT | Outil d'éditeur pour Claude Code. À exclure des exports du jeu. |
