namespace Isekai.Simulation.Cards;

/// <summary>
/// Un exemplaire précis d'une carte pendant un combat. Deux Crachats en main sont deux
/// instances distinctes de la même <see cref="CardDefinition"/>.
/// </summary>
public sealed class CardInstance
{
    private static int _nextId;

    public CardInstance(CardDefinition definition)
    {
        Definition = definition;
        // Identifiant unique pour que l'interface désigne sans ambiguïté la carte cliquée.
        InstanceId = System.Threading.Interlocked.Increment(ref _nextId);
    }

    public int InstanceId { get; }

    public CardDefinition Definition { get; }

    public override string ToString() => $"{Definition.Name}#{InstanceId}";
}
