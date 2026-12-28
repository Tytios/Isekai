using System.Linq;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Un trait que le maître dépeceur de la capitale sait graver dans une carte, et les bêtes dont le noyau le porte.</summary>
[GlobalClass]
public partial class CardTraitResource : Resource
{
    private CardTrait? _trait;

    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Ce qu'il fait, en une ligne courte : elle s'écrit au bas de la carte.</summary>
    [Export]
    public string Text { get; set; } = string.Empty;

    /// <summary>Espèces dont le noyau porte ce trait.</summary>
    [Export]
    public Godot.Collections.Array<string> Species { get; set; } = new();

    /// <summary>Second coup : part des dégâts de la carte (0 = aucun).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float Echo { get; set; }

    [Export(PropertyHint.Range, "0,50")]
    public int CritBonus { get; set; }

    /// <summary>Effets ajoutés à la carte.</summary>
    [Export]
    public Godot.Collections.Array<CardEffectResource> Effects { get; set; } = new();

    public CardTrait ToTrait() => _trait ??= new CardTrait(Id, Name, Text) { Echo = Echo, CritBonus = CritBonus, Extra = Effects.Select(e => e.ToEffect(1)).ToArray() };
}
