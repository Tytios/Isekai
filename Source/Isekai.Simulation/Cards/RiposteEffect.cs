using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Ce que certaines gardes ajoutent à la parade : un coup entièrement arrêté se paie. La dague rend le coup, la lance tient
/// l'attaquant à distance. Une seule fois par garde.
/// </summary>
/// <param name="Damage">Dégâts rendus.</param>
/// <param name="Push">Cases dont l'attaquant est repoussé.</param>
/// <param name="Reach">Jusqu'où elle porte, en cases.</param>
public sealed record RiposteEffect(int Damage, int Push = 0, int Reach = 1) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => source.Riposte = new Riposte(Damage, Push, Reach);

    /// <summary>Un petit plus : la parade compte déjà pour elle-même.</summary>
    public int Score(CombatSession combat, Combatant source, Combatant? target) => 0;
}
