using System;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

// Les gestes appris des bêtes marquantes (§7.2 bis) : un effet par bête, que rien d'autre ne donne.

/// <summary>Dégâts, plus la parade qu'on a sur soi, dans la limite de <paramref name="Cap"/>. La parade reste.</summary>
public sealed record BulwarkEffect(int Amount, int Cap) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.DealDamage(source, target, Amount + Math.Min(Cap, source.Block), card: card);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => target is null ? 0 : combat.PreviewDamage(source, target, Amount + Math.Min(Cap, source.Block));
}

/// <summary>La cible aura moins de PD à son prochain tour. Deux fois de suite ne compte pas double.</summary>
public sealed record RobEffect(int Points) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is { IsActive: true })
        {
            combat.Rob(target, Points);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target) => target is null || target.LostDecisionPoints >= Points ? 0 : Points;
}

/// <summary>Le lanceur et sa cible échangent leurs places.</summary>
public sealed record TradePlacesEffect : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is { IsActive: true })
        {
            combat.TradePlaces(source, target);
        }
    }

    // Une bête n'en tirerait rien de sensé : elle le garde pour ses dégâts.
    public int Score(CombatSession combat, Combatant source, Combatant? target) => 0;
}

/// <summary>Attire la cible vers soi, jusqu'au contact au plus.</summary>
public sealed record PullEffect(int Distance) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.Pull(source, target, Distance);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => source.Ai is { SeeksContact: true } && target is not null ? Math.Min(Distance, source.Position.DistanceTo(target.Position) - 1) : 0;
}

/// <summary>Reprend en main la dernière attaque jouée. Elle se paiera de nouveau.</summary>
public sealed record RereadEffect : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
        => source.Cards.TakeBack(c => c.Kind == CardKind.Attack && c != card);

    public int Score(CombatSession combat, Combatant source, Combatant? target) => source.Cards.Discard.Any(c => c.Definition.Kind == CardKind.Attack) ? 2 : 0;
}

/// <summary>Des pas de plus pour ce tour.</summary>
public sealed record StrideEffect(int Steps) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.Quicken(source, Steps);

    public int Score(CombatSession combat, Combatant source, Combatant? target) => 0;
}
