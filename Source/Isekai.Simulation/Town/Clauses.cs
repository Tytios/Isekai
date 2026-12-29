using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Town;

/// <summary>Ce que demande une clause : une façon de se battre, jamais un travail de plus.</summary>
public enum ClauseKind
{
    /// <summary>Aucun coup reçu.</summary>
    Untouched,

    /// <summary>Fini en tant de tours.</summary>
    Swift,

    /// <summary>Avec une arme abîmée.</summary>
    WornWeapon,

    /// <summary>En se servant de ce qui traîne par terre.</summary>
    Litter,

    /// <summary>Sans jamais parer.</summary>
    NoBlock,

    /// <summary>Sans potion ni bandage.</summary>
    NoItem,

    /// <summary>De nuit.</summary>
    Night,

    /// <summary>En coinçant la bête contre quelque chose.</summary>
    Pincer,

    /// <summary>Sans chapeau.</summary>
    BareHead,

    /// <summary>Une seule sorte d'attaque, du début à la fin.</summary>
    OneTrick,
}

/// <summary>Une clause que l'auteur d'une annonce ajoute au bas du papier : facultative, et mieux payée.</summary>
/// <param name="Id">Identifiant.</param>
/// <param name="Kind">Ce qu'elle demande.</param>
/// <param name="Amount">Nombre de tours, pour qui en compte.</param>
/// <param name="Share">Part de la prime en plus (0,5 : moitié en plus).</param>
public sealed record ClauseDefinition(string Id, ClauseKind Kind, int Amount, float Share)
{
    public bool Holds(FightFacts facts) => Kind switch
    {
        ClauseKind.Untouched => facts.HitsTaken == 0,
        ClauseKind.Swift => facts.Rounds <= Amount,
        ClauseKind.WornWeapon => facts.WornWeapon,
        ClauseKind.Litter => facts.LitterUsed > 0,
        ClauseKind.NoBlock => facts.Blocks == 0,
        ClauseKind.NoItem => facts.ItemsUsed == 0,
        ClauseKind.Night => facts.Night,
        ClauseKind.Pincer => facts.Pincers > 0,
        ClauseKind.BareHead => facts.BareHead,
        ClauseKind.OneTrick => facts.Attacks.Count == 1,
        _ => false,
    };

    /// <summary>Ce qu'elle ajoute à cette prime ; jamais rien.</summary>
    public int BonusOn(int gold) => Math.Max(1, (int)MathF.Round(gold * Share));
}

/// <summary>Comment le héros s'est battu, de quoi juger une clause.</summary>
public sealed class FightFacts
{
    /// <summary>Identifiant d'objet des choses ramassées sur le terrain : elles ne sortent pas du sac.</summary>
    public const string LitterItem = "find";

    private readonly HashSet<string> _attacks = new(StringComparer.Ordinal);

    public int Rounds { get; set; } = 1;

    public int HitsTaken { get; set; }

    public int Blocks { get; set; }

    public int ItemsUsed { get; set; }

    public int LitterUsed { get; set; }

    public int Pincers { get; set; }

    public bool WornWeapon { get; init; }

    public bool Night { get; init; }

    public bool BareHead { get; init; }

    /// <summary>Les attaques différentes qu'il a jouées, sans compter ce qu'il a ramassé.</summary>
    public IReadOnlyCollection<string> Attacks => _attacks;

    /// <summary>Suit un combat, du début à la fin.</summary>
    public FightFacts Follow(CombatSession fight, Combatant hero)
    {
        fight.Events.Subscribe<DamageDealtEvent>(e => HitsTaken += e.Target == hero && e.Damage > 0 ? 1 : 0);
        fight.Events.Subscribe<PincerEvent>(e => Pincers += e.Source == hero ? 1 : 0);
        fight.Events.Subscribe<CardPlayedEvent>(e =>
        {
            Rounds = fight.Round;
            if (e.Source != hero)
            {
                return;
            }

            Blocks += e.Card.Effects.Any(x => x is BlockEffect) ? 1 : 0;
            LitterUsed += e.Card.ItemId == LitterItem ? 1 : 0;
            ItemsUsed += e.Card.ItemId is { } item && item != LitterItem ? 1 : 0;
            if (e.Card.Kind == CardKind.Attack && e.Card.ItemId is null)
            {
                _attacks.Add(e.Card.Id);
            }
        });
        return this;
    }
}

/// <summary>Une clause qu'on a acceptée avec son papier.</summary>
public sealed record ClauseSave(string Clause, bool Kept);

/// <summary>
/// Les clauses du tableau (§10.5 ter) : la moitié des chasses en portent une, tirée du nom de l'annonce et du jour où elle a
/// été épinglée. On la tient en un seul combat, quand on veut ; la rater ne coûte rien.
/// </summary>
public sealed class ClauseBook
{
    private readonly Dictionary<string, ClauseSave> _taken;

    public ClauseBook(IReadOnlyDictionary<string, ClauseSave>? save = null) => _taken = new(save ?? new Dictionary<string, ClauseSave>(), StringComparer.Ordinal);

    /// <summary>La clause au bas de cette annonce, ce jour-là (<c>null</c> : aucune).</summary>
    public static ClauseDefinition? Offer(QuestDefinition quest, int day, IReadOnlyList<ClauseDefinition> clauses)
    {
        if (quest.Kind != QuestKind.Hunt || quest.Urgent || quest.Once || clauses.Count == 0)
        {
            return null;
        }

        uint roll = 2166136261;
        foreach (char c in $"{quest.Id}|{day}")
        {
            roll = (roll ^ c) * 16777619;
        }

        roll ^= roll >> 15;
        return roll % 2 == 0 ? clauses[(int)(roll / 2 % (uint)clauses.Count)] : null;
    }

    /// <summary>Emporte la clause avec le papier.</summary>
    public void Take(string questId, ClauseDefinition clause) => _taken[questId] = new ClauseSave(clause.Id, false);

    public ClauseSave? Of(string questId) => _taken.GetValueOrDefault(questId);

    /// <summary>Un combat contre la bonne bête vient de finir.</summary>
    /// <returns>Vrai si la clause vient d'être tenue.</returns>
    public bool Judge(string questId, ClauseDefinition clause, FightFacts facts)
    {
        if (Of(questId) is not { Kept: false } taken || taken.Clause != clause.Id || !clause.Holds(facts))
        {
            return false;
        }

        _taken[questId] = taken with { Kept = true };
        return true;
    }

    /// <summary>Papier rendu ou abandonné.</summary>
    public void Forget(string questId) => _taken.Remove(questId);

    public Dictionary<string, ClauseSave> Capture() => _taken.OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => t.Value);
}
