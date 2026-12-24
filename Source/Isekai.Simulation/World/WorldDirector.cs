using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

/// <summary>Une espèce vue par le directeur : combien de monstres, combien de repaires.</summary>
/// <param name="Id">Identifiant de l'espèce.</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Population">Monstres vivants recensés.</param>
/// <param name="Lairs">Repaires de l'espèce dans la zone recensée.</param>
/// <param name="Level">Niveau de l'espèce (récompenses, rang demandé).</param>
public sealed record SpeciesCensus(string Id, string Name, int Population, int Lairs, int Level);

/// <summary>Un objet vu par le directeur : son nom, son prix de base, son facteur de marché.</summary>
public sealed record GoodsCensus(string Id, string Name, int BasePrice, double Factor);

/// <summary>Ce que décide le directeur à une revue : quêtes à afficher et à retirer.</summary>
public sealed record DirectorReview(IReadOnlyList<QuestDefinition> Post, IReadOnlyList<string> Withdraw);

/// <summary>
/// Le directeur du monde (demande de l'auteur du 14/12/2026) : une « intelligence globale » qui
/// surveille la population des monstres et le marché, et réagit par la guilde.
/// </summary>
/// <remarks>
/// <para>
/// <b>Population</b> : chaque repaire « devrait » abriter <see cref="HealthyPerLair"/> monstres.
/// Les meutes grandissent seules (<see cref="ShouldBreed"/>) jusqu'à <see cref="MaxPerLair"/>.
/// Au-delà de la cible de <see cref="CullThreshold"/> monstres, la guilde affiche une quête
/// d'abattage, mieux payée si l'excès est grand ; elle la retire quand l'équilibre revient.
/// </para>
/// <para>
/// <b>Marché</b> : quand un objet manque (prix ≥ ×<see cref="ShortageFactor"/>), la guilde
/// demande d'en rapporter, au prix du marché majoré.
/// </para>
/// <para>
/// <b>Aventuriers</b> : quand des groupes ont péri, la guilde en forme de nouveaux
/// (<see cref="ShouldFormParty"/>). Tout cela tourne que le héros soit là ou non.
/// </para>
/// </remarks>
public static class WorldDirector
{
    public const int HealthyPerLair = 1;
    public const int MaxPerLair = 3;
    public const int CullThreshold = 3;
    public const double ShortageFactor = 1.4;

    /// <summary>Préfixe des quêtes d'abattage (une par espèce).</summary>
    public const string CullPrefix = "cull_";

    /// <summary>Préfixe des quêtes de pénurie (une par objet).</summary>
    public const string ShortagePrefix = "need_";

    public static int Target(SpeciesCensus species) => species.Lairs * HealthyPerLair;

    /// <summary>Vrai si l'espèce a encore de la place pour un petit (meutes non pleines).</summary>
    public static bool ShouldBreed(SpeciesCensus species) => species.Lairs > 0 && species.Population < species.Lairs * MaxPerLair;

    /// <summary>
    /// Annonces urgentes affichées en même temps, au plus. Demande de l'auteur (24/12/2026) : elles
    /// inondaient le tableau ; une seule, la plus grave, garde son poids.
    /// </summary>
    public const int MaxUrgent = 1;

    /// <summary>Une quête urgente paie le double d'une prime ordinaire.</summary>
    public const int UrgentBonus = 2;

    /// <summary>Vrai s'il manque des groupes d'aventuriers (au plus un nouveau à la fois).</summary>
    public static bool ShouldFormParty(int parties, int wanted) => parties < wanted;

    /// <summary>Quête d'abattage pour une espèce trop nombreuse, ou <c>null</c>.</summary>
    public static QuestDefinition? CullQuest(SpeciesCensus species)
    {
        int excess = species.Population - Target(species);
        if (excess < CullThreshold)
        {
            return null;
        }

        int count = Math.Min(6, excess);
        MonsterRank rank = MonsterRanks.OfLevel(species.Level);
        return new QuestDefinition(
            CullPrefix + species.Id,
            $"{species.Name} : ils sont trop",
            $"{species.Population} recensés autour du hameau, on en tolère {Target(species)}. Avant qu'ils ne descendent jusqu'aux maisons, la guilde double la prime.",
            QuestKind.Hunt,
            species.Id,
            count,
            MonsterRanks.HunterFor(rank),
            count * MonsterRanks.Bounty(species.Level) * UrgentBonus,
            count * (3 + species.Level),
            2 + count,
            0) { Urgent = true };
    }

    /// <summary>Quête de pénurie pour un objet rare sur le marché, ou <c>null</c>.</summary>
    public static QuestDefinition? ShortageQuest(GoodsCensus goods)
    {
        if (goods.Factor < ShortageFactor || goods.BasePrice <= 0)
        {
            return null;
        }

        const int count = 3;
        int reward = (int)Math.Ceiling(goods.BasePrice * goods.Factor * count * 1.25);
        return new QuestDefinition(
            ShortagePrefix + goods.Id,
            $"On manque de : {goods.Name.ToLowerInvariant()}",
            $"Plus rien chez le marchand, et les prix ont pris ×{goods.Factor:0.0}. La guilde rachète tout ce qu'on lui apporte, au-dessus du cours.",
            QuestKind.Gather,
            goods.Id,
            count,
            AdventurerRank.F,
            reward,
            count * 4,
            2,
            0) { Urgent = true };
    }

    /// <summary>
    /// Revue périodique : quêtes à afficher (espèces en surnombre, objets en pénurie) et quêtes du
    /// directeur à retirer (situation revenue à la normale, ou quête déjà rendue).
    /// </summary>
    /// <param name="species">Recensement des espèces.</param>
    /// <param name="goods">État du marché.</param>
    /// <param name="posted">Quêtes du directeur actuellement au tableau.</param>
    /// <param name="inProgress">Identifiants des quêtes acceptées par le héros (on n'y touche pas).</param>
    public static DirectorReview Review(IEnumerable<SpeciesCensus> species, IEnumerable<GoodsCensus> goods, IEnumerable<QuestDefinition> posted, IReadOnlySet<string> inProgress)
    {
        var current = posted.ToDictionary(q => q.Id, StringComparer.Ordinal);
        // Celle qui est déjà affichée reste tant que le problème dure ; sinon la plus grave, au montant de sa prime.
        var wanted = species.Select(CullQuest).Concat(goods.Select(ShortageQuest)).OfType<QuestDefinition>()
            .OrderByDescending(q => current.ContainsKey(q.Id))
            .ThenByDescending(q => q.RewardGold)
            .ThenBy(q => q.Id, StringComparer.Ordinal)
            .Take(MaxUrgent)
            .ToDictionary(q => q.Id, StringComparer.Ordinal);

        // Une quête déjà affichée n'est remplacée que si sa demande change (évite le clignotement).
        List<QuestDefinition> post = wanted.Values
            .Where(q => !inProgress.Contains(q.Id) && (!current.TryGetValue(q.Id, out QuestDefinition? old) || old.Count != q.Count))
            .OrderBy(q => q.Id, StringComparer.Ordinal)
            .ToList();
        List<string> withdraw = current.Keys.Where(id => !wanted.ContainsKey(id) && !inProgress.Contains(id)).Order(StringComparer.Ordinal).ToList();
        return new DirectorReview(post, withdraw);
    }
}

/// <summary>Noms des groupes et des aventuriers formés en cours de partie.</summary>
public static class AdventurerNames
{
    private static readonly string[] Companies = { "Compagnie", "Lames", "Gardiens", "Veilleurs", "Frères d'armes", "Chasseurs" };
    private static readonly string[] Places = { "du Gué", "de l'Aube", "d'Argent", "du Vieux Chêne", "de la Croisée", "des Brumes", "du Loup Gris", "de Pierrefeu" };
    private static readonly string[] FirstNames = { "Aldric", "Maëlle", "Joran", "Sélène", "Bastien", "Isolde", "Garin", "Nora", "Tibalt", "Ysé", "Corentin", "Léane", "Hugues", "Mira", "Edwin", "Anouk" };

    /// <summary>Nom d'une nouvelle compagnie, différent des noms déjà pris si possible.</summary>
    public static string Company(IRandom random, IReadOnlyCollection<string> taken)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            string name = $"{Companies[random.Next(0, Companies.Length)]} {Places[random.Next(0, Places.Length)]}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }

        return $"Compagnie n° {taken.Count + 1}";
    }

    /// <summary>Prénom d'une nouvelle recrue, suivi de son métier (« Garin le Rôdeur »).</summary>
    public static string Recruit(IRandom random, string trade, IReadOnlyCollection<string> taken)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            string name = $"{FirstNames[random.Next(0, FirstNames.Length)]} {trade}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }

        return $"{FirstNames[random.Next(0, FirstNames.Length)]} {trade} {taken.Count + 1}";
    }
}
