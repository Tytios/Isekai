using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Les petits signes des boutons (demande de l'auteur, 31/12/2026) : un dessin se reconnaît avant qu'on ait lu le mot. Tous
/// au même trait, dessinés ici pour le jeu, et teintés par le thème.
/// </summary>
/// <remarks>
/// Un bouton n'a pas à dire son signe : <see cref="Of"/> le trouve d'après son verbe. Un nouveau bouton qui « vend » porte
/// donc la pièce, partout, sans qu'on y pense.
/// </remarks>
public static class Glyphs
{
    public const int Size = 24;

    /// <summary>Tracés sur une feuille de 32 par 32.</summary>
    private static readonly Dictionary<string, string> Shapes = new(StringComparer.Ordinal)
    {
        ["close"] = "M8 8 L24 24 M24 8 L8 24",
        ["leave"] = "M18 5 H7 V27 H18 M13 16 H27 M22 11 L27 16 L22 21",
        ["back"] = "M13 8 L5 16 L13 24 M5 16 H27",
        ["sleep"] = "M4 8 V25 M4 20 H28 V25 M28 20 V17 Q28 14 25 14 H13 V20 M6.5 15.5 A2.5 2.5 0 1 0 11.5 15.5 A2.5 2.5 0 1 0 6.5 15.5",
        ["craft"] = "M7 27 L18 13 M12 7 L25 17 M12 7 L16 4 L28 13 L25 17",
        ["repair"] = "M27 9 L22 13 L19 10 L23 5 A7 7 0 0 0 14 13 L5 22 A3 3 0 0 0 10 27 L19 18 A7 7 0 0 0 27 9",
        ["cards"] = "M12 7 H25 V26 H12 Z M9 10 L5 11 L9 27",
        ["chain"] = "M14 18 A5 5 0 0 1 14 11 L18 7 A5 5 0 0 1 25 14 L22 17 M18 14 A5 5 0 0 1 18 21 L14 25 A5 5 0 0 1 7 18 L10 15",
        ["sell"] = "M4 21 A7 7 0 1 0 18 21 A7 7 0 1 0 4 21 M11 18 V24 M23 27 V8 M18 13 L23 7 L28 13",
        ["buy"] = "M7 11 H25 L23 27 H9 Z M12 11 V9 A4 4 0 0 1 20 9 V11",
        ["drop"] = "M16 4 V18 M10 12 L16 18 L22 12 M5 21 V27 H27 V21",
        ["take"] = "M16 18 V4 M10 10 L16 4 L22 10 M5 21 V27 H27 V21",
        ["wear"] = "M11 5 L4 10 L7 15 L10 13 V27 H22 V13 L25 15 L28 10 L21 5 Q16 10 11 5 Z",
        ["sword"] = "M27 5 L12 20 M27 5 L26 11 L14 23 M27 5 L21 6 L9 18 M7 17 L15 25 M10 22 L5 27",
        ["fight"] = "M5 5 L22 22 M27 5 L10 22 M19 25 L25 19 M23 23 L27 27 M13 25 L7 19 M9 23 L5 27",
        ["hook"] = "M16 4 V9 M16 9 Q24 9 24 17 Q24 26 16 26 Q9 26 9 20 L13 22 M9 20 L6 23",
        ["use"] = "M13 4 H19 M14 4 V12 L7 23 Q5 28 10 28 H22 Q27 28 25 23 L18 12 V4 M10 20 H22",
        ["read"] = "M16 8 Q10 4 4 7 V25 Q10 22 16 26 Q22 22 28 25 V7 Q22 4 16 8 V26",
        ["knife"] = "M5 27 L11 21 M9 19 L13 23 L27 9 Q28 5 24 5 Z",
        ["sort"] = "M5 5 H13 V13 H5 Z M19 5 H27 V13 H19 Z M5 19 H13 V27 H5 Z M19 19 H27 V27 H19 Z",
        ["chest"] = "M5 14 V26 H27 V14 M5 14 Q5 7 11 7 H21 Q27 7 27 14 Z M14 14 V18 H18 V14",
        ["heal"] = "M16 26 Q4 18 4 11 A6 6 0 0 1 16 9 A6 6 0 0 1 28 11 Q28 18 16 26 Z",
        ["people"] = "M8 11 A4 4 0 1 0 16 11 A4 4 0 1 0 8 11 M4 26 Q4 18 12 18 Q20 18 20 26 M20 7 A4 4 0 0 1 21 15 M23 18 Q28 20 28 26",
        ["talk"] = "M5 6 H27 V21 H15 L9 27 V21 H5 Z M10 13.5 H22",
        ["settings"] = "M5 9 H16 M22 9 H27 M16 9 A3 3 0 1 0 22 9 A3 3 0 1 0 16 9 M5 23 H9 M15 23 H27 M9 23 A3 3 0 1 0 15 23 A3 3 0 1 0 9 23",
        ["skill"] = "M16 4 L26 10 V22 L16 28 L6 22 V10 Z M16 11 L20 16 L16 21 L12 16 Z",
        ["play"] = "M10 6 L25 16 L10 26 Z",
        ["dice"] = "M6 6 H26 V26 H6 Z M11.5 11.5 V11.6 M20.5 11.5 V11.6 M16 16 V16.1 M11.5 20.5 V20.6 M20.5 20.5 V20.6",
        ["check"] = "M6 17 L13 24 L27 8",
        ["food"] = "M4 16 H28 Q28 27 16 27 Q4 27 4 16 Z M12 11 Q9 8 12 5 M19 11 Q16 8 19 5",
        ["fasting"] = "M4 16 H28 Q28 27 16 27 Q4 27 4 16 Z M11 5 L21 12 M21 5 L11 12",
        ["walk"] = "M10 4 H18 V17 L26 21 Q28 22 28 27 H10 Z M10 22 H16",
        ["down"] = "M5 6 H11 V12 H17 V18 H23 V24 H28",
        ["paper"] = "M8 4 H20 L25 9 V28 H8 Z M12 14 H21 M12 19 H21 M12 24 H17",
        ["trash"] = "M6 9 H26 M12 9 V5 H20 V9 M9 9 L10 27 H22 L23 9 M14 14 V22 M18 14 V22",
        ["wait"] = "M8 4 H24 M8 28 H24 M10 4 V9 L16 16 L22 9 V4 M10 28 V23 L16 16 L22 23 V28",
        ["swap"] = "M6 11 H26 L20 5 M26 21 H6 L12 27",
        ["coin"] = "M6 16 A10 10 0 1 0 26 16 A10 10 0 1 0 6 16 M16 11 L20 16 L16 21 L12 16 Z",
        ["work"] = "M5 14 L16 5 L27 14 M8 12 V27 H24 V12 M13 27 V19 H19 V27",
        ["eye"] = "M3 16 Q16 3 29 16 Q16 29 3 16 Z M12.5 16 A3.5 3.5 0 1 0 19.5 16 A3.5 3.5 0 1 0 12.5 16",
        ["dark"] = "M4 12 Q16 24 28 12 M8 18 L5 23 M16 20 V26 M24 18 L27 23",
        ["fire"] = "M16 3 Q18 10 23 14 Q26 18 25 22 A9 8 0 0 1 7 22 Q6 16 11 12 Q12 16 15 16 Q17 10 16 3 Z",
        ["water"] = "M16 4 Q25 15 25 20 A9 8 0 0 1 7 20 Q7 15 16 4 Z M12 20 Q12 24 16 24",
        ["shield"] = "M16 4 L27 8 Q27 22 16 28 Q5 22 5 8 Z",
        ["flee"] = "M19 5 V11 L13 16 L19 21 V27 M12 9 L5 16 L12 23 M27 5 V27",
        ["add"] = "M16 6 V26 M6 16 H26",
        ["junk"] = "M6 13 H26 L23 27 H9 Z M9 13 L7 7 L12 9 L15 4 L19 9 L25 6 L23 13",
    };

    /// <summary>Premiers mots d'un bouton, et son signe. L'ordre compte : le premier qui convient l'emporte.</summary>
    private static readonly (string Starts, string Glyph)[] Verbs =
    {
        ("MÉDITER", "eye"), ("COLLECTION", "read"), ("TOUT GARDER", "check"), ("TOUT DÉPOSER", "chest"), ("MATÉRIAUX", "chest"), ("TOUT DONNER", "coin"), ("LE SOIGNEUR", "heal"), ("LA GUILDE", "work"), ("L'AUBERGE", "sleep"),
        ("ENSEMBLE", "people"), ("NOUVELLES", "talk"), ("CONSEILS", "talk"), ("UNE CHANSON", "talk"), ("TAMPONNER", "paper"), ("L'ÉPREUVE", "fight"), ("LA CARRIOLE", "buy"), ("MARCHANDISES", "buy"), ("REMÈDES", "buy"), ("UNE TOURNÉE", "food"), ("JOUER", "dice"), ("TERMINÉ", "check"),
        ("T'EN MÊLER", "fight"), ("LES SÉPARER", "people"), ("VOYAGER", "people"), ("CE NOYAU", "talk"), ("MES NOYAUX", "sell"), ("AUTRE NOYAU", "swap"), ("AU TRAVAIL", "craft"), ("À CHEVAL", "walk"), ("À PIED", "walk"), ("LE MÉTIER", "craft"), ("TON TRAVAIL", "craft"), ("AIDER", "people"),
        ("PASSER", "play"), ("S'ENTRAÎNER", "fight"), ("NON MERCI", "close"), ("LA MARQUER", "hook"), ("UN QUARTIER", "take"), ("LE CARESSER", "heal"), ("UNE CHAMBRE", "sleep"), ("SOUPE", "food"), ("TOUT LE MONDE", "fight"), ("LAISSER PARTIR", "leave"), ("LE VOLER", "coin"),
        ("CONTRE", "fight"), ("ARME", "sword"), ("LES VAGUES", "fight"), ("LA PLONGE", "water"), ("CAMELOTE", "junk"), ("RESTER", "close"), ("OUVRIR", "chest"), ("RÉTABLIR", "back"), ("MAIN GAUCHE", "sword"), ("AU DOS", "shield"), ("TRIER", "sort"), ("RÉUNIR", "sort"), ("SÉPARER", "swap"),
        ("ENCORE", "dice"), ("M'ARRÊTER", "check"), ("LAISSER", "leave"), ("ON Y VA", "play"), ("PAS MAINTENANT", "close"), ("REMONTER", "walk"), ("LE REGISTRE", "paper"), ("LA FORGE", "craft"), ("LA FONDERIE", "craft"), ("LA MAGIE", "skill"), ("LES GROUPES", "people"),
        ("OFFRANDE", "coin"), ("T'ASSEOIR", "sleep"), ("FERMER", "close"), ("ANNULER", "close"), ("PLUS TARD", "wait"), ("PAS AUJOURD", "close"), ("GARDER", "check"), ("LA GARDER", "check"), ("FINALEMENT", "back"),
        ("PARTIR", "leave"), ("QUITTER", "leave"), ("MENU PRINCIPAL", "leave"), ("ME DÉSISTER", "close"), ("RETOUR", "back"), ("REVENIR", "back"),
        ("DORMIR", "sleep"), ("OÙ DORMIR", "sleep"), ("UN LIT", "sleep"), ("SE REPOSER", "sleep"), ("LOUER", "sleep"), ("MÉTIERS", "craft"), ("FABRIQUER", "craft"), ("AMÉLIORER", "craft"), ("GRAVER", "craft"), ("MONTRER TON TRAVAIL", "craft"),
        ("TOUT RÉPARER", "repair"), ("FAIRE RÉPARER", "repair"), ("RÉPARER", "repair"), ("ENTRETENIR", "repair"),
        ("VENDRE LA CAMELOTE", "junk"), ("VENDRE", "sell"), ("TOUT VENDRE", "sell"), ("PARIER", "coin"), ("DONNER", "coin"), ("ACHETER", "buy"), ("RACHETER", "swap"), ("MARCHAND", "buy"), ("BOUTIQUE", "buy"), ("VOIR SES MARCHANDISES", "buy"), ("ENGAGER", "coin"),
        ("JETER", "drop"), ("DÉPOSER", "chest"), ("RANGER PAR TYPE", "sort"), ("RANGER", "chest"), ("REPRENDRE (", "swap"), ("METTRE À PART", "swap"), ("REPRENDRE", "play"), ("PORTER", "wear"), ("RETIRER", "take"), ("METTRE DANS LE DOS", "shield"), ("DÉCROCHER", "take"), ("ACCROCHER", "hook"),
        ("PRENDRE EN MAIN", "sword"), ("DANS LA MAIN GAUCHE", "sword"), ("CHANGER D'ARME", "swap"), ("COMBATTRE", "fight"), ("ATTAQUER", "fight"), ("DÉFIER", "fight"), ("LE TERRAIN D'ESSAI", "fight"), ("PASSER L'ÉPREUVE", "fight"),
        ("UTILISER", "use"), ("ÉTUDIER", "read"), ("APPRENDRE", "read"), ("SUIVRE À", "walk"), ("SUIVRE", "read"), ("PASSER LA FORMATION", "read"), ("DÉMANTELER", "knife"), ("DÉBITER", "knife"), ("EXTRAIRE", "knife"),
        ("PANSER", "heal"), ("SE FAIRE SOIGNER", "heal"), ("SOIGNER", "heal"), ("ACCEPTER L'AIDE", "heal"), ("INVITER", "people"), ("REJOINDRE", "people"), ("SE PRÉSENTER", "people"), ("DESCENDRE ENSEMBLE", "people"), ("ILS DESCENDENT", "people"), ("GROUPES", "people"),
        ("DISCUTER", "talk"), ("DEMANDER", "talk"), ("PARLER", "talk"), ("ET CE NOYAU", "talk"), ("« ", "talk"), ("OPTIONS", "settings"), ("COMPÉTENCES", "skill"), ("TOUT OUBLIER", "back"), ("JOUER AU", "dice"), ("AU HASARD", "dice"), ("LANCER", "dice"),
        ("COMMENCER", "play"), ("CONTINUER", "play"), ("NOUVEAU PERSONNAGE", "add"), ("NOUVELLE PARTIE", "add"), ("EFFACER", "trash"), ("MANGER", "food"), ("CUISINER", "food"), ("REPAS", "food"), ("LA TRAPPE", "down"), ("DESCENDRE", "down"), ("S'ENFONCER", "down"),
        ("QUÊTES", "paper"), ("TABLEAU", "paper"), ("RENDRE", "paper"), ("FAIRE TAMPONNER", "paper"), ("SUIVI", "eye"), ("MONTER", "walk"), ("LES TRAVAUX", "work"), ("ENTRER", "work"), ("DECK", "cards"), ("CARTES", "cards"), ("ENCHAÎNEMENTS", "chain"), ("ÉVOLUER", "skill"),
        ("LUI MONTRER", "read"), ("VOIR", "eye"), ("REGARDER", "eye"), ("CHOISIR UN AUTRE", "swap"), ("FIN DU TOUR", "wait"), ("FUIR", "flee"), ("ALLER", "walk"), ("CONFIRMER", "check"), ("D'ACCORD", "check"), ("TOUT PRENDRE", "take"), ("PRENDRE", "take"),
    };

    private static readonly Dictionary<string, Texture2D> Drawn = new(StringComparer.Ordinal);

    /// <summary>Le signe qui va avec ce texte de bouton, ou <c>null</c> : mieux vaut rien qu'un dessin au hasard.</summary>
    public static string? Of(string text) => Verbs.FirstOrDefault(v => text.StartsWith(v.Starts, StringComparison.OrdinalIgnoreCase)).Glyph;

    /// <summary>L'image d'un signe, blanche : le thème la colore.</summary>
    public static Texture2D Get(string glyph)
    {
        if (Drawn.TryGetValue(glyph, out Texture2D? known) && GodotObject.IsInstanceValid(known))
        {
            return known;
        }

        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"32\" height=\"32\" viewBox=\"0 0 32 32\"><path d=\"{Shapes[glyph]}\" fill=\"none\" stroke=\"#ffffff\" stroke-width=\"2.7\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/></svg>", 3f);
        image.GenerateMipmaps();
        return Drawn[glyph] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>Tous les signes (contrôles automatiques).</summary>
    public static IEnumerable<string> Names => Shapes.Keys;

    /// <summary>Pose son signe sur un bouton, d'après son texte ou celui qu'on lui donne.</summary>
    public static Button WithGlyph(this Button button, string? glyph = null)
    {
        if ((glyph ?? Of(button.Text)) is { } name)
        {
            button.Icon = Get(name);
            button.AddThemeConstantOverride("icon_max_width", Size);
            button.AddThemeConstantOverride("h_separation", 9);
            button.AddThemeColorOverride("icon_normal_color", Inks.Halo);
            button.AddThemeColorOverride("icon_focus_color", Inks.Gold);
            button.AddThemeColorOverride("icon_hover_color", Inks.Gold);
            button.AddThemeColorOverride("icon_pressed_color", Inks.Gold);
            button.AddThemeColorOverride("icon_hover_pressed_color", Inks.Gold);
            button.AddThemeColorOverride("icon_disabled_color", Inks.Halo with { A = 0.35f });
        }

        return button;
    }

    /// <summary>
    /// Une tuile : un grand signe, un mot dessous, et l'explication au survol. Pour les actions qu'on répète et qu'on finit par
    /// connaître.
    /// </summary>
    public static Button Tile(string word, string glyph, string tooltip, Action pressed)
    {
        Button tile = new Button
        {
            Text = word,
            TooltipText = tooltip,
            CustomMinimumSize = new Vector2(128, 78),
            IconAlignment = HorizontalAlignment.Center,
            VerticalIconAlignment = VerticalAlignment.Top,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        }.WithGlyph(glyph);
        tile.AddThemeConstantOverride("icon_max_width", 34);
        tile.AddThemeFontSizeOverride("font_size", 16);
        tile.MouseEntered += () => Isekai.Core.Game.Instance.Audio.PlayUi(Isekai.Core.UiSound.Hover);
        tile.Pressed += pressed;
        return tile;
    }

    /// <summary>Une image d'objet sur une tuile : elle garde ses couleurs.</summary>
    public static void Picture(this Button tile, Texture2D? picture, string otherwise)
    {
        tile.WithGlyph(otherwise);
        tile.AddThemeConstantOverride("icon_max_width", 34);
        if (picture is not null)
        {
            tile.Icon = picture;
            foreach (string state in new[] { "normal", "focus", "hover", "pressed", "hover_pressed" })
            {
                tile.AddThemeColorOverride($"icon_{state}_color", Colors.White);
            }
        }
    }
}
