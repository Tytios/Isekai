using System;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Coup préparé au corps à corps : l'arme reste levée, sans viser personne, et tombe sur le premier ennemi qui vient au contact,
/// ou qui y frappe. Si l'un d'eux y est encore au début du tour suivant, il le prend aussi. Tant que personne ne vient, il attend : il ne se perd jamais dans le vide (demandé par l'auteur le 29/12/2026).
/// </summary>
/// <param name="Amount">Dégâts.</param>
/// <param name="Reach">Jusqu'où il porte, en cases.</param>
/// <param name="Push">De combien de cases il repousse (le bâton).</param>
/// <param name="Daze">PD qu'y laisse celui qu'il touche (le bouclier).</param>
public sealed record LyingInWaitEffect(int Amount, int Reach = 1, int Push = 0, int Daze = 0) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.RaiseBrace(source, new Brace(Amount, card) { Reach = Reach, Lasts = true, Push = Push, Daze = Daze });

    /// <summary>Rien ne presse : il servira. Il vaut plus contre qui doit venir au contact.</summary>
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => source.Brace is null && combat.EnemiesOf(source).Any(e => e.Position.DistanceTo(source.Position) <= 5)
            ? Math.Max(1, (Amount + Push + Daze) * (combat.EnemiesOf(source).All(e => e.Ai is { KeepsDistance: true }) ? 1 : 2) / 3) : 0;
}
