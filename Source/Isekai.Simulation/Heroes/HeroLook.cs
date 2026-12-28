using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Heroes;

/// <summary>Apparence du héros, choisie devant le miroir au début du jeu et gardée dans la sauvegarde.</summary>
/// <remarks>
/// Des identifiants et des mesures seulement : le catalogue du jeu (<c>Data/Heroes/looks.tres</c>) dit à quel
/// modèle et à quelle couleur chacun correspond. Une valeur vide veut dire « aucune » (barbe, cicatrice).
/// </remarks>
public sealed record HeroLook
{
    /// <summary>Longueur maximale du nom.</summary>
    public const int MaxNameLength = 18;

    /// <summary>Nom du héros. Vide : le nom par défaut du jeu.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Silhouette : 1 ou 2.</summary>
    public int Body { get; init; } = 1;

    /// <summary>Taille, de 0 (petite) à 1 (grande).</summary>
    public float Height { get; init; } = 0.5f;

    /// <summary>Corpulence, de -1 (mince) à 1 (forte).</summary>
    public float Build { get; init; }

    /// <summary>Musculature, de 0 à 1.</summary>
    public float Muscle { get; init; }

    /// <summary>Forme du visage, à partir de 1.</summary>
    public int Face { get; init; } = 1;

    public string Skin { get; init; } = string.Empty;

    public string Eyes { get; init; } = string.Empty;

    public string Hair { get; init; } = string.Empty;

    public string HairColor { get; init; } = string.Empty;

    public string Beard { get; init; } = string.Empty;

    public string Scar { get; init; } = string.Empty;

    /// <summary>Ce qu'il porte, « emplacement=objet » séparés par des points-virgules : l'autre joueur le voit habillé pareil.</summary>
    /// <remarks>Un texte plutôt qu'un dictionnaire : deux apparences identiques restent égales.</remarks>
    public string Worn { get; init; } = string.Empty;

    /// <summary>La même personne, habillée autrement.</summary>
    public HeroLook Wearing(IEnumerable<KeyValuePair<WornSlot, string>> pieces)
        => this with { Worn = string.Join(';', pieces.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")) };

    /// <summary>Les pièces portées ; ce qui ne se lit pas est ignoré.</summary>
    public IReadOnlyDictionary<WornSlot, string> Clothes()
    {
        var clothes = new Dictionary<WornSlot, string>();
        foreach (string piece in (Worn ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (piece.Split('=') is [var slot, { Length: > 0 } item] && Enum.TryParse(slot, out WornSlot at) && Enum.IsDefined(at))
            {
                clothes[at] = item;
            }
        }

        return clothes;
    }
}

/// <summary>Ce que l'écran de création propose. La première valeur de chaque liste est celle par défaut.</summary>
public sealed record HeroLookOptions(
    int Bodies,
    int Faces,
    IReadOnlyList<string> Skins,
    IReadOnlyList<string> Eyes,
    IReadOnlyList<string> Hairs,
    IReadOnlyList<string> HairColors,
    IReadOnlyList<string> Beards,
    IReadOnlyList<string> Scars)
{
    /// <summary>Part des tirages au hasard avec une barbe, ou avec une cicatrice.</summary>
    private const int RarePercent = 30;

    /// <summary>L'apparence proposée à l'ouverture de l'écran.</summary>
    public HeroLook Default => Clean(new HeroLook { Hair = "?", Beard = "?", Scar = "?" });

    /// <summary>
    /// Ramène une apparence dans ce que le jeu sait montrer : sauvegarde retouchée à la main, ou option
    /// retirée dans une version suivante.
    /// </summary>
    public HeroLook Clean(HeroLook look) => look with
    {
        Name = CleanName(look.Name),
        Body = Math.Clamp(look.Body, 1, Math.Max(1, Bodies)),
        Face = Math.Clamp(look.Face, 1, Math.Max(1, Faces)),
        Height = Limit(look.Height, 0f, 0.5f),
        Build = Limit(look.Build, -1f, 0f),
        Muscle = Limit(look.Muscle, 0f, 0f),
        Skin = Known(Skins, look.Skin),
        Eyes = Known(Eyes, look.Eyes),
        Hair = Known(Hairs, look.Hair),
        HairColor = Known(HairColors, look.HairColor),
        Beard = Known(Beards, look.Beard),
        Scar = Known(Scars, look.Scar),
        Worn = look.Worn ?? string.Empty,
    };

    /// <summary>Une apparence tirée au sort. Le nom déjà choisi est gardé ; barbes (type 1 seulement) et cicatrices restent rares.</summary>
    public HeroLook Random(IRandom random, string name = "")
    {
        HeroLook look = Draw(random, name);
        return look.Body == 1 ? look : look with { Beard = Beards.FirstOrDefault(string.Empty) };
    }

    private HeroLook Draw(IRandom random, string name) => Clean(new HeroLook
    {
        Name = name,
        Body = random.Next(1, Math.Max(1, Bodies) + 1),
        Face = random.Next(1, Math.Max(1, Faces) + 1),
        Height = random.Next(10, 91) / 100f,
        Build = random.Next(-70, 71) / 100f,
        Muscle = random.Next(0, 61) / 100f,
        Skin = Pick(random, Skins),
        Eyes = Pick(random, Eyes),
        Hair = Pick(random, Hairs),
        HairColor = Pick(random, HairColors),
        Beard = random.Next(0, 100) < RarePercent ? Pick(random, Beards) : Beards.FirstOrDefault(string.Empty),
        Scar = random.Next(0, 100) < RarePercent ? Pick(random, Scars) : Scars.FirstOrDefault(string.Empty),
    });

    /// <summary>Nom sans caractères invisibles ni espaces en trop, à la bonne longueur.</summary>
    public static string CleanName(string? typed)
    {
        string name = string.Join(' ', new string((typed ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length > HeroLook.MaxNameLength ? name[..HeroLook.MaxNameLength].TrimEnd() : name;
    }

    private static float Limit(float value, float min, float fallback) => float.IsFinite(value) ? Math.Clamp(value, min, 1f) : fallback;

    private static string Known(IReadOnlyList<string> known, string? value) => value is not null && known.Contains(value) ? value : known.FirstOrDefault(string.Empty);

    private static string Pick(IRandom random, IReadOnlyList<string> from) => from.Count == 0 ? string.Empty : from[random.Next(0, from.Count)];
}
