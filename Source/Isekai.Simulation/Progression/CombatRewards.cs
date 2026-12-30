using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Progression;

/// <summary>XP gagnée par une carte pendant un combat.</summary>
/// <param name="Xp">XP gagnée.</param>
/// <param name="Uses">Utilisations.</param>
/// <param name="HighUses">Utilisations depuis une hauteur.</param>
public sealed record CardReward(int Xp, int Uses, int HighUses = 0);

/// <summary>
/// Gains d'un combat pour un personnage : XP de chaque carte utilisée et XP de personnage
/// (notes de conception §7.2).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>chaque utilisation d'une carte rapporte de l'XP à cette carte (les statuts, non) ;</item>
/// <item>le coup de grâce rapporte un bonus à la carte qui l'a porté ;</item>
/// <item>tout est multiplié selon l'écart de niveau avec l'adversaire : un monstre bien plus
/// faible ne rapporte presque rien, un plus fort rapporte davantage ;</item>
/// <item>l'XP de personnage vient des monstres vaincus.</item>
/// </list>
/// Seules les cartes emportées progressent : choisir son deck, c'est choisir sa spécialisation.
/// </remarks>
public sealed record CombatRewards(int CharacterXp, IReadOnlyDictionary<string, CardReward> Cards)
{
    /// <summary>Calcule les gains de <paramref name="hero"/> à partir du journal du combat.</summary>
    /// <param name="combat">Le combat terminé.</param>
    /// <param name="hero">Celui dont on compte les gains.</param>
    /// <param name="rules">Règles de progression.</param>
    /// <param name="sharers">
    /// Combattants de son camp, lui compris : l'XP des monstres se divise entre eux (demande de l'auteur du 25/12/2026,
    /// pour qu'on ne vive pas du travail des autres). Celle des cartes reste à qui les joue.
    /// </param>
    public static CombatRewards Compute(CombatSession combat, Combatant hero, ProgressionRules rules, int sharers = 1)
    {
        int strongestEnemy = combat.Combatants.Where(c => c.Team != hero.Team).Select(c => c.Level).DefaultIfEmpty(hero.Level).Max();
        var cards = new Dictionary<string, (float Xp, int Uses, int HighUses)>();

        foreach (CardUse use in combat.CardUses.Where(u => u.Source == hero && u.Card.Kind != CardKind.Status && u.Card.ItemId is null))
        {
            float multiplier = rules.XpMultiplier(hero.Level, use.Target?.Level ?? strongestEnemy);
            float xp = rules.CardXpPerUse * multiplier + (use.Killed ? rules.FinishingBlowXp * multiplier : 0f);
            (float total, int uses, int high) = cards.GetValueOrDefault(use.Card.Id);
            cards[use.Card.Id] = (total + xp, uses + 1, high + (use.FromAbove ? 1 : 0));
        }

        float Worth(Combatant m) => m.Level * rules.CharacterXpPerMonsterLevel * rules.XpMultiplier(hero.Level, m.Level);
        float characterXp = combat.Combatants
            .Where(c => c.Team != hero.Team && !c.IsAlive && !c.FellToOthers)
            .Sum(Worth) / Math.Max(1, sharers);
        characterXp += GoalXp(combat, hero, Worth) / Math.Max(1, sharers);

        // Arrondi au plus proche, mais au moins 1 XP pour une carte utilisée : l'effort compte.
        return new CombatRewards(
            (int)MathF.Round(characterXp),
            cards.ToDictionary(kv => kv.Key, kv => new CardReward(Math.Max(1, (int)MathF.Round(kv.Value.Xp)), kv.Value.Uses, kv.Value.HighUses)));
    }

    /// <summary>
    /// Un but atteint vaut la moitié du plus fort des ennemis ; tenir bon, la moitié de tous ceux qui sont repartis. Les
    /// vagues n'ajoutent rien : chaque ennemi de plus est déjà payé.
    /// </summary>
    private static float GoalXp(CombatSession combat, Combatant hero, Func<Combatant, float> worth)
    {
        if (combat.GoalState != FightGoalState.Reached || combat.Goal is not { Kind: not FightGoalKind.Waves } goal)
        {
            return 0f;
        }

        IEnumerable<Combatant> foes = combat.Combatants.Where(c => c.Team != hero.Team);
        return (goal.Kind == FightGoalKind.Hold ? foes.Where(c => c.IsAlive && c.HasFled).Sum(worth) : foes.Select(worth).DefaultIfEmpty(0f).Max()) / 2f;
    }
}
