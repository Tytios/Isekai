using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les combats qui demandent autre chose que tout abattre (§8.3) : vagues, voleur, tenir, protéger, rituel. Ce fichier
/// dit seulement lequel convient à la rencontre ; les règles sont dans <c>CombatSession.Goals.cs</c>.
/// </summary>
public partial class WorldController
{
    /// <summary>Identifiant du protégé, et du premier ennemi des vagues.</summary>
    private const int WardId = 90;
    private const int WaveId = 200;

    /// <summary>Les renforts viennent d'aussi loin, en dalles.</summary>
    private const int WaveReach = 4;

    /// <summary>But d'une rencontre, et ceux qu'il amène.</summary>
    private sealed class FightPlan
    {
        public FightGoal? Goal { get; init; }

        /// <summary>Ennemis à venir, vague par vague.</summary>
        public List<List<WorldMonster>> Waves { get; init; } = new();

        /// <summary>Celui qu'il faut protéger.</summary>
        public PeddlerResource? Ward { get; init; }
    }

    /// <summary>« --goal=Thief » : impose un but (captures, sondes).</summary>
    private static FightGoalKind? ForcedGoal()
        => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--goal=", System.StringComparison.Ordinal)) is { } text
            && System.Enum.TryParse(text["--goal=".Length..], out FightGoalKind kind) ? kind : null;

    /// <summary>Choisit un but qui va de soi dans la situation, ou aucun : un combat simple doit rester le plus courant.</summary>
    private FightPlan PlanFight(List<WorldMonster> fighters, WorldMonster trigger, int seed)
    {
        FightGoalKind? forced = ForcedGoal();
        PeddlerResource? inDanger = forced == FightGoalKind.Protect ? Catalog.Living?.Peddlers.FirstOrDefault() : forced is null ? _roadFight?.Who : null;
        if (inDanger is not null)
        {
            return new FightPlan { Goal = new FightGoal(FightGoalKind.Protect, WardId), Ward = inDanger };
        }

        if (!IsGuest && KinPlan(fighters) is { } called)
        {
            return called;
        }

        // Une bête d'épreuve, un gardien ou une proie de contrat se règlent d'homme à bête. L'ami d'une partie en ligne qui
        // se bat seul n'a reçu que ses propres monstres : personne ne peut arriver.
        if (IsGuest || fighters.Any(m => m.IsExamBeast || m.IsGuardian || m.IsMaster || m.IsQuarry || m.Data.IsBoss)
            || (forced is null && OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--probe", System.StringComparison.Ordinal))))
        {
            return new FightPlan();
        }

        var dice = new SeededRandom(seed ^ 0x60A1);
        bool Chance(FightGoalKind kind, int percent) => forced is { } only ? only == kind : dice.Next(0, 100) < percent;
        int strength = fighters.Sum(m => m.Level);
        int Rank(System.Func<WorldMonster, bool> who) => fighters.FindLastIndex(m => who(m)) + 1;

        // Le camp des bandits donne l'alerte : ceux du dessous montent.
        if (_sentinels.Contains(trigger) && _living?.Camp is { } camp && Chance(FightGoalKind.Waves, 70))
        {
            MonsterResource fresh = Catalog.Living?.Rookie ?? trigger.Data;
            return Waves(Enumerable.Range(0, camp.Number > 2 ? 2 : 1).Select(_ => new List<WorldMonster> { Outlaw(fresh, camp, alone: false) }).ToList());
        }

        if (fighters.Count > 1 && fighters.FirstOrDefault(m => m.Data.Calls is not null) is { Data.Calls: { } summoned } caster && Chance(FightGoalKind.Ritual, 60))
        {
            WorldMonster beast = Extra((MonsterResource)summoned, trigger.Cell);
            // Appelé par un débutant, ce qui vient est à sa mesure.
            beast.Toughness = Mathf.Clamp((_progress.Level + 1f) / beast.Data.Level, 0.5f, 1f);
            beast.Hp = beast.MaxHp;
            return new FightPlan { Goal = new FightGoal(FightGoalKind.Ritual, Rank(m => m == caster), 3), Waves = { new List<WorldMonster> { beast } } };
        }

        if (fighters.Count > 1 && fighters.Any(IsRobber) && Chance(FightGoalKind.Thief, 40))
        {
            return new FightPlan { Goal = new FightGoal(FightGoalKind.Thief, Rank(m => IsRobber(m) && m.Data.Calls is null), 3) };
        }

        // Plus forts que soi : une meute ne s'acharne pas sur une proie qui tient tête.
        if (fighters.Count > 1 && !fighters.Any(IsRobber) && (forced is not null || strength >= _progress.Level * 1.5f) && Chance(FightGoalKind.Hold, 75))
        {
            return new FightPlan { Goal = new FightGoal(FightGoalKind.Hold, Rounds: 4) };
        }

        // Au milieu de leur territoire, le bruit attire les autres.
        List<WorldMonster> near = InDen ? new List<WorldMonster>() : _monsters
            .Where(m => !fighters.Contains(m) && !m.Busy && !m.IsAlpha && trigger.Herd is not null && m.Herd == trigger.Herd && m.Cell.DistanceTo(trigger.Cell) <= WaveReach)
            .OrderBy(m => m.Cell.DistanceTo(trigger.Cell)).Take(3).ToList();
        if (forced == FightGoalKind.Waves && near.Count == 0)
        {
            near = Enumerable.Range(0, 3).Select(_ => Extra(trigger.Data, trigger.Cell)).ToList();
        }

        while (near.Count > 0 && forced is null && strength + near.Sum(m => m.Level) > _progress.Level * 2)
        {
            near.RemoveAt(near.Count - 1);
        }

        return near.Count > 0 && Chance(FightGoalKind.Waves, 60)
            ? Waves(near.Chunk(2).Select(c => c.ToList()).ToList())
            : new FightPlan();
    }

    private static FightPlan Waves(List<List<WorldMonster>> waves) => new() { Goal = new FightGoal(FightGoalKind.Waves), Waves = waves };

    private static bool IsRobber(WorldMonster monster) => monster.Data.Clan is "goblins" or "bandits";

    /// <summary>Un ennemi qui n'existe que pour ce combat.</summary>
    private WorldMonster Extra(MonsterResource data, HexCoord cell, int levelBonus = 0)
    {
        UnitView view = UnitView.Create(data.Visual!, data.Id);
        AddChild(view);
        view.Visible = false;
        var extra = new WorldMonster { NetId = _nextNetId++, Data = data, View = view, Home = cell, Cell = cell, DisplayName = data.Name, LevelBonus = levelBonus };
        extra.Hp = extra.MaxHp;
        return extra;
    }

    /// <summary>
    /// Quelqu'un qui ne sait pas se battre, et que les bandits ne laisseront pas tranquille. Il encaisse autant que le
    /// héros : une salve d'embuscade ne doit pas décider avant notre premier tour.
    /// </summary>
    private Combatant WardFighter(PeddlerResource who, HexCoord start)
        => new(WardId, who.Name, who.Id, Team.Players, _progress.Level, System.Math.Max(24, MaxHeroHp), 1, start, System.Array.Empty<Simulation.Cards.CardDefinition>(), new SeededRandom(1), new AiProfile { IsHelpless = true });

    /// <summary>Le combat est fini : ceux qui ne sont jamais arrivés n'ont rien vu, et ceux qui n'existaient que pour lui s'en vont.</summary>
    private void ForgetWaves(CombatSession session, Dictionary<Combatant, WorldMonster> byCombatant)
    {
        foreach ((Combatant combatant, WorldMonster monster) in byCombatant.Where(p => !session.Combatants.Contains(p.Key)).ToList())
        {
            byCombatant.Remove(combatant);
            if (!_monsters.Contains(monster))
            {
                monster.View.QueueFree();
            }
        }
    }

    /// <summary>Ce que rapporte un but atteint, ou ce que coûte un but manqué, en une ligne.</summary>
    private string SettleGoal(CombatSession session)
    {
        if (session.Goal is not { } goal || session.Outcome is CombatOutcome.Defeat or CombatOutcome.Fled)
        {
            return string.Empty;
        }

        bool reached = session.GoalState == FightGoalState.Reached;
        Log.Info(LogCategory, $"But du combat ({goal.Kind}) : {session.GoalState}.");
        if (goal.Kind != FightGoalKind.Thief || !reached)
        {
            return goal.Kind switch
            {
                FightGoalKind.Thief => "Le voleur a filé avec la bourse.",
                FightGoalKind.Ritual when !reached => "Le rituel est allé au bout.",
                FightGoalKind.Ritual => "Rituel interrompu : ce qu'il appelait n'est pas venu.",
                FightGoalKind.Hold when session.Combatants.Any(c => c.Team == Team.Monsters && c.HasFled) => "Tu as tenu. Ils cherchent une proie plus facile.",
                FightGoalKind.Waves when session.WavesSeen > 1 => $"{session.WavesSeen} vagues repoussées.",
                _ => string.Empty,
            };
        }

        int purse = 15 + (6 * session.Combatants.First(c => c.Id == goal.Who).Level);
        _purse.Earn(purse);
        return $"La bourse volée : {Coins.Text(purse)}. Personne ne viendra la réclamer.";
    }
}
