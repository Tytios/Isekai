using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>
/// Un entraînement du village (§4, §7.8 : spécialisation) : une leçon payante, réservée à un
/// rang, qui modifie une règle de base pour toujours.
/// </summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Price">Prix en couronnes.</param>
/// <param name="MinRank">Rang d'aventurier requis.</param>
/// <param name="FatigueMultiplier">Multiplie la fatigue (0,75 : 25 % de fatigue en moins).</param>
/// <param name="KeptDecisionPoints">PD non dépensés gardés pour le tour suivant.</param>
public sealed record TrainingDefinition(string Id, string Name, int Price, int MinRank, float FatigueMultiplier = 1f, int KeptDecisionPoints = 0);

/// <summary>Les entraînements suivis par le héros.</summary>
public sealed class Training
{
    private readonly HashSet<string> _learned;

    public Training(IEnumerable<string>? learned = null) => _learned = new HashSet<string>(learned ?? Array.Empty<string>(), StringComparer.Ordinal);

    public IReadOnlyCollection<string> Learned => _learned;

    public bool Knows(string id) => _learned.Contains(id);

    /// <summary>Suit un entraînement : rang suffisant, bourse suffisante, pas déjà appris.</summary>
    public bool TryLearn(TrainingDefinition training, int rank, Purse purse)
    {
        if (Knows(training.Id) || rank < training.MinRank || !purse.TrySpend(training.Price))
        {
            return false;
        }

        _learned.Add(training.Id);
        return true;
    }

    /// <summary>Multiplicateur de fatigue cumulé des entraînements suivis.</summary>
    public float FatigueMultiplier(IEnumerable<TrainingDefinition> all)
        => all.Where(t => Knows(t.Id)).Aggregate(1f, (m, t) => m * t.FatigueMultiplier);

    /// <summary>PD gardés d'un tour à l'autre grâce aux entraînements suivis.</summary>
    public int KeptDecisionPoints(IEnumerable<TrainingDefinition> all)
        => all.Where(t => Knows(t.Id)).Sum(t => t.KeptDecisionPoints);
}
