using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Ce que fera un rocher qu'on renverse.</summary>
/// <param name="Rock">D'où il part.</param>
/// <param name="Path">Cases où il roule, dans l'ordre (vide : il se brise sur place).</param>
/// <param name="Struck">Celui qu'il percute (<c>null</c> : personne).</param>
/// <param name="Sinks">Il finit dans l'eau.</param>
public sealed record ToppleForecast(HexCoord Rock, IReadOnlyList<HexCoord> Path, Combatant? Struck, bool Sinks)
{
    /// <summary>Un arbre s'abat sur tous ceux-là à la fois.</summary>
    public IReadOnlyList<Combatant> Under { get; init; } = Array.Empty<Combatant>();

    /// <summary>Où il s'arrête, en miettes.</summary>
    public HexCoord End => Path.Count > 0 ? Path[^1] : Rock;
}

/// <summary>Le courant qui court dans l'eau et les rochers qu'on renverse (§7.14).</summary>
/// <remarks>Comme pour le reste du décor, aucun hasard : tout se lit dans l'aperçu avant de valider.</remarks>
public sealed partial class CombatSession
{
    /// <summary>Jusqu'où le courant court dans l'eau, en cases autour de la cible.</summary>
    public const int CurrentReach = 4;

    // ───────────────────────────── Le courant ─────────────────────────────

    private bool IsOpenWater(HexCoord cell) => IsWater(cell) && !IsFrozenWater(cell);

    /// <summary>Tous ceux que le courant toucherait si la foudre tombait sur <paramref name="target"/>, elle comprise.</summary>
    /// <remarks>
    /// Il lui faut de l'eau : la rive où se tient la cible, ses habits trempés, ou la pluie (qui ne le mène qu'aux
    /// voisins). Il ne choisit pas son camp ; seul celui qui le lance est épargné.
    /// </remarks>
    public IReadOnlyList<Combatant> Conducted(Combatant source, Combatant target)
    {
        var shore = new HashSet<HexCoord>();
        var queue = new Queue<HexCoord>(HexCoord.Range(target.Position, 1).Where(IsOpenWater));
        var seen = new HashSet<HexCoord>(queue);
        while (queue.TryDequeue(out HexCoord water))
        {
            shore.UnionWith(HexCoord.Range(water, 1));
            foreach (HexCoord next in water.Neighbors())
            {
                if (IsOpenWater(next) && next.DistanceTo(target.Position) <= CurrentReach && seen.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        if (Damp)
        {
            shore.UnionWith(HexCoord.Range(target.Position, 1));
        }

        if (target.LostDecisionPoints > 0)
        {
            shore.Add(target.Position);
        }

        return _combatants.Where(c => c.IsActive && c != source && shore.Contains(c.Position)).OrderBy(c => c == target ? 0 : 1).ThenBy(c => c.Id).ToList();
    }

    /// <summary>Le courant court depuis la cible. Ni armure, ni parade n'y changent rien.</summary>
    public void Electrify(Combatant source, Combatant target, int damage)
    {
        IReadOnlyList<Combatant> struck = Conducted(source, target);
        if (struck.Count == 0 || IsOver)
        {
            return;
        }

        Events.Publish(new CurrentRanEvent(target.Position, struck));
        foreach (Combatant victim in struck)
        {
            Harm(victim, TerrainHarm.Current, damage);
        }
    }

    /// <summary>L'étincelle d'une pièce rare : elle saute de la cible à ses voisins, sans eau et sans se tromper de camp.</summary>
    private void Crackle(Combatant source, Combatant target)
    {
        List<Combatant> near = source.Perks.Spark <= 0 ? new() : EnemiesOf(source).Where(e => e != target && e.IsActive && e.Position.DistanceTo(target.Position) == 1).OrderBy(e => target.Position.ClockTo(e.Position)).ToList();
        if (near.Count == 0 || IsOver)
        {
            return;
        }

        Events.Publish(new CurrentRanEvent(target.Position, near));
        foreach (Combatant victim in near)
        {
            Harm(victim, TerrainHarm.Current, source.Perks.Spark);
        }
    }

    // ───────────────────────────── Les rochers ─────────────────────────────

    /// <summary>Y a-t-il encore un rocher debout sur cette case ?</summary>
    public bool IsRock(HexCoord cell) => Arena.TryGet(cell, out HexCell content) && content.Feature == HexFeature.Rock && !Ground.Toppled.Contains(cell);

    /// <summary>Dégâts d'un rocher qui roule sur quelqu'un.</summary>
    /// <param name="victim">Celui qui est dessous.</param>
    /// <param name="wellPlaced">Poussé de la bonne place : il a pris de l'élan.</param>
    public int BoulderDamage(Combatant victim, bool wellPlaced = false) => ShockDamage(victim) * (wellPlaced ? 3 : 2);

    public bool CanTopple(Combatant actor, HexCoord rock)
        => IsTurnOf(actor) && actor.DecisionPoints >= Rules.ToppleCost && actor.Position.DistanceTo(rock) == 1 && (IsRock(rock) || (IsTree(rock) && IsWellPlaced(actor.Position, rock)));

    /// <summary>Où roulerait ce rocher, poussé depuis <paramref name="from"/> : tout droit, jusqu'à ce que quelque chose l'arrête.</summary>
    public ToppleForecast ForecastTopple(HexCoord from, HexCoord rock)
    {
        if (IsTree(rock))
        {
            return ForecastFall(from, rock);
        }

        int reach = Rules.ToppleReach + (IsWellPlaced(from, rock) ? 2 : 0);
        HexCoord step = rock - from;
        var path = new List<HexCoord>();
        HexCoord cell = rock;
        while (path.Count < reach)
        {
            HexCoord next = cell + step;
            if (!Arena.Contains(next) || HeightDifference(next, cell) > 0)
            {
                break;
            }

            if (IsOpenWater(next))
            {
                path.Add(next);
                return new ToppleForecast(rock, path, null, true);
            }

            if (_combatants.FirstOrDefault(c => c.IsActive && c.Position == next) is { } struck)
            {
                return new ToppleForecast(rock, path, struck, false);
            }

            if (!CanStand(next))
            {
                break;
            }

            path.Add(next);
            cell = next;
        }

        return new ToppleForecast(rock, path, null, false);
    }

    /// <summary>Renverse le rocher voisin : il roule, écrase le premier venu, et laisse des gravats. Sa case se libère.</summary>
    public bool TryTopple(Combatant actor, HexCoord rock) => Act(new ToppleStep(actor.Id, rock.Q, rock.R), () => Topple(actor, rock));

    private bool Topple(Combatant actor, HexCoord rock)
    {
        if (!CanTopple(actor, rock))
        {
            return false;
        }

        actor.DecisionPoints -= Rules.ToppleCost;
        bool wellPlaced = IsWellPlaced(actor.Position, rock);
        if (IsTree(rock))
        {
            Fell(actor, rock);
            ForgetSpotsOf(rock);
            return true;
        }

        ToppleForecast roll = ForecastTopple(actor.Position, rock);
        ForgetSpotsOf(rock);
        Ground.Topple(rock);
        Events.Publish(new RockToppledEvent(actor, rock, roll.Path, roll.Struck, roll.Sinks));
        if (!roll.Sinks)
        {
            SetGround(roll.End, GroundKind.Rubble, int.MaxValue);
        }

        if (roll.Struck is { } struck)
        {
            Harm(struck, TerrainHarm.Boulder, BoulderDamage(struck, wellPlaced));
        }

        return true;
    }
}
