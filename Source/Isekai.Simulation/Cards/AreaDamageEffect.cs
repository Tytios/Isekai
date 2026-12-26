using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Cards;

/// <summary>Forme d'une attaque qui touche plusieurs ennemis.</summary>
public enum AreaShape
{
    /// <summary>Tout autour du lanceur (tourbillon) : la carte ne demande pas de cible.</summary>
    AroundSelf,

    /// <summary>La cible et ceux qui sont près d'elle (boule de feu).</summary>
    AroundTarget,

    /// <summary>Un large arc : la cible, et ses voisins qui sont aussi au contact du lanceur (fauchage).</summary>
    Arc,

    /// <summary>Tout ce qui se tient sur la ligne, de la main à la pointe : la cible et qui est devant ou derrière elle (embrochage).</summary>
    Line,
}

/// <summary>Dégâts de zone : chaque ennemi de la zone reçoit le coup. Les alliés sont épargnés.</summary>
public sealed record AreaDamageEffect(int Amount, AreaShape Shape, int Radius = 1, bool IgnoresBlock = false) : ICardEffect
{
    /// <summary>Ennemis touchés si le lanceur frappe depuis <paramref name="from"/>, la cible en premier.</summary>
    public IReadOnlyList<Combatant> Victims(CombatSession combat, Combatant source, HexCoord from, Combatant? target)
    {
        if (Shape != AreaShape.AroundSelf && target is null)
        {
            return System.Array.Empty<Combatant>();
        }

        HashSet<HexCoord> line = Shape == AreaShape.Line ? Thrust(from, target!.Position) : new HashSet<HexCoord>();
        return combat.EnemiesOf(source)
            .Where(e => Shape switch
            {
                AreaShape.AroundSelf => e.Position.DistanceTo(from) <= Radius,
                AreaShape.AroundTarget => e.Position.DistanceTo(target!.Position) <= Radius,
                AreaShape.Line => e == target || line.Contains(e.Position),
                _ => e == target || (e.Position.DistanceTo(target!.Position) <= 1 && e.Position.DistanceTo(from) <= 1),
            })
            .OrderBy(e => e == target ? 0 : 1)
            .ThenBy(e => e.Id)
            .ToList();
    }

    /// <summary>Cases traversées jusqu'à <see cref="Radius"/> cases de la main, dans la direction de la cible.</summary>
    private HashSet<HexCoord> Thrust(HexCoord from, HexCoord target)
    {
        HexCoord way = target - from;
        HexCoord far = from;
        for (int i = 0; i < Radius; i++)
        {
            far += way;
        }

        return HexCoord.Line(from, far).Where(c => c.DistanceTo(from) is var d && d >= 1 && d <= Radius).Concat(HexCoord.Line(from, target).Skip(1)).ToHashSet();
    }

    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        foreach (Combatant victim in Victims(combat, source, source.Position, target))
        {
            if (combat.IsOver)
            {
                return;
            }

            combat.DealDamage(source, victim, Amount, IgnoresBlock, card);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target) => ScoreFrom(combat, source, source.Position, target, null);

    /// <summary>Intérêt de la zone depuis une autre case (l'IA y pense avant de bouger).</summary>
    public int ScoreFrom(CombatSession combat, Combatant source, HexCoord from, Combatant? target, CardDefinition? card)
        => Victims(combat, source, from, target).Sum(v => DamageEffect.Worth(combat.PreviewDamage(source, v, Amount, card), v, IgnoresBlock));
}
