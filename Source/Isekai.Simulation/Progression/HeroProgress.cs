using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Progression du héros : niveau et XP du personnage, collection de cartes disponibles, deck
/// emporté, et XP de chaque carte (notes de conception §6, §7.1, §7.2).
/// </summary>
/// <remarks>
/// <para>
/// Les cartes sont désignées par leur identifiant : cette classe ne connaît pas leurs règles.
/// L'affichage retrouve la carte complète dans les données.
/// </para>
/// <para>
/// Règles du deck : au plus <see cref="ProgressionRules.DeckSlots"/> cartes, chacune présente
/// dans la collection, en un seul exemplaire (§7.1, « à confirmer »). Le deck ne se modifie qu'en
/// lieu sûr : c'est l'appelant (le feu de camp) qui le garantit.
/// </para>
/// </remarks>
public sealed class HeroProgress
{
    private readonly List<string> _collection;
    private readonly List<string> _deck;
    private readonly Dictionary<string, CardProgress> _cards = new();
    private readonly SortedDictionary<string, List<string>> _decks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _discoveredCombos = new(StringComparer.Ordinal);
    private readonly List<string> _skills = new();

    public HeroProgress(ProgressionRules rules, int startingLevel, IEnumerable<string> collection, IEnumerable<string> deck)
    {
        Rules = rules;
        Level = Math.Max(1, startingLevel);
        Xp = Level > 1 ? rules.CharacterLevelThresholds[Math.Min(Level - 2, rules.CharacterLevelThresholds.Count - 1)] : 0;
        _collection = collection.Distinct().ToList();
        _deck = deck.Distinct().Where(_collection.Contains).Take(DeckSlots).ToList();
    }

    /// <summary>
    /// Reconstruit une progression sauvegardée. Le niveau du personnage et celui des cartes sont
    /// recalculés depuis l'XP, jamais en dessous du niveau sauvegardé.
    /// </summary>
    /// <param name="rules">Règles de progression actuelles.</param>
    /// <param name="save">Données sauvegardées.</param>
    public static HeroProgress FromSave(ProgressionRules rules, Saves.HeroSave save)
    {
        var progress = new HeroProgress(rules, 1, save.Collection, Array.Empty<string>());
        progress.Xp = Math.Max(0, save.Xp);
        progress.Level = Math.Max(Math.Max(1, save.Level), ProgressionRules.LevelFor(progress.Xp, rules.CharacterLevelThresholds));
        // Les niveaux se méritent plus lentement qu'avant (28/12/2026) : une ancienne partie garde le sien, au début de sa jauge.
        if (progress.Level > 1)
        {
            progress.Xp = Math.Max(progress.Xp, rules.CharacterLevelThresholds[Math.Min(progress.Level - 2, rules.CharacterLevelThresholds.Count - 1)]);
        }

        foreach (Saves.CardSave card in save.Cards.Where(c => progress._collection.Contains(c.Id)))
        {
            CardProgress state = progress.Card(card.Id);
            state.Xp = Math.Max(0, card.Xp);
            state.Uses = Math.Max(0, card.Uses);
            state.HighUses = Math.Max(0, card.HighUses);
            state.Trait = card.Trait;
            // Les cartes aussi montent plus lentement (29/12/2026) : un niveau déjà gagné reste gagné.
            int kept = Math.Min(card.Level, rules.CardLevelThresholds.Count + 1);
            state.Xp = kept > 1 ? Math.Max(state.Xp, rules.CardLevelThresholds[kept - 2]) : state.Xp;
            state.Level = ProgressionRules.LevelFor(state.Xp, rules.CardLevelThresholds);
        }

        progress._discoveredCombos.UnionWith(save.DiscoveredCombos);
        progress._skills.AddRange(save.Skills.Distinct());
        progress.Powers = HeroPowers.CountOf(save.Powers) <= HeroPowers.EarnedAt(progress.Level) ? save.Powers : HeroPower.None;

        foreach ((string key, List<string> deck) in save.Decks)
        {
            progress._decks[key] = deck.ToList();
        }

        // Deck invalide (cartes disparues des données, trop de cartes) : on garde ce qui est valable.
        if (!progress.TrySetDeck(save.Deck))
        {
            progress._deck.AddRange(save.Deck.Distinct().Where(progress._collection.Contains).Take(progress.DeckSlots));
        }

        return progress;
    }

    public ProgressionRules Rules { get; }

    public int Level { get; private set; }

    /// <summary>XP de personnage cumulée.</summary>
    public int Xp { get; private set; }

    /// <summary>XP cumulée à atteindre pour le niveau suivant (<c>null</c> au maximum).</summary>
    public int? NextLevelXp => ProgressionRules.NextThreshold(Level, Rules.CharacterLevelThresholds);

    /// <summary>Emplacements de deck actuels.</summary>
    public int DeckSlots => Rules.DeckSlots(Level);

    /// <summary>PV maximum gagnés grâce aux niveaux.</summary>
    public int BonusHp => Rules.BonusHp(Level);

    /// <summary>Dégâts gagnés grâce aux niveaux, en pour cent.</summary>
    public int Mastery => Rules.Mastery(Level);

    /// <summary>Toutes les cartes disponibles (arme portée, compétences, évolutions).</summary>
    public IReadOnlyList<string> Collection => _collection;

    /// <summary>Le deck emporté en exploration.</summary>
    public IReadOnlyList<string> Deck => _deck;

    /// <summary>Deck gardé pour chaque équipement (voir <see cref="Loadout.DeckKey"/>), hors celui qu'on tient.</summary>
    public IReadOnlyDictionary<string, List<string>> Decks => _decks;

    /// <summary>Note le deck actuel pour l'équipement qu'on quitte.</summary>
    public void KeepDeck(string key)
    {
        if (key.Length > 0 && _deck.Count > 0)
        {
            _decks[key] = _deck.ToList();
        }
    }

    /// <summary>Enchaînements cachés déjà réussis une fois (§7.11).</summary>
    public IReadOnlyCollection<string> DiscoveredCombos => _discoveredCombos;

    /// <summary>Note un enchaînement réussi ; vrai s'il est découvert à l'instant.</summary>
    public bool DiscoverCombo(string comboId) => _discoveredCombos.Add(comboId);

    /// <summary>Compétences apprises dans l'arbre (<see cref="SkillTree"/>), dans l'ordre. Les règles sont dans l'arbre.</summary>
    public IReadOnlyList<string> Skills => _skills;

    public void LearnSkill(string id)
    {
        if (!_skills.Contains(id))
        {
            _skills.Add(id);
        }
    }

    /// <summary>Les pouvoirs choisis (§6.2 bis).</summary>
    public HeroPower Powers { get; private set; }

    /// <summary>Les pouvoirs entre lesquels choisir maintenant (vide : rien à choisir).</summary>
    public IReadOnlyList<HeroPower> OfferedPowers => HeroPowers.Offered(Level, Powers);

    /// <summary>Prend l'un des pouvoirs proposés.</summary>
    public bool TakePower(HeroPower power)
    {
        if (!OfferedPowers.Contains(power))
        {
            return false;
        }

        Powers |= power;
        return true;
    }

    /// <summary>Tout reprendre : les compétences et les pouvoirs.</summary>
    public void ForgetSkills()
    {
        _skills.Clear();
        Powers = HeroPower.None;
    }

    /// <summary>Rend les points des compétences qui ne tiennent plus (l'arbre a changé entre deux versions).</summary>
    public void RepairSkills(SkillTree tree)
    {
        List<string> kept = tree.Repair(_skills, Level);
        _skills.Clear();
        _skills.AddRange(kept);
    }

    /// <summary>Niveau d'une carte de la collection (0 : carte non possédée), pour les déblocages.</summary>
    public int CardLevel(string cardId) => _collection.Contains(cardId) ? Card(cardId).Level : 0;

    /// <summary>Progression d'une carte (créée à la première demande).</summary>
    public CardProgress Card(string cardId)
    {
        if (!_cards.TryGetValue(cardId, out CardProgress? progress))
        {
            progress = new CardProgress(cardId);
            _cards[cardId] = progress;
        }

        return progress;
    }

    /// <summary>
    /// Ajoute une carte à la collection (carte de compétence obtenue, §7.1). Elle n'entre pas
    /// dans le deck : on la place au feu de camp.
    /// </summary>
    /// <returns>Faux si la carte était déjà possédée.</returns>
    public bool TryAddToCollection(string cardId)
    {
        if (string.IsNullOrEmpty(cardId) || _collection.Contains(cardId))
        {
            return false;
        }

        _collection.Add(cardId);
        return true;
    }

    /// <summary>Remplace le deck. Refusé s'il est trop grand, vide, ou contient une carte hors collection ou en double.</summary>
    public bool TrySetDeck(IReadOnlyCollection<string> deck)
    {
        if (deck.Count == 0 || deck.Count > DeckSlots || deck.Distinct().Count() != deck.Count || deck.Any(id => !_collection.Contains(id)))
        {
            return false;
        }

        _deck.Clear();
        _deck.AddRange(deck);
        return true;
    }

    /// <summary>Ajoute ou retire une carte du deck. Renvoie <c>false</c> si c'est impossible.</summary>
    public bool ToggleInDeck(string cardId)
    {
        var deck = _deck.ToList();
        if (!deck.Remove(cardId))
        {
            deck.Add(cardId);
        }

        return TrySetDeck(deck);
    }

    /// <summary>
    /// Fait évoluer une carte vers une de ses branches : l'évolution remplace la carte d'origine
    /// dans la collection et dans le deck, et repart du niveau 1 (§7.2 ; « remplace ou reste »
    /// est encore une question ouverte, §7.7).
    /// </summary>
    /// <param name="cardId">Carte d'origine, présente dans la collection.</param>
    /// <param name="evolutionId">Carte obtenue.</param>
    /// <param name="requiredLevel">Niveau que la carte d'origine doit avoir atteint.</param>
    /// <param name="requiredHighUses">Branche conditionnelle (§7.2) : utilisations depuis une hauteur exigées.</param>
    public bool TryEvolve(string cardId, string evolutionId, int requiredLevel, int requiredHighUses = 0)
    {
        int index = _collection.IndexOf(cardId);
        if (index < 0 || requiredLevel <= 0 || Card(cardId).Level < requiredLevel || Card(cardId).HighUses < requiredHighUses || _collection.Contains(evolutionId))
        {
            return false;
        }

        _collection[index] = evolutionId;
        // La gravure est dans la carte : elle la suit quand la carte change.
        Card(evolutionId).Trait = Card(cardId).Trait;
        foreach (List<string> deck in _decks.Values.Where(d => d.Contains(cardId)))
        {
            deck[deck.IndexOf(cardId)] = evolutionId;
        }

        int deckIndex = _deck.IndexOf(cardId);
        if (deckIndex >= 0)
        {
            _deck[deckIndex] = evolutionId;
        }

        return true;
    }

    /// <summary>Grave un trait dans une carte possédée. Refusé si elle en porte déjà un.</summary>
    public bool TryEngrave(string cardId, string trait)
    {
        if (!_collection.Contains(cardId) || Card(cardId).Trait is not null)
        {
            return false;
        }

        Card(cardId).Trait = trait;
        return true;
    }

    /// <summary>Applique les gains d'un combat et décrit ce qui a progressé.</summary>
    public ProgressReport Apply(CombatRewards rewards)
    {
        var cardLevelUps = new List<(string CardId, int Level)>();
        foreach ((string cardId, CardReward reward) in rewards.Cards)
        {
            CardProgress card = Card(cardId);
            int before = card.Level;
            card.Xp += reward.Xp;
            card.Uses += reward.Uses;
            card.HighUses += reward.HighUses;
            card.Level = ProgressionRules.LevelFor(card.Xp, Rules.CardLevelThresholds);
            if (card.Level > before)
            {
                cardLevelUps.Add((cardId, card.Level));
            }
        }

        int levelBefore = Level;
        int slotsBefore = DeckSlots;
        Xp += rewards.CharacterXp;
        Level = Math.Max(Level, ProgressionRules.LevelFor(Xp, Rules.CharacterLevelThresholds));

        return new ProgressReport(rewards.CharacterXp, Level - levelBefore, DeckSlots - slotsBefore, cardLevelUps)
        {
            HpGained = Rules.BonusHp(Level) - Rules.BonusHp(levelBefore),
            MasteryGained = Rules.Mastery(Level) - Rules.Mastery(levelBefore),
        };
    }
}

/// <summary>Ce qui a progressé après un combat (pour les avis du « système »).</summary>
public sealed record ProgressReport(int CharacterXpGained, int LevelsGained, int DeckSlotsGained, IReadOnlyList<(string CardId, int Level)> CardLevelUps)
{
    /// <summary>PV maximum gagnés avec les niveaux.</summary>
    public int HpGained { get; init; }

    /// <summary>Dégâts gagnés avec les niveaux, en pour cent.</summary>
    public int MasteryGained { get; init; }
}
