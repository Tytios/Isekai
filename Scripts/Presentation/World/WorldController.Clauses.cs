using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les contrats à condition (§10.5 ter, demandés par l'auteur le 29/12/2026) : au bas de certaines annonces, une façon de se
/// battre et la mauvaise raison qui va avec. Tenue, elle fait monter la prime ; ratée, elle ne coûte rien.
/// </summary>
public partial class WorldController
{
    private ClauseBook _clauses = new();
    private FightFacts _facts = new();

    private IReadOnlyList<ClauseDefinition> ClauseRules => Catalog.Clauses.Select(c => c.ToDefinition()).ToList();

    /// <summary>La clause de cette annonce : celle qu'on a emportée, ou celle qui est écrite dessus aujourd'hui.</summary>
    private (ClauseResource Clause, bool Kept)? ClauseOf(QuestDefinition quest)
    {
        if (_guild.ActiveQuests.Any(q => q.Id == quest.Id))
        {
            return _clauses.Of(quest.Id) is { } taken && Catalog.Clauses.FirstOrDefault(c => c.Id == taken.Clause) is { } mine ? (mine, taken.Kept) : null;
        }

        // Un papier marqué par un échec a déjà de quoi lire au bas.
        return !_guild.IsPosted(quest.Id) && _fates.MarkOf(quest.Id) is null
            && ClauseBook.Offer(quest, OwnerOf(quest.Id)?.Board.Day ?? 0, ClauseRules) is { } offered
            ? (Catalog.Clauses.First(c => c.Id == offered.Id), false) : null;
    }

    /// <summary>Le mot au bas du papier, toujours le même pour une même annonce.</summary>
    private static string ClauseNote(ClauseResource clause, int seed)
        => clause.Notes.Length == 0 ? string.Empty : $"{GameTranslation.Say(clause.Notes[seed % clause.Notes.Length])} (+{ClausePercent(clause)} %)";

    /// <summary>La clause d'une quête suivie, pour l'écran.</summary>
    private (string Text, bool Kept) ClauseLine(string questId)
        => _guild.ActiveQuests.FirstOrDefault(q => q.Id == questId) is { } quest && ClauseOf(quest) is { } held ? (held.Clause.Short, held.Kept) : (string.Empty, false);

    private static string ClausePercent(ClauseResource clause) => $"{Godot.Mathf.RoundToInt(clause.Share * 100f)}";

    /// <summary>Regarde comment le héros se bat : la clause se juge à la fin.</summary>
    private void WatchFight(CombatSession session, Combatant hero)
        => _facts = new FightFacts
        {
            Night = DayClock.IsNight(WorldHour),
            BareHead = !_outfit.Worn.ContainsKey(WornSlot.Hat),
            WornWeapon = _loadout.MainHand is { } arm && _upkeep.ConditionOf(arm.Id, SolidityOf(arm.Id)) != Condition.Good,
        }.Follow(session, hero);

    /// <summary>Après une victoire contre la bonne bête.</summary>
    private IEnumerable<string> JudgeClauses(IReadOnlySet<string> slain)
    {
        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => q.Kind == QuestKind.Hunt && slain.Contains(q.TargetId)).ToList())
        {
            if (ClauseOf(quest) is not { Kept: false } open)
            {
                continue;
            }

            string asked = GameTranslation.Say(open.Clause.Short);
            yield return _clauses.Judge(quest.Id, open.Clause.ToDefinition(), _facts)
                ? $"CLAUSE TENUE : {asked}. Prime +{ClausePercent(open.Clause)} %."
                : $"Clause ({asked}) : pas cette fois. Tu peux réessayer.";
        }
    }
}
