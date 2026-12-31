using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Le combat vu comme une suite de gestes (§12) : ce qui permet de le suivre, à l'identique, sur l'écran d'un ami.
/// </summary>
/// <remarks>
/// Un seul ordinateur mène le combat : chaque geste qui y réussit est annoncé par <see cref="Acted"/>, et l'autre le refait
/// avec <see cref="Apply"/>. Même départ, même hasard, mêmes gestes : même combat. <see cref="Digest"/> le vérifie.
/// </remarks>
public sealed partial class CombatSession
{
    // Un geste peut en contenir un autre (une carte qui finit le tour) : seul le premier s'annonce.
    private bool _acting;

    /// <summary>Un geste vient de réussir.</summary>
    public event Action<CombatStep>? Acted;

    /// <summary>Refait un geste venu d'ailleurs, sans l'annoncer. <c>false</c> : il est impossible ici.</summary>
    public bool Apply(CombatStep step)
    {
        if (step is StartStep)
        {
            if (_currentIndex >= 0)
            {
                return false;
            }

            Begin();
            return true;
        }

        if (ById(step.Actor) is not { } actor)
        {
            return false;
        }

        bool outer = !_acting;
        _acting = true;
        try
        {
            return step switch
            {
                PlaceStep place => TryPlaceBeforeStart(actor, new HexCoord(place.Q, place.R)),
                MoveStep move => TryMove(actor, new HexCoord(move.Q, move.R)),
                CardStep card => CardOf(actor, card) is { } played && (card.Target is null || ById(card.Target) is not null) && TryPlayCard(actor, played, ById(card.Target), card.Press),
                FleeStep => TryFlee(actor),
                SwapStep => TrySwapWeapon(actor),
                ToppleStep topple => TryTopple(actor, new HexCoord(topple.Q, topple.R)),
                SpareStep => TrySpare(actor),
                EndTurnStep => EndTurn(actor),
                ComboStep combo => ResolveCombo(actor, combo.Outcome),
                DefenseStep defense => React(actor, defense.Outcome),
                OrderStep order => TryGiveOrder(actor, order.Order, ById(order.Target)),
                HandOverStep left => HandOver(actor, left.Profile),
                _ => false,
            };
        }
        finally
        {
            _acting = !outer;
            if (outer)
            {
                PassTurnOfTheFallen();
            }
        }
    }

    public Combatant? ById(int? id) => id is null ? null : _combatants.FirstOrDefault(c => c.Id == id);

    /// <summary>La carte que désigne ce geste, dans la main ou à portée de main (postures, ceinture).</summary>
    public static CardInstance? CardOf(Combatant actor, CardStep step)
        => (step.Belt ? actor.Cards.AtHand : actor.Cards.Hand).ElementAtOrDefault(step.Index);

    /// <summary>Le geste qui jouerait cette carte.</summary>
    public static CardStep StepOf(Combatant actor, CardInstance card, Combatant? target)
    {
        int inHand = IndexOf(actor.Cards.Hand, card);
        return new CardStep(actor.Id, inHand < 0, inHand < 0 ? IndexOf(actor.Cards.AtHand.ToList(), card) : inHand, target?.Id);
    }

    /// <summary>
    /// Le joueur de ce combattant est parti : le jeu finit le combat à sa place. S'il était le dernier héros debout, le
    /// combat s'arrête là.
    /// </summary>
    public bool HandOver(Combatant combatant, AiProfile profile)
    {
        if (combatant.Ai is not null || IsOver)
        {
            return false;
        }

        return Act(new HandOverStep(combatant.Id, profile), () =>
        {
            combatant.Ai = profile;
            combatant.PendingCombo = null;
            if (_currentIndex >= 0)
            {
                UpdateOutcome();
            }

            return true;
        });
    }

    /// <summary>
    /// Empreinte de l'état du combat : deux ordinateurs qui suivent le même combat ont la même. Calculée à la main, car
    /// celle de .NET change à chaque lancement.
    /// </summary>
    public int Digest()
    {
        uint hash = 2166136261;
        void Mix(int value) => hash = unchecked((hash ^ (uint)value) * 16777619);

        Mix(Round);
        Mix(_currentIndex);
        Mix((int)Outcome);
        Mix((int)GoalState + (RitualStep * 8) + (_nextWave * 64));
        Mix((MasterEnraged ? 1 : 0) + (_masterTurns * 2) + (Blow.Count * 64));
        foreach (Combatant c in _combatants)
        {
            Mix(c.Id);
            Mix(c.Hp);
            Mix(c.Block);
            Mix(c.DecisionPoints);
            Mix(c.StepsLeft);
            Mix(c.Mana ?? -1);
            Mix(c.Position.Q);
            Mix(c.Position.R);
            Mix((c.HasFled ? 1 : 0) + (c.IsFleeing ? 2 : 0) + (c.Prepared is null ? 0 : 4) + (_ended.Contains(c) ? 8 : 0) + (c.Ai is null ? 16 : 0) + (c.UsesReserve ? 32 : 0) + (c.HasMomentum ? 64 : 0) + (c.TookHeart ? 128 : 0) + (c.HasAttacked ? 256 : 0) + (c.IsPatient ? 512 : 0) + (c.TurnSteps * 1024));
            Mix((c.HasPlayed ? 1 : 0) + (c.HasPressed ? 2 : 0) + (c.HasParried ? 4 : 0) + (c.AttacksMade * 8) + (c.CarriedDecisionPoints * 256) + (c.OnGuard ? 65536 : 0) + (c.HasOpening ? 131072 : 0));
            Mix(c.LastChances * 8 + c.StatusWards);
            Mix(c.Cards.DrawPile.Count);
            foreach (CardInstance card in c.Cards.Playable)
            {
                foreach (char letter in card.Definition.Id)
                {
                    Mix(letter);
                }
            }
        }

        foreach ((HexCoord cell, GroundPatch patch) in Ground.Patches.OrderBy(p => p.Key.Q).ThenBy(p => p.Key.R))
        {
            Mix(cell.Q);
            Mix(cell.R);
            Mix(((int)patch.Kind * 100) + patch.RoundsLeft);
        }

        foreach (HexCoord cell in Ground.Toppled.OrderBy(c => c.Q).ThenBy(c => c.R))
        {
            Mix(cell.Q);
            Mix(cell.R);
        }

        foreach (HexCoord cell in _litter.Keys.OrderBy(c => c.Q).ThenBy(c => c.R))
        {
            Mix(cell.Q);
            Mix(cell.R);
        }

        return unchecked((int)hash);
    }

    private bool Act(CombatStep step, Func<bool> act)
    {
        if (_acting)
        {
            return act();
        }

        bool done;
        _acting = true;
        try
        {
            done = act();
        }
        finally
        {
            _acting = false;
        }

        if (done)
        {
            PassTurnOfTheFallen();
            Acted?.Invoke(step);
        }

        return done;
    }

    /// <summary>Tombé pendant son propre tour (le feu, une riposte) : la main passe, il ne peut plus la rendre lui-même.</summary>
    private void PassTurnOfTheFallen()
    {
        if (!IsPreview && !IsOver && _open.Count > 0 && _open.All(c => _ended.Contains(c) || !c.IsActive))
        {
            AdvanceTurn();
        }
    }

    private static int IndexOf(IReadOnlyList<CardInstance> cards, CardInstance card)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] == card)
            {
                return i;
            }
        }

        return -1;
    }
}
