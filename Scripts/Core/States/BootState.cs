using System;
using Godot;

namespace Issekai.Core.States;

/// <summary>
/// Démarrage du jeu. Les services sont déjà initialisés par <see cref="Game"/> ;
/// cet état sert de point d'accroche pour de futures étapes (vérifications, écran de titre,
/// chargement des données) avant de passer au menu.
/// </summary>
/// <remarks>
/// Outil de développement : l'argument <c>--start=Exploration</c> (après <c>--</c> sur la ligne
/// de commande de Godot) démarre directement dans l'état indiqué au lieu du menu.
/// Pratique pour tester une scène sans cliquer dans les menus, y compris en automatique.
/// </remarks>
public sealed class BootState : GameState
{
    private const string StartArgumentPrefix = "--start=";

    public BootState(Game game)
        : base(game)
    {
    }

    public override void Enter() => Game.Flow.ChangeState(ReadStartState() ?? GameStateId.MainMenu);

    private static GameStateId? ReadStartState()
    {
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (!argument.StartsWith(StartArgumentPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string value = argument[StartArgumentPrefix.Length..];
            if (Enum.TryParse(value, ignoreCase: true, out GameStateId state) && state != GameStateId.Boot)
            {
                return state;
            }

            Log.Warning("Boot", $"État de départ inconnu : « {value} ». Démarrage normal.");
        }

        return null;
    }
}
