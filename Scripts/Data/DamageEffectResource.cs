using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Dégâts » : retire des PV à la cible. Description : <c>{dmg}</c>.</summary>
[GlobalClass]
public partial class DamageEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 4;

    /// <summary>Dégâts en plus à chaque niveau de carte.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    /// <summary>Traverse la parade (ex. Estoc perforant).</summary>
    [Export]
    public bool IgnoresBlock { get; set; }

    /// <summary>Nombre de coups d'affilée (rafale de dague).</summary>
    [Export(PropertyHint.Range, "1,6")]
    public int Hits { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new DamageEffect(Scaled(Amount, AmountPerLevel, level), IgnoresBlock, Hits);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["dmg"] = Scaled(Amount, AmountPerLevel, level);
}
