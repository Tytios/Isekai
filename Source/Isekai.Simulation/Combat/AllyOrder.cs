namespace Isekai.Simulation.Combat;

/// <summary>Consigne donnée aux alliés. Ils la suivent à leur façon : ils ne sont pas pilotés.</summary>
public enum AllyOrderKind
{
    /// <summary>« Protège-moi » : rester près du héros, frapper ce qui l'approche, s'interposer une fois par tour.</summary>
    Protect,

    /// <summary>« Concentre-toi sur lui » : la même cible pour tous.</summary>
    Focus,

    /// <summary>« Recule » : s'écarter des ennemis, sans quitter le combat.</summary>
    FallBack,
}

/// <summary>Consigne en cours.</summary>
/// <param name="Kind">La consigne.</param>
/// <param name="Leader">Celui qui l'a donnée.</param>
/// <param name="Target">Ennemi désigné (<see cref="AllyOrderKind.Focus"/> seulement).</param>
public sealed record AllyOrder(AllyOrderKind Kind, Combatant Leader, Combatant? Target = null);
