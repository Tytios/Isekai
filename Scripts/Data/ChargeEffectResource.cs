using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>
/// Effet « Charge » : fonce en ligne droite vers la cible et frappe au contact, plus fort avec
/// l'élan (gros monstres, §9). Description : <c>{dmg}</c> (dégâts sans élan).
/// </summary>
[GlobalClass]
public partial class ChargeEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 4;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    /// <summary>Dégâts en plus par case parcourue.</summary>
    [Export(PropertyHint.Range, "0,5")]
    public int BonusPerCell { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new ChargeEffect(Scaled(Amount, AmountPerLevel, level), BonusPerCell);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["dmg"] = Scaled(Amount, AmountPerLevel, level);
}
