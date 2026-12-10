using System;
using System.Collections.Generic;

namespace Issekai.Simulation.Common;

/// <summary>
/// Machine à états générique, identifiée par une énumération.
/// </summary>
/// <typeparam name="TStateId">Énumération qui nomme les états (ex. <c>GameStateId</c>).</typeparam>
/// <remarks>
/// Utilisée pour l'état global du jeu (menu, exploration, combat…), les phases d'un tour de combat
/// et, plus tard, les comportements simples. On enregistre chaque état une fois avec
/// <see cref="Register"/>, puis on change d'état avec <see cref="ChangeState"/>.
///
/// Un changement d'état demandé PENDANT un Enter/Exit (ex. un état qui redirige immédiatement
/// vers un autre) est mis en file et appliqué juste après, pour garder un ordre
/// Exit → Enter toujours cohérent.
/// </remarks>
public sealed class StateMachine<TStateId> where TStateId : struct, Enum
{
    private readonly Dictionary<TStateId, IState> _states = new();
    private readonly Queue<TStateId> _pending = new();
    private bool _isTransitioning;

    /// <summary>Identifiant de l'état actif, ou <c>null</c> avant le premier changement.</summary>
    public TStateId? CurrentId { get; private set; }

    /// <summary>État actif, ou <c>null</c> avant le premier changement.</summary>
    public IState? Current => CurrentId is { } id ? _states[id] : null;

    /// <summary>Déclenché après chaque changement d'état : (ancien état, nouvel état).</summary>
    public event Action<TStateId?, TStateId>? StateChanged;

    /// <summary>Associe un état à son identifiant. Un identifiant ne peut être enregistré qu'une fois.</summary>
    public void Register(TStateId id, IState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_states.TryAdd(id, state))
        {
            throw new InvalidOperationException($"L'état {id} est déjà enregistré.");
        }
    }

    /// <summary>Indique si un état est enregistré pour cet identifiant.</summary>
    public bool IsRegistered(TStateId id) => _states.ContainsKey(id);

    /// <summary>
    /// Passe à l'état <paramref name="id"/> : Exit de l'état courant, puis Enter du nouveau.
    /// Redemander l'état déjà actif est ignoré.
    /// </summary>
    public void ChangeState(TStateId id)
    {
        if (!_states.ContainsKey(id))
        {
            throw new InvalidOperationException($"L'état {id} n'est pas enregistré.");
        }

        _pending.Enqueue(id);
        if (_isTransitioning)
        {
            // On est déjà dans un Enter/Exit : la boucle ci-dessous (plus haut dans la pile)
            // traitera cette demande à la fin de la transition en cours.
            return;
        }

        _isTransitioning = true;
        try
        {
            while (_pending.Count > 0)
            {
                TStateId next = _pending.Dequeue();
                if (CurrentId is { } current && EqualityComparer<TStateId>.Default.Equals(current, next))
                {
                    continue;
                }

                TStateId? previous = CurrentId;
                Current?.Exit();
                CurrentId = next;
                _states[next].Enter();
                StateChanged?.Invoke(previous, next);
            }
        }
        finally
        {
            _isTransitioning = false;
        }
    }

    /// <summary>Met à jour l'état actif.</summary>
    public void Update(double delta) => Current?.Update(delta);
}
