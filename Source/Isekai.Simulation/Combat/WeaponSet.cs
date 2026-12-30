using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>
/// L'arme qu'on porte dans le dos pendant un combat, avec ses cartes et ses enchaînements. En changer
/// (<see cref="CombatSession.TrySwapWeapon"/>) échange tout ce qu'elle contient avec ce qu'on a en main.
/// </summary>
/// <param name="Name">Nom affiché.</param>
/// <param name="Cards">Ses cartes, à part de celles qu'on joue.</param>
public sealed record WeaponSet(string Name, CardPiles Cards)
{
    public int Power { get; init; }

    /// <summary>Ce que fait le geste de la sortir.</summary>
    public Flourish Flourish { get; init; }

    public int SpellPower { get; init; }

    public int CritChance { get; init; }

    /// <summary>Une arme dans chaque main (voir <see cref="Combatant.HasTwoBlades"/>).</summary>
    public bool HasTwoBlades { get; init; }

    public IReadOnlyList<ComboDefinition> Combos { get; init; } = Array.Empty<ComboDefinition>();

    internal WeaponSet Copy() => this with { Cards = new CardPiles(Cards) };
}
