using System;
using System.Collections.Generic;

namespace Issekai.Simulation.Common;

/// <summary>
/// Bus d'événements typés : permet à des systèmes de communiquer sans se connaître.
/// </summary>
/// <remarks>
/// Un événement est un simple type (de préférence un <c>readonly record struct</c>), par exemple
/// <c>public readonly record struct CardPlayed(int CombatantId, string CardId);</c>.
/// Les abonnés reçoivent un objet <see cref="IDisposable"/> : le libérer suffit à se désabonner,
/// ce qui évite les abonnements oubliés quand un nœud quitte la scène.
///
/// Le bus n'est pas thread-safe : il est fait pour être utilisé depuis le thread principal,
/// comme le reste de la logique de jeu.
/// </remarks>
public sealed class EventBus
{
    // Une liste de gestionnaires par type d'événement. Stockés en Delegate pour cohabiter
    // dans un même dictionnaire ; ils sont re-typés au moment de la publication.
    private readonly Dictionary<Type, List<Delegate>> _handlers = new();

    /// <summary>Abonne <paramref name="handler"/> aux événements de type <typeparamref name="TEvent"/>.</summary>
    /// <returns>Un jeton à libérer pour se désabonner.</returns>
    public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        if (!_handlers.TryGetValue(typeof(TEvent), out List<Delegate>? list))
        {
            list = new List<Delegate>();
            _handlers[typeof(TEvent)] = list;
        }

        list.Add(handler);
        return new Subscription(() => list.Remove(handler));
    }

    /// <summary>Envoie <paramref name="evt"/> à tous les abonnés de son type.</summary>
    public void Publish<TEvent>(TEvent evt)
    {
        if (!_handlers.TryGetValue(typeof(TEvent), out List<Delegate>? list) || list.Count == 0)
        {
            return;
        }

        // Copie de la liste : un gestionnaire peut se désabonner (ou abonner quelqu'un)
        // pendant la publication sans casser l'itération.
        Delegate[] snapshot = list.ToArray();
        foreach (Delegate handler in snapshot)
        {
            ((Action<TEvent>)handler).Invoke(evt);
        }
    }

    /// <summary>Retire tous les abonnements (utile à l'arrêt du jeu ou entre deux tests).</summary>
    public void Clear() => _handlers.Clear();

    /// <summary>Jeton de désabonnement. Libérer plusieurs fois est sans effet.</summary>
    private sealed class Subscription : IDisposable
    {
        private Action? _unsubscribe;

        public Subscription(Action unsubscribe) => _unsubscribe = unsubscribe;

        public void Dispose()
        {
            _unsubscribe?.Invoke();
            _unsubscribe = null;
        }
    }
}
