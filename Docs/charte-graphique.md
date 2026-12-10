# Charte graphique

Rédigée par Claude le 10 décembre 2026, à valider par l'auteur. Elle fixe l'identité visuelle
de l'interface et la façon dont elle cohabite avec le monde 3D.

## 1. Intention

**Inspiration revendiquée : l'esthétique des manhwas d'éveil et de chasseurs** (Solo Leveling en
tête) : des fenêtres « système » froides et lumineuses qui se superposent au monde, un contraste
fort entre l'obscurité et la lumière bleue, la sensation qu'une puissance invisible note et
récompense chaque progrès. Cela colle à notre vision : partir de rien, monter lentement, chaque
gain se mérite et s'affiche comme un événement.

**Ce qu'on reprend : une ambiance, pas des éléments.**

| On s'en inspire | On ne copie pas |
|---|---|
| Fenêtres translucides sombres à bord lumineux | La forme exacte des fenêtres de l'œuvre, ses logos, ses icônes |
| Bleu électrique sur fond nuit, touches de violet pour le rare et le menaçant | Ses phrases cultes et son vocabulaire (« Arise », « Player », « [System] » tel quel) |
| Notifications brèves et solennelles qui annoncent un gain | Ses personnages, ses portails, ses designs de monstres |
| Typographie nette, majuscules espacées | Sa police et sa mise en page de titres |

Notre signature propre : **l'hexagone** (la grille du jeu) comme motif récurrent, des boutons
en **parallélogramme** et le **monde low poly coloré** de KayKit en contraste avec une interface
froide. Le nom diégétique de ces fenêtres (ce qui « parle » au héros) relève du lore : à
définir par l'auteur. En attendant, les en-têtes neutres sont du type `[ AVIS ]`, `[ COMPÉTENCE ]`,
`[ ALERTE ]`.

## 2. Palette

| Rôle | Nom | Hex | Usage |
|---|---|---|---|
| Fond profond | Abîme | `#070A12` | Fonds d'écran de menu, arrière des fenêtres |
| Panneau | Nuit | `#0D1424` (≈ 80 % d'opacité) | Fenêtres système, cadres |
| Accent principal | Bleu d'éveil | `#3FA9FF` | Bordures, sélection, progression, PD |
| Lueur | Halo | `#7FD0FF` | Survol, halos, particules |
| Texte fort | Givre | `#CFEFFF` | Titres, chiffres importants |
| Texte courant | Brume | `#DCE6F2` | Corps de texte |
| Texte secondaire | Cendre | `#8C9BB0` | Aides, légendes, informations de plateforme |
| Rare / menace | Améthyste | `#8A5CFF` | Cartes de compétence rares, monstres d'élite, évolutions |
| Danger | Braise | `#FF4D5E` | PV bas, cases de fuite (à 25 % d'opacité = « rouge pâle »), cartes de statut |
| Récompense | Or | `#FFC857` | Rang, butin, montée de niveau |

Règles : un écran utilise **un seul accent dominant** (le bleu), le violet et l'or sont réservés
aux moments rares, pour garder leur impact. Pas de blanc pur ni de noir pur.

## 3. Typographie

- **Prototype** : police système **Bahnschrift** (Windows 10 et plus), repli sur Segoe UI puis la
  police par défaut de Godot. Elle n'est pas distribuée avec le jeu (pas de question de licence).
- **Version finale** : choisir une police libre pour usage commercial et l'embarquer
  (inscrite dans `CREDITS.md`). À valider : les polices Kenney (CC0) ne couvrent pas toutes les
  lettres accentuées ; les polices Google Fonts sont sous licence SIL OFL, qui permet l'usage
  commercial mais n'est pas encore dans la liste des licences acceptées des règles techniques.
- **Titres** : majuscules, très espacées, lueur bleue.
- **En-têtes de fenêtre** : petites majuscules espacées, couleur accent, entre crochets.
- **Corps** : casse normale, lisible, jamais en dessous de 16 px à 1600×900.

## 4. Formes et composants

- **Fenêtre système** : fond Nuit translucide, bordure fine (1 px) Bleu d'éveil, halo extérieur
  diffus, coins presque vifs (rayon 2 px), séparateur lumineux sous l'en-tête.
- **Bouton** : parallélogramme (inclinaison légère), fond sombre, bordure fine. Au survol ou au
  focus : bordure plus vive, halo, fond bleuté. Enfoncé : fond Bleu d'éveil à 35 %.
- **Motif hexagonal** : grille fine et discrète en fond de menu, cases qui s'allument
  ponctuellement. Le même hexagone servira aux cases du monde et aux icônes de cartes.
- **Particules** : quelques points lumineux qui montent lentement (« mana » ambiante), jamais
  plus d'une trentaine à l'écran.

Le thème Godot qui applique ces règles est `Assets/UI/isekai_theme.tres` (thème par défaut du
projet). Variantes disponibles : `TitleLabel`, `HeaderLabel`, `NoticeLabel`, `MutedLabel`,
`SystemWindow`. Le fond animé est le shader `Assets/UI/menu_background.gdshader`.

## 5. Mouvement

- Ouverture d'une fenêtre : fondu rapide (≈ 0,2 s), puis le texte s'écrit comme une notification
  (≈ 0,8 s).
- Notification de gain (niveau, carte, compétence) : apparition brève et solennelle, son court
  (à choisir), disparition seule après quelques secondes.
- Pas d'animation gratuite : chaque mouvement annonce une information.

## 6. Le monde 3D

- Les modèles KayKit et Quaternius restent **colorés et lisibles** : c'est le monde « réel ».
- L'interface et les effets de jeu (sélection de case, portée, cases de fuite, intentions
  ennemies) utilisent la palette froide ci-dessus : ce qui est « système » se voit au premier
  coup d'œil.
- Ambiance : lumière légèrement froide, brouillard bleuté au loin, ombres franches. Le combat
  assombrit légèrement le décor pour faire ressortir les fenêtres.
