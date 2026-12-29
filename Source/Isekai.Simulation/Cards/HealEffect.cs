using System;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>Rend des PV au lanceur (potion, bandage).</summary>
public sealed record HealEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.Heal(source, Amount);

    public int Score(CombatSession combat, Combatant source, Combatant? target) => Math.Min(Amount, source.MaxHp - source.Hp) / 2;
}

/// <summary>Soigne le plus blessé des siens, à portée et en vue : le guérisseur choisit seul.</summary>
public sealed record MendAllyEffect(int Amount, int Range) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (combat.MostHurt(source, Range) is { } hurt)
        {
            combat.Heal(hurt, Amount);
        }
    }

    // Un PV rendu vaut presque un PV pris : il soigne dès que le soin n'est pas gâché, sans oublier de se battre.
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => combat.MostHurt(source, Range) is { } hurt && Math.Min(Amount, hurt.MaxHp - hurt.Hp) is var given && given * 2 >= Amount ? given + 2 : 0;
}

/// <summary>Retire des cartes de statut, de la main d'abord, puis de la pioche et de la défausse (cataplasme, antidote).</summary>
public sealed record CureStatusEffect(int Count) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.CureStatus(source, Count);

    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => Math.Min(Count, source.Cards.Hand.Count(c => c.Definition.Kind == CardKind.Status)) * 4;
}
