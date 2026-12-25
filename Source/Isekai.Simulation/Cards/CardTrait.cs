using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Ce qu'un noyau de monstre laisse dans une carte (demande de l'auteur du 25/12/2026) : un trait de la bête, gravé pour
/// toujours. Un trait s'ajoute aux effets de la carte, il n'en remplace aucun.
/// </summary>
/// <param name="Id">Identifiant stable (sauvegardé avec la carte).</param>
/// <param name="Name">Son nom.</param>
/// <param name="Text">Ce qu'il fait, en une ligne.</param>
public sealed record CardTrait(string Id, string Name, string Text)
{
    /// <summary>Second coup : part des dégâts de la carte, portée une fois de plus (0 = aucun).</summary>
    public float Echo { get; init; }

    /// <summary>Chance de coup critique en plus, sur 100.</summary>
    public int CritBonus { get; init; }

    /// <summary>Effets ajoutés après ceux de la carte.</summary>
    public IReadOnlyList<ICardEffect> Extra { get; init; } = Array.Empty<ICardEffect>();

    /// <summary>On ne grave que ce qui frappe : un trait a besoin d'un coup pour s'accrocher.</summary>
    public static bool CanHold(CardDefinition card)
        => card.Kind == CardKind.Attack && card.Targeting == CardTargeting.Enemy && card.Effects.Any(e => e is DamageEffect);

    /// <summary>Les effets de la carte une fois gravée.</summary>
    public IReadOnlyList<ICardEffect> Engrave(IReadOnlyList<ICardEffect> effects)
    {
        var all = new List<ICardEffect>();
        bool echoed = Echo <= 0;
        foreach (ICardEffect effect in effects)
        {
            all.Add(effect);
            // Le second coup suit aussitôt le premier : une carte qui repousse frapperait sinon dans le vide.
            if (!echoed && effect is DamageEffect blow)
            {
                all.Add(blow with { Amount = Math.Max(1, (int)Math.Round(blow.Amount * Echo, MidpointRounding.AwayFromZero)), Hits = 1 });
                echoed = true;
            }
        }

        all.AddRange(Extra);
        return all;
    }
}
