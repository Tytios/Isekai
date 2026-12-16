using System.Collections.Generic;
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

    /// <summary>Prépare les piles : tout le deck, mélangé, dans la pioche.</summary>
    public CardPiles(IEnumerable<CardDefinition> deck, IRandom random)
    {
        foreach (CardDefinition definition in deck)
        {
            _drawPile.Add(new CardInstance(definition));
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
    }

    public IReadOnlyList<CardInstance> DrawPile => _drawPile;

    public IReadOnlyList<CardInstance> Hand => _hand;

    public IReadOnlyList<CardInstance> Discard => _discard;

    public IReadOnlyList<CardInstance> Exhausted => _exhausted;

    /// <summary>Complète la main jusqu'à <paramref name="handSize"/> cartes, si possible.</summary>
    public void RefillHand(int handSize, IRandom random)
    {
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
        if (!_hand.Remove(card))
        {
            return false;
        }

        (card.Definition.ExhaustOnPlay ? _exhausted : _discard).Add(card);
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
