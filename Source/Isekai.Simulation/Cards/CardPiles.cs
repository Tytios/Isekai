using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Les cartes d'un combattant pendant un combat : pioche, main, défausse et cartes retirées.
/// </summary>
/// <remarks>
/// Règles de pioche (notes de conception §7.1) :
/// les cartes non jouées restent en main ; la main est complétée jusqu'à sa taille au début du
/// tour ; pioche vide → la défausse est remélangée ; main pleine (statuts compris) → rien.
/// </remarks>
public sealed class CardPiles
{
    private readonly List<CardInstance> _drawPile = new();
    private readonly List<CardInstance> _hand = new();
    private readonly List<CardInstance> _discard = new();
    private readonly List<CardInstance> _exhausted = new();
    private readonly List<CardInstance> _belt = new();
    private readonly List<CardInstance> _stances = new();
    private readonly HashSet<CardInstance> _taken = new();

    /// <summary>Prépare les piles : tout le deck, mélangé, dans la pioche ; les postures, elles, ne se piochent pas.</summary>
    public CardPiles(IEnumerable<CardDefinition> deck, IRandom random)
    {
        foreach (CardDefinition definition in deck)
        {
            (definition.IsStance ? _stances : _drawPile).Add(new CardInstance(definition));
        }

        random.Shuffle(_drawPile);
    }

    /// <summary>Copie des piles pour un aperçu (§7.10) : mêmes exemplaires de cartes, listes indépendantes.</summary>
    internal CardPiles(CardPiles source)
    {
        _drawPile.AddRange(source._drawPile);
        _hand.AddRange(source._hand);
        _discard.AddRange(source._discard);
        _exhausted.AddRange(source._exhausted);
        _belt.AddRange(source._belt);
        _stances.AddRange(source._stances);
        _taken.UnionWith(source._taken);
    }

    public IReadOnlyList<CardInstance> DrawPile => _drawPile;

    public IReadOnlyList<CardInstance> Hand => _hand;

    public IReadOnlyList<CardInstance> Discard => _discard;

    public IReadOnlyList<CardInstance> Exhausted => _exhausted;

    /// <summary>Consommables à la ceinture : toujours accessibles, hors de la limite de la main, une fois chacun.</summary>
    public IReadOnlyList<CardInstance> Belt => _belt;

    /// <summary>
    /// Les postures de l'arme, garde et coup préparé (choix de l'auteur, 31/12/2026) : jamais piochées, toujours à portée,
    /// chacune une fois par tour. Ce qu'il en reste ce tour-ci : <see cref="ReadyStances"/>.
    /// </summary>
    public IReadOnlyList<CardInstance> Stances => _stances;

    /// <summary>Les postures qu'on n'a pas encore prises ce tour.</summary>
    public IEnumerable<CardInstance> ReadyStances => _stances.Where(c => !_taken.Contains(c));

    /// <summary>Hors de la main, mais toujours à portée : les postures, puis la ceinture (l'ordre sert à désigner une carte à distance).</summary>
    public IEnumerable<CardInstance> AtHand => _stances.Concat(_belt);

    /// <summary>Tout ce qui se joue maintenant : la main, les postures encore libres, la ceinture.</summary>
    public IEnumerable<CardInstance> Playable => _hand.Concat(ReadyStances).Concat(_belt);

    /// <summary>La carte peut-elle être jouée d'ici (main, posture ou ceinture) ?</summary>
    public bool Holds(CardInstance card) => _hand.Contains(card) || _belt.Contains(card) || (_stances.Contains(card) && !_taken.Contains(card));

    /// <summary>Accroche des consommables pour ce combat.</summary>
    public void SetBelt(IEnumerable<CardDefinition> cards)
    {
        _belt.Clear();
        foreach (CardDefinition card in cards)
        {
            _belt.Add(new CardInstance(card));
        }
    }

    /// <summary>Une chose ramassée sur place : jouable une fois, comme un objet de la ceinture.</summary>
    public void AddToBelt(CardInstance card) => _belt.Add(card);

    /// <summary>Elle lui échappe : ni jouée, ni épuisée, elle est à qui la ramassera.</summary>
    public void DropFromBelt(CardInstance card) => _belt.Remove(card);

    /// <summary>
    /// Change d'arme : ses cartes prennent la place des nôtres, pile par pile. Les cartes de statut nous restent (on
    /// n'essuie pas un crachat en changeant d'arme), la ceinture et les cartes épuisées aussi.
    /// </summary>
    internal void ExchangeWith(CardPiles other)
    {
        foreach ((List<CardInstance> mine, List<CardInstance> theirs) in new[] { (_hand, other._hand), (_drawPile, other._drawPile), (_discard, other._discard) })
        {
            List<CardInstance> stowed = mine.Where(c => c.Definition.Kind != CardKind.Status).ToList();
            mine.RemoveAll(c => c.Definition.Kind != CardKind.Status);
            mine.AddRange(theirs);
            theirs.Clear();
            theirs.AddRange(stowed);
        }

        // Une arme emporte ses postures, et l'on se souvient de celles déjà prises ce tour.
        List<CardInstance> stances = _stances.ToList();
        _stances.Clear();
        _stances.AddRange(other._stances);
        other._stances.Clear();
        other._stances.AddRange(stances);
        List<CardInstance> taken = _taken.ToList();
        _taken.Clear();
        _taken.UnionWith(other._taken);
        other._taken.Clear();
        other._taken.UnionWith(taken);
    }

    /// <summary>Retire du combat des cartes de statut, la main d'abord ; renvoie combien.</summary>
    public int RemoveStatus(int count)
    {
        int removed = 0;
        foreach (List<CardInstance> pile in new[] { _hand, _drawPile, _discard })
        {
            for (int i = pile.Count - 1; i >= 0 && removed < count; i--)
            {
                if (pile[i].Definition.Kind == CardKind.Status)
                {
                    _exhausted.Add(pile[i]);
                    pile.RemoveAt(i);
                    removed++;
                }
            }
        }

        return removed;
    }

    /// <summary>Début de tour : les postures se reprennent, et la main se complète jusqu'à <paramref name="handSize"/> cartes, si possible.</summary>
    public void RefillHand(int handSize, IRandom random)
    {
        _taken.Clear();
        while (_hand.Count < handSize)
        {
            if (_drawPile.Count == 0)
            {
                if (_discard.Count == 0)
                {
                    return;
                }

                _drawPile.AddRange(_discard);
                _discard.Clear();
                random.Shuffle(_drawPile);
            }

            CardInstance card = _drawPile[^1];
            _drawPile.RemoveAt(_drawPile.Count - 1);
            _hand.Add(card);
        }
    }

    /// <summary>Retire de la main une carte jouée : vers la défausse, ou hors du combat.</summary>
    public bool RemovePlayed(CardInstance card)
    {
        if (_belt.Remove(card))
        {
            _exhausted.Add(card);
            return true;
        }

        if (_stances.Contains(card))
        {
            return _taken.Add(card);
        }

        if (!_hand.Remove(card))
        {
            return false;
        }

        (card.Definition.ExhaustOnPlay ? _exhausted : _discard).Add(card);
        return true;
    }

    /// <summary>Reprend en main la dernière carte défaussée qui convient.</summary>
    public bool TakeBack(System.Func<CardDefinition, bool> wanted)
    {
        int index = _discard.FindLastIndex(c => wanted(c.Definition));
        if (index < 0)
        {
            return false;
        }

        _hand.Add(_discard[index]);
        _discard.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Ajoute une carte imposée (statut). Si la main est déjà pleine, elle va à la défausse
    /// et reviendra plus tard par la pioche.
    /// </summary>
    public PileDestination Add(CardInstance card, PileDestination destination, int handSize, IRandom random)
    {
        if (destination == PileDestination.Hand && _hand.Count >= handSize)
        {
            destination = PileDestination.Discard;
        }

        switch (destination)
        {
            case PileDestination.Hand:
                _hand.Add(card);
                break;
            case PileDestination.DrawPile:
                // Insérée à une position au hasard : on ne sait pas quand elle sortira.
                _drawPile.Insert(random.Next(0, _drawPile.Count + 1), card);
                break;
            default:
                _discard.Add(card);
                break;
        }

        return destination;
    }

    /// <summary>Vrai si une carte de cette définition est actuellement en main.</summary>
    public bool HandContains(string cardId) => _hand.Exists(c => c.Definition.Id == cardId);
}
