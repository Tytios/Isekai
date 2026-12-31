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

    /// <summary>Débite les grosses bêtes (voir <see cref="Butchery"/>) : aucun atelier, un bon couteau.</summary>
    Butcher,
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
/// <param name="NeedsMaster">Travail au feu : il faut avoir été admis par le maître du métier.</param>
public sealed record Recipe(string Id, Profession Profession, int MinLevel, IReadOnlyDictionary<string, int> Ingredients, string ResultId, int Count = 1, int Xp = 5, CraftStation Station = CraftStation.Anywhere, bool Secret = false, int MeritLevel = 0, bool IsWeapon = false, bool NeedsMaster = false);

/// <summary>
/// Ce qu'un maître demande avant d'ouvrir son atelier : un niveau atteint seul, et une pièce faite
/// de ses mains (il la garde).
/// </summary>
/// <param name="Profession">Métier qu'il enseigne.</param>
/// <param name="MinLevel">Niveau à atteindre avant d'aller le voir.</param>
/// <param name="ItemId">Pièce à lui présenter.</param>
/// <param name="Count">Combien.</param>
/// <param name="Chores">Coups de main qu'il demande, un par jour, à tour de rôle : objet et quantité.</param>
public sealed record MasterTrial(Profession Profession, int MinLevel, string ItemId, int Count = 1, IReadOnlyList<(string ItemId, int Count)>? Chores = null)
{
    /// <summary>Ce qu'il lui faut aujourd'hui (<c>null</c> : il n'a jamais besoin de personne).</summary>
    public (string ItemId, int Count)? ChoreOf(int day) => Chores is { Count: > 0 } ? Chores[((day % Chores.Count) + Chores.Count) % Chores.Count] : null;
}

/// <summary>Où en est le héros dans un métier. On n'est « novice » que le jour où un maître le dit.</summary>
public enum CraftRank
{
    /// <summary>Il apprend seul, en regardant et en ratant.</summary>
    Curious,
    Novice,
    Apprentice,
    Journeyman,
    Artisan,
    Master,
}

/// <summary>Pourquoi une recette est possible ou non.</summary>
public enum CraftStatus
{
    Ready,
    Unknown,

    /// <summary>Le maître n'a pas encore ouvert son atelier au héros.</summary>
    NeedsMaster,
    LevelTooLow,
    WrongPlace,
    MissingIngredients,
}

/// <summary>Progression du héros dans ses métiers, et recettes secrètes apprises.</summary>
/// <remarks>
/// Trois façons d'avancer avant d'avoir un maître : essayer (la première fois qu'on fait une chose, on apprend le
/// double), donner un coup de main (un par jour et par métier), et pratiquer. Refaire toujours la même pièce facile
/// n'apprend presque plus rien : c'est en essayant plus difficile qu'on progresse.
/// </remarks>
public sealed class Crafts
{
    /// <summary>XP cumulée pour atteindre les niveaux 2, 3, 4…</summary>
    public static readonly int[] LevelThresholds = { 12, 40, 100, 220, 420 };

    private readonly Dictionary<Profession, int> _xp;
    private readonly HashSet<string> _learned;

    /// <summary>Dernier jour où l'on a donné un coup de main, par métier.</summary>
    private readonly Dictionary<Profession, int> _helped;

    public Crafts(IReadOnlyDictionary<string, int>? xp = null, IEnumerable<string>? learned = null, IReadOnlyDictionary<string, int>? helped = null)
    {
        _helped = (helped ?? new Dictionary<string, int>())
            .Where(kv => Enum.TryParse<Profession>(kv.Key, out _))
            .ToDictionary(kv => Enum.Parse<Profession>(kv.Key), kv => kv.Value);
        _xp = (xp ?? new Dictionary<string, int>())
            .Where(kv => Enum.TryParse<Profession>(kv.Key, out _))
            .ToDictionary(kv => Enum.Parse<Profession>(kv.Key), kv => Math.Max(0, kv.Value));
        _learned = new HashSet<string>(learned ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
    }

    public static int MaxLevel => LevelThresholds.Length + 1;

    /// <summary>Recettes secrètes apprises.</summary>
    public IReadOnlyCollection<string> Learned => _learned;

    public int Xp(Profession profession) => _xp.GetValueOrDefault(profession);

    public int Level(Profession profession) => 1 + LevelThresholds.Count(t => Xp(profession) >= t);

    /// <summary>XP cumulée du prochain niveau (<c>null</c> au maximum).</summary>
    public int? NextLevelXp(Profession profession) => Level(profession) <= LevelThresholds.Length ? LevelThresholds[Level(profession) - 1] : null;

    /// <summary>Ajoute de l'XP ; vrai si un niveau est gagné.</summary>
    public bool Gain(Profession profession, int xp)
    {
        int before = Level(profession);
        _xp[profession] = Xp(profession) + Math.Max(0, xp);
        return Level(profession) > before;
    }

    /// <summary>Où il en est. Un métier à maître ne donne aucun titre tant qu'on n'a pas été admis.</summary>
    /// <param name="profession">Métier.</param>
    /// <param name="hasMaster">Ce métier s'apprend auprès d'un maître.</param>
    public CraftRank Rank(Profession profession, bool hasMaster)
        => hasMaster && !IsAdmitted(profession) ? CraftRank.Curious
            : hasMaster && Level(profession) == 1 ? CraftRank.Novice
            : (CraftRank)(Level(profession) - 1);

    /// <summary>XP que rapporterait cette recette aujourd'hui : double la première fois, puis de moins en moins quand elle devient trop facile.</summary>
    public int XpFor(Recipe recipe)
    {
        int over = Level(recipe.Profession) - recipe.MinLevel;
        int xp = over switch { <= 1 => recipe.Xp, 2 => (recipe.Xp + 1) / 2, _ => Math.Max(1, recipe.Xp / 4) };
        return IsFirst(recipe.Id) ? recipe.Xp * 2 : xp;
    }

    /// <summary>Jamais fabriqué, ou jamais cueilli.</summary>
    public bool IsFirst(string id) => !_learned.Contains(FirstMark(id));

    /// <summary>Le maître a-t-il encore besoin d'un coup de main aujourd'hui ?</summary>
    public bool CanHelp(MasterTrial trial, int day) => trial.ChoreOf(day) is not null && _helped.GetValueOrDefault(trial.Profession, int.MinValue) != day;

    /// <summary>Ce qu'on apprend à l'aider : beaucoup au début, un peu plus ensuite.</summary>
    public int ChoreXp(Profession profession) => 6 + (2 * Level(profession));

    /// <summary>Apporte au maître ce qui lui manque. Renvoie l'XP gagnée (0 : refusé).</summary>
    public int TryHelp(MasterTrial trial, int day, Inventory inventory)
    {
        if (!CanHelp(trial, day) || trial.ChoreOf(day) is not { } chore || !inventory.TryRemove(chore.ItemId, chore.Count))
        {
            return 0;
        }

        _helped[trial.Profession] = day;
        int xp = ChoreXp(trial.Profession);
        Gain(trial.Profession, xp);
        return xp;
    }

    /// <summary>Apprend une recette secrète (recette rare, maître). Faux si elle était déjà connue.</summary>
    public bool Learn(Recipe recipe) => !Knows(recipe) && _learned.Add(recipe.Id);

    /// <summary>Recette connue : ordinaire, apprise, ou découverte par le mérite.</summary>
    public bool Knows(Recipe recipe)
        => !recipe.Secret || _learned.Contains(recipe.Id) || (recipe.MeritLevel > 0 && Level(recipe.Profession) >= recipe.MeritLevel);

    /// <summary>Un maître prend le héros comme apprenti s'il a déjà le niveau minimum.</summary>
    public bool CanApprentice(Recipe recipe, int requiredLevel) => !Knows(recipe) && Level(recipe.Profession) >= requiredLevel && (!recipe.NeedsMaster || IsAdmitted(recipe.Profession));

    /// <summary>Le maître de ce métier a ouvert son atelier au héros.</summary>
    /// <remarks>Rangé avec les recettes apprises : c'est aussi un savoir reçu d'un maître.</remarks>
    public bool IsAdmitted(Profession profession) => _learned.Contains(AdmissionMark(profession));

    /// <summary>Le maître accepterait-il le héros aujourd'hui ?</summary>
    public bool CanJoin(MasterTrial trial, Inventory inventory)
        => !IsAdmitted(trial.Profession) && Level(trial.Profession) >= trial.MinLevel && inventory.Count(trial.ItemId) >= trial.Count;

    /// <summary>Présente la pièce au maître, qui la garde et ouvre son atelier. Faux si elle ne suffit pas.</summary>
    public bool TryJoin(MasterTrial trial, Inventory inventory)
        => CanJoin(trial, inventory) && inventory.TryRemove(trial.ItemId, trial.Count) && _learned.Add(AdmissionMark(trial.Profession));

    /// <summary>Partie commencée avant cette règle : qui a déjà pratiqué le métier garde l'accès à l'atelier.</summary>
    public void AdmitVeteran(Profession profession)
    {
        if (Xp(profession) > 0)
        {
            _learned.Add(AdmissionMark(profession));
        }
    }

    /// <summary>Rangé lui aussi avec les savoirs : ce qu'on a déjà fait une fois.</summary>
    private static string FirstMark(string id) => $"first:{id}";

    /// <summary>Compte une récolte ; la première de chaque sorte apprend le double.</summary>
    internal bool Practice(Profession profession, string id, int xp) => Gain(profession, _learned.Add(FirstMark(id)) ? xp * 2 : xp);

    private static string AdmissionMark(Profession profession) => $"master:{profession}";

    /// <param name="recipe">La recette.</param>
    /// <param name="inventory">Le sac.</param>
    /// <param name="place">Meilleur équipement disponible là où se trouve le héros.</param>
    public CraftStatus Check(Recipe recipe, Inventory inventory, CraftStation place)
        => !Knows(recipe) ? CraftStatus.Unknown
            : recipe.NeedsMaster && !IsAdmitted(recipe.Profession) ? CraftStatus.NeedsMaster
            : Level(recipe.Profession) < recipe.MinLevel ? CraftStatus.LevelTooLow
            : place < recipe.Station ? CraftStatus.WrongPlace
            : recipe.Ingredients.Any(i => inventory.Count(i.Key) < i.Value) ? CraftStatus.MissingIngredients
            : CraftStatus.Ready;

    /// <summary>
    /// Le prochain but : parmi ces recettes, celle que le héros sait déjà faire, dont il vient de trouver un ingrédient, et à
    /// laquelle il manque le moins de choses.
    /// </summary>
    /// <param name="recipes">Celles qui valent la peine d'être citées.</param>
    /// <param name="inventory">Le sac.</param>
    /// <param name="found">Ce qu'on vient de rapporter.</param>
    public (Recipe Recipe, string? Lacks, int Count)? Nearest(IEnumerable<Recipe> recipes, Inventory inventory, IReadOnlyCollection<string> found)
    {
        (Recipe Recipe, string? Lacks, int Count, int Total)? best = null;
        foreach (Recipe recipe in recipes.Where(r => r.Ingredients.Keys.Any(found.Contains)).OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            if (Check(recipe, inventory, CraftStation.Workshop) is not (CraftStatus.Ready or CraftStatus.MissingIngredients))
            {
                continue;
            }

            List<(string Id, int More)> lacks = recipe.Ingredients.Select(i => (i.Key, i.Value - inventory.Count(i.Key))).Where(i => i.Item2 > 0).OrderByDescending(i => i.Item2).ThenBy(i => i.Key, StringComparer.Ordinal).ToList();
            int total = lacks.Sum(l => l.More);
            if (best is null || total < best.Value.Total)
            {
                best = (recipe, lacks.FirstOrDefault().Id, lacks.FirstOrDefault().More, total);
            }
        }

        return best is { } b ? (b.Recipe, b.Lacks, b.Count) : null;
    }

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

        Gain(recipe.Profession, XpFor(recipe));
        _learned.Add(FirstMark(recipe.Id));
        return true;
    }

    /// <summary>Coups de main donnés, pour la sauvegarde.</summary>
    public Dictionary<string, int> CaptureHelp() => _helped.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value);

    /// <summary>État des métiers pour la sauvegarde.</summary>
    public Dictionary<string, int> Capture() => _xp.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value);
}

/// <summary>Une ressource à récolter dans le monde (données).</summary>
/// <param name="Id">Identifiant stable.</param>
/// <param name="Profession">Métier de récolte.</param>
/// <param name="MinLevel">Niveau à partir duquel on la remarque : avant, elle ne se montre pas.</param>
/// <param name="ItemId">Objet récolté.</param>
/// <param name="Min">Quantité minimale.</param>
/// <param name="Max">Quantité maximale.</param>
/// <param name="Xp">XP de métier.</param>
/// <param name="Feature">Décor voisin (aucun : elle pousse partout).</param>
/// <param name="Rarity">Une dalle sur combien, parmi celles qui conviennent.</param>
public sealed record GatherNode(string Id, Profession Profession, int MinLevel, string ItemId, int Min, int Max, int Xp, HexFeature Feature, int Rarity);

/// <summary>Résultat d'une récolte.</summary>
public sealed record GatherResult(string ItemId, int Count, bool LevelUp);

/// <summary>Où poussent les ressources, et ce qu'on en tire.</summary>
public static class Gathering
{
    /// <summary>Chance (sur 100) d'un exemplaire de plus, par niveau au-dessus de celui qu'il fallait.</summary>
    public const int BonusPerLevel = 20;

    /// <summary>Chance (sur 100) d'en tirer un de plus : c'est ce que gagne un bon bûcheron à être bon.</summary>
    public static int BonusChance(int level, int minLevel) => Math.Clamp((level - minLevel) * BonusPerLevel, 0, 100);

    /// <summary>À partir de combien de dalles du départ une ressource de ce niveau de métier est chez elle.</summary>
    private static readonly int[] Homes = { 0, 5, 14, 24, 36 };

    /// <summary>
    /// Fréquence d'une ressource à cette distance du départ (1 : celle de ses données). Les premières poussent partout, surtout
    /// là où l'on débute ; les suivantes se montrent de plus en plus loin, juste avant qu'on sache les cueillir (demande de
    /// l'auteur du 31/12/2026).
    /// </summary>
    public static float Spread(int minLevel, int distance)
    {
        int home = Homes[Math.Clamp(minLevel, 1, Homes.Length) - 1];
        if (home == 0)
        {
            return distance <= 20 ? 1.4f : Math.Max(0.6f, 1.4f - ((distance - 20) * 0.032f));
        }

        float reached = (distance - (home * 0.5f)) / (home * 0.5f);
        return reached >= 1f ? distance <= (home * 2) + 12 ? 1.5f : 1f : Math.Max(0f, reached);
    }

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
            if (Fits(cell, world, nodes[i].Feature) && Spread(nodes[i].MinLevel, cell.DistanceTo(HexCoord.Zero)) is > 0f and var share
                && Mix(cell, seed + (i * 7919)) % (uint)Math.Max(1, (int)MathF.Round(nodes[i].Rarity / share)) == 0)
            {
                return nodes[i];
            }
        }

        return null;
    }

    /// <summary>La remarque-t-on ? Un métier apprend d'abord à voir (demandé par l'auteur, 29/12/2026).</summary>
    public static bool Notices(GatherNode node, Crafts crafts) => crafts.Level(node.Profession) >= node.MinLevel;

    /// <summary>Ce qu'on vient d'apprendre à voir en passant d'un niveau à l'autre.</summary>
    public static IEnumerable<GatherNode> Revealed(IEnumerable<GatherNode> nodes, Profession profession, int before, int now)
        => nodes.Where(n => n.Profession == profession && n.MinLevel > before && n.MinLevel <= now);

    /// <summary>Récolte.</summary>
    /// <returns><c>null</c> si on n'a pas encore le niveau.</returns>
    public static GatherResult? Collect(GatherNode node, Crafts crafts, Inventory inventory, IRandom random)
    {
        if (!Notices(node, crafts))
        {
            return null;
        }

        int count = random.Next(node.Min, Math.Max(node.Min, node.Max) + 1);
        int bonus = BonusChance(crafts.Level(node.Profession), node.MinLevel);
        if (bonus > 0 && random.Next(0, 100) < bonus)
        {
            count++;
        }

        inventory.Add(node.ItemId, count);
        return new GatherResult(node.ItemId, count, crafts.Practice(node.Profession, node.Id, node.Xp));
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
