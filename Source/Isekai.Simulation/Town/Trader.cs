using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>
/// Quelqu'un qui vend (demande de l'auteur du 25/12/2026) : on va le voir, on ne trouve chez lui que ce dont il
/// fait commerce, et seulement quand il est à son poste.
/// </summary>
/// <param name="Id">Habitant.</param>
/// <param name="Wares">Ce dont il fait commerce, à l'achat comme à la vente (« w:… » pour une arme).</param>
/// <param name="General">Il tient le bazar : il rachète tout, et vend ce que personne d'autre ne vend ici.</param>
/// <param name="Places">Où il sert. Ailleurs, il mange, il boit ou il dort.</param>
public sealed record Trader(string Id, IReadOnlyCollection<string> Wares, bool General, IReadOnlyCollection<string> Places)
{
    /// <summary>Un spécialiste sait ce que vaut sa marchandise : il la paie un peu mieux que le bazar.</summary>
    public const double ExpertBonus = 1.15;

    /// <summary>Trouve-t-on cette marchandise chez lui ?</summary>
    /// <param name="good">Marchandise.</param>
    /// <param name="town">Tous ceux qui vendent dans ce village, lui compris.</param>
    public bool Carries(string good, IEnumerable<Trader> town)
        => Wares.Contains(good) || (General && !town.Any(t => t.Id != Id && t.Wares.Contains(good)));

    /// <summary>Rachète-t-il cet objet ?</summary>
    public bool Buys(string good) => General || Wares.Contains(good);

    /// <summary>Ce qu'il ajoute au prix courant quand on lui vend.</summary>
    public double BonusFor(string good) => Wares.Contains(good) ? ExpertBonus : 1.0;

    /// <summary>Sert-il en ce moment ?</summary>
    public bool Serves(ScheduleEntry? now) => now is not null && Places.Contains(now.Place);

    /// <summary>Heure à laquelle il reprend son poste (<c>null</c> : jamais, ou il y est toute la journée).</summary>
    public double? NextOpening(IReadOnlyList<ScheduleEntry> schedule, double hour)
        => schedule.Where(e => Places.Contains(e.Place)).Select(e => (double?)e.FromHour).OrderBy(h => (h!.Value - hour + 24.0) % 24.0).FirstOrDefault(h => h!.Value != hour);
}
