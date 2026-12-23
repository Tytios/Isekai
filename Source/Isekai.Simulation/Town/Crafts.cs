using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>Métiers de récolte (les trois premiers) et de production. On peut tous les exercer.</summary>
public enum Profession
{
    Woodcutter,
    Miner,
    Herbalist,
    Blacksmith,
    Sculptor,
    Alchemist,
    Cook,
    Tanner,
}

/// <summary>Où une recette peut être réalisée.</summary>
public enum CraftStation
{
    /// <summary>N'importe où, même en pleine nature.</summary>
    Anywhere,

    /// <summary>Au feu de camp (ou à l'atelier).</summary>
    Camp,

    /// <summary>À l'atelier du hameau.</summary>
    Workshop,
}

/// <summary>Une recette (données).</summary>
/// <param name="Id">Identifiant stable.</param>
/// <param name="Profession">Métier exercé.</param>
/// <param name="MinLevel">Niveau de métier demandé pour la réaliser.</param>
/// <param name="Ingredients">Objets consommés.</param>
/// <param name="ResultId">Objet (ou arme) produit.</param>
/// <param name="Count">Quantité produite.</param>
/// <param name="Xp">XP de métier gagnée.</param>
/// <param name="Station">Lieu demandé.</param>
/// <param name="Secret">Il faut l'avoir apprise : par le mérite, une recette rare ou un maître.</param>
/// <param name="MeritLevel">Recette secrète : niveau de métier où on la découvre seul (0 : jamais).</param>
/// <param name="IsWeapon">Le résultat est une arme (elle rejoint l'équipement, pas le sac).</param>
public sealed record Recipe(string Id, Profession Profession, int MinLevel, IReadOnlyDictionary<string, int> Ingredients, string ResultId, int Count = 1, int Xp = 5, CraftStation Station = CraftStation.Anywhere, bool Secret = false, int MeritLevel = 0, bool IsWeapon = false);

/// <summary>Pourquoi une recette est possible ou non.</summary>
public enum CraftStatus
{
    Ready,
    Unknown,
    LevelTooLow,
    WrongPlace,
    MissingIngredients,
}

/// <summary>Progression du héros dans ses métiers, et recettes secrètes apprises.</summary>
public sealed class Crafts
{
    /// <summary>XP cumulée pour atteindre les niveaux 2, 3, 4…</summary>
    private static readonly int[] Thresholds = { 12, 36, 80, 150, 260 };

    private readonly Dictionary<Profession, int> _xp;
    private readonly HashSet<string> _learned;

    public Crafts(IReadOnlyDictionary<string, int>? xp = null, IEnumerable<string>? learned = null)
    {
        _xp = (xp ?? new Dictionary<string, int>())
            .Where(kv => Enum.TryParse<Profession>(kv.Key, out _))
            .ToDictionary(kv => Enum.Parse<Profession>(kv.Key), kv => Math.Max(0, kv.Value));
        _learned = new HashSet<string>(learned ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
    }

    public static int MaxLevel => Thresholds.Length + 1;

    /// <summary>Recettes secrètes apprises.</summary>
    public IReadOnlyCollection<string> Learned => _learned;

    public int Xp(Profession profession) => _xp.GetValueOrDefault(profession);

    public int Level(Profession profession) => 1 + Thresholds.Count(t => Xp(profession) >= t);

    /// <summary>XP cumulée du prochain niveau (<c>null</c> au maximum).</summary>
    public int? NextLevelXp(Profession profession) => Level(profession) <= Thresholds.Length ? Thresholds[Level(profession) - 1] : null;

    /// <summary>Ajoute de l'XP ; vrai si un niveau est gagné.</summary>
    public bool Gain(Profession profession, int xp)
    {
        int before = Level(profession);
        _xp[profession] = Xp(profession) + Math.Max(0, xp);
        return Level(profession) > before;
    }

    /// <summary>Apprend une recette secrète (recette rare, maître). Faux si elle était déjà connue.</summary>
    public bool Learn(Recipe recipe) => !Knows(recipe) && _learned.Add(recipe.Id);

    /// <summary>Recette connue : ordinaire, apprise, ou découverte par le mérite.</summary>
    public bool Knows(Recipe recipe)
        => !recipe.Secret || _learned.Contains(recipe.Id) || (recipe.MeritLevel > 0 && Level(recipe.Profession) >= recipe.MeritLevel);

    /// <summary>Un maître prend le héros comme apprenti s'il a déjà le niveau minimum.</summary>
    public bool CanApprentice(Recipe recipe, int requiredLevel) => !Knows(recipe) && Level(recipe.Profession) >= requiredLevel;

    /// <param name="recipe">La recette.</param>
    /// <param name="inventory">Le sac.</param>
    /// <param name="place">Meilleur équipement disponible là où se trouve le héros.</param>
    public CraftStatus Check(Recipe recipe, Inventory inventory, CraftStation place)
        => !Knows(recipe) ? CraftStatus.Unknown
            : Level(recipe.Profession) < recipe.MinLevel ? CraftStatus.LevelTooLow
            : place < recipe.Station ? CraftStatus.WrongPlace
            : recipe.Ingredients.Any(i => inventory.Count(i.Key) < i.Value) ? CraftStatus.MissingIngredients
            : CraftStatus.Ready;

    /// <summary>
    /// Réalise la recette : consomme les ingrédients, range le résultat dans le sac (sauf une arme,
    /// que l'appelant remet à l'équipement) et donne l'XP. Renvoie faux si c'est impossible.
    /// </summary>
    public bool TryCraft(Recipe recipe, Inventory inventory, CraftStation place)
    {
        if (Check(recipe, inventory, place) != CraftStatus.Ready)
        {
            return false;
        }

        foreach ((string id, int count) in recipe.Ingredients)
        {
            inventory.TryRemove(id, count);
        }

        if (!recipe.IsWeapon)
        {
            inventory.Add(recipe.ResultId, recipe.Count);
        }

        Gain(recipe.Profession, recipe.Xp);
        return true;
    }

    /// <summary>État des métiers pour la sauvegarde.</summary>
    public Dictionary<string, int> Capture() => _xp.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value);
}

/// <summary>Une ressource à récolter dans le monde (données).</summary>
/// <param name="Id">Identifiant stable.</param>
/// <param name="Profession">Métier de récolte.</param>
/// <param name="MinLevel">Niveau à partir duquel on sait la reconnaître.</param>
/// <param name="ItemId">Objet récolté.</param>
/// <param name="UnknownItemId">Objet obtenu quand on ne sait pas encore la reconnaître (vide : récolte impossible).</param>
/// <param name="Min">Quantité minimale.</param>
/// <param name="Max">Quantité maximale.</param>
/// <param name="Xp">XP de métier.</param>
/// <param name="Feature">Décor voisin (aucun : elle pousse partout).</param>
/// <param name="Rarity">Une dalle sur combien, parmi celles qui conviennent.</param>
public sealed record GatherNode(string Id, Profession Profession, int MinLevel, string ItemId, string UnknownItemId, int Min, int Max, int Xp, HexFeature Feature, int Rarity);

/// <summary>Résultat d'une récolte.</summary>
public sealed record GatherResult(string ItemId, int Count, bool Recognized, bool LevelUp);

/// <summary>Où poussent les ressources, et ce qu'on en tire.</summary>
public static class Gathering
{
    /// <summary>
    /// Ressource d'une dalle : toujours la même pour une graine donnée, sans rien stocker (le monde
    /// est fabriqué par morceaux). La première de la liste qui convient l'emporte.
    /// </summary>
    public static GatherNode? NodeAt(HexCoord cell, Func<HexCoord, HexCell> world, IReadOnlyList<GatherNode> nodes, int seed)
    {
        if (!world(cell).IsWalkable)
        {
            return null;
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            if (Fits(cell, world, nodes[i].Feature) && Mix(cell, seed + (i * 7919)) % (uint)Math.Max(1, nodes[i].Rarity) == 0)
            {
                return nodes[i];
            }
        }

        return null;
    }

    /// <summary>Récolte : une plante qu'on ne sait pas distinguer finit dans le sac comme « plante inconnue », mais on apprend.</summary>
    /// <returns><c>null</c> si le niveau manque et que la ressource n'a pas de version inconnue (minerai trop dur).</returns>
    public static GatherResult? Collect(GatherNode node, Crafts crafts, Inventory inventory, IRandom random)
    {
        bool known = crafts.Level(node.Profession) >= node.MinLevel;
        if (!known && node.UnknownItemId.Length == 0)
        {
            return null;
        }

        string item = known ? node.ItemId : node.UnknownItemId;
        int count = random.Next(node.Min, Math.Max(node.Min, node.Max) + 1);
        inventory.Add(item, count);
        return new GatherResult(item, count, known, crafts.Gain(node.Profession, node.Xp));
    }

    /// <summary>Une plante pousse partout ; du bois mort se trouve au pied des arbres, un filon contre la roche.</summary>
    private static bool Fits(HexCoord cell, Func<HexCoord, HexCell> world, HexFeature feature)
        => feature == HexFeature.None || cell.Neighbors().Any(n => world(n).Feature == feature);

    private static uint Mix(HexCoord cell, int seed)
    {
        unchecked
        {
            uint h = ((uint)cell.Q * 0x9E3779B1u) ^ ((uint)cell.R * 0x85EBCA77u) ^ ((uint)seed * 0xC2B2AE3Du);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            return h ^ (h >> 12);
        }
    }
}
