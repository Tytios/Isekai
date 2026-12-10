using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Imposer un statut » : ajoute une carte de statut chez la cible.</summary>
[GlobalClass]
public partial class AddStatusCardEffectResource : CardEffectResource
{
    /// <summary>La carte de statut imposée (une ressource de carte de type Status).</summary>
    [Export]
    public CardResource? StatusCard { get; set; }

    [Export]
    public PileDestination Destination { get; set; } = PileDestination.Hand;

    [Export(PropertyHint.Range, "1,5")]
    public int Count { get; set; } = 1;

    public override ICardEffect ToEffect(int level)
    {
        CardResource card = StatusCard ?? throw new System.InvalidOperationException($"{ResourcePath} : carte de statut manquante.");
        return new AddStatusCardEffect(card.ToDefinition(), Destination, Count);
    }
}
