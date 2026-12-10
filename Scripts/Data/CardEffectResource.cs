using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>
/// Classe parente des effets de carte éditables dans Godot. Chaque sous-classe se convertit
/// en effet de la simulation (<see cref="ICardEffect"/>).
/// </summary>
[GlobalClass]
public abstract partial class CardEffectResource : Resource
{
    public abstract ICardEffect ToEffect();
}
