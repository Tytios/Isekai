using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>
/// Classe parente des effets de carte éditables dans Godot. Chaque sous-classe se convertit
/// en effet de la simulation (<see cref="ICardEffect"/>), au niveau de la carte (§7.2).
/// </summary>
[GlobalClass]
public abstract partial class CardEffectResource : Resource
{
    /// <summary>L'effet pour une carte de niveau <paramref name="level"/> (1 = de base).</summary>
    public abstract ICardEffect ToEffect(int level);

    /// <summary>
    /// Valeurs à insérer dans la description de la carte : <c>{dmg}</c>, <c>{block}</c>…
    /// Ainsi le texte suit le niveau de la carte sans être réécrit.
    /// </summary>
    public virtual void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
    }

    /// <summary>Valeur de base augmentée de <paramref name="perLevel"/> à chaque niveau gagné.</summary>
    protected static int Scaled(int amount, int perLevel, int level) => amount + perLevel * (level - 1);
}
