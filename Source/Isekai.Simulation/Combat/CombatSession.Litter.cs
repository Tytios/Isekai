using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Ce qui traîne sur le terrain (pierre, branche, sable) : le héros qui passe sur la case le ramasse, et l'a en main
/// jusqu'à la fin du combat ou jusqu'à ce qu'il s'en serve.
/// </summary>
/// <remarks>Se baisser ne coûte rien de plus que les pas : c'est le détour qui se paie.</remarks>
public sealed partial class CombatSession
{
    /// <summary>On ne pose rien plus près du héros que cela : sinon la chose serait donnée, pas gagnée.</summary>
    private const int NearestLitter = 2;

    /// <summary>Et rien de plus loin : personne ne traverse un terrain pour un caillou.</summary>
    private const int FarthestLitter = 4;

    // Les mêmes exemplaires dans le combat et dans ses aperçus : une carte prévue reste jouable une fois ramassée.
    private readonly Dictionary<HexCoord, CardInstance> _litter = new();

    /// <summary>Ce qui traîne, par case.</summary>
    public IReadOnlyDictionary<HexCoord, CardInstance> Litter => _litter;

    /// <summary>Pose une chose sur une case, avant le premier tour.</summary>
    public void Drop(HexCoord cell, CardDefinition card) => _litter[cell] = new CardInstance(card);

    /// <summary>
    /// Cases où laisser traîner des choses pour ce combattant : libres, qu'il peut atteindre à pied, ni sous son nez ni au
    /// bout du monde.
    /// </summary>
    public List<HexCoord> LitterSpots(Combatant finder, int count, IRandom random)
    {
        HashSet<HexCoord> taken = _combatants.Select(c => c.Position).Concat(_litter.Keys).ToHashSet();
        var steps = new Dictionary<HexCoord, int> { [finder.Position] = 0 };
        var open = new Queue<HexCoord>(steps.Keys);
        while (open.Count > 0)
        {
            HexCoord cell = open.Dequeue();
            foreach (HexCoord next in cell.Neighbors().Where(n => steps[cell] < FarthestLitter && !taken.Contains(n) && CanStand(n) && !steps.ContainsKey(n)))
            {
                steps[next] = steps[cell] + 1;
                open.Enqueue(next);
            }
        }

        List<HexCoord> spots = steps.Keys.Where(c => c.DistanceTo(finder.Position) >= NearestLitter).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        random.Shuffle(spots);
        return spots.Take(count).ToList();
    }

    /// <summary>Se baissent les héros menés par leur joueur, et les chapardeurs. Les autres ne sauraient qu'en faire.</summary>
    private void PickUpAlong(Combatant combatant, IEnumerable<HexCoord> path)
    {
        if (combatant.Ai is not (null or { Scavenges: true }) || !combatant.IsActive)
        {
            return;
        }

        foreach (HexCoord cell in path)
        {
            if (_litter.Remove(cell, out CardInstance? found))
            {
                combatant.Cards.AddToBelt(found);
                Events.Publish(new LitterPickedUpEvent(combatant, cell, found.Definition));
            }
        }
    }

    /// <summary>Ce qu'un chapardeur n'a pas eu le temps de lancer retombe où il est mort : l'abattre vite le rend.</summary>
    private void DropFinds(Combatant combatant)
    {
        if (combatant.Ai is { Scavenges: true } && combatant.Cards.Belt.FirstOrDefault() is { } kept && !_litter.ContainsKey(combatant.Position))
        {
            combatant.Cards.DropFromBelt(kept);
            _litter[combatant.Position] = kept;
            Events.Publish(new LitterDroppedEvent(combatant, combatant.Position, kept.Definition));
        }
    }
}
