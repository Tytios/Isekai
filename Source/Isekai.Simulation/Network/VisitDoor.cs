using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Network;

/// <summary>Qui peut entrer dans la partie.</summary>
public enum DoorPolicy
{
    /// <summary>Personne de nouveau. Celui qui est déjà là reste.</summary>
    Closed,

    /// <summary>Seulement ceux qu'on a invités.</summary>
    InviteOnly,

    /// <summary>Tous les amis.</summary>
    Friends,
}

/// <summary>
/// La porte d'une partie : qui a le droit d'y entrer. Ne connaît aucune plateforme : un joueur n'est qu'un identifiant,
/// et c'est à la plateforme de garantir qu'il est bien celui qu'il dit être.
/// </summary>
public sealed class VisitDoor
{
    private readonly HashSet<string> _invited = new();
    private readonly HashSet<string> _turnedAway = new();

    public DoorPolicy Policy { get; set; } = DoorPolicy.Closed;

    /// <summary>Invite quelqu'un. Une porte fermée s'ouvre pour lui ; une vieille brouille s'oublie.</summary>
    public void Invite(string player)
    {
        _turnedAway.Remove(player);
        _invited.Add(player);
        if (Policy == DoorPolicy.Closed)
        {
            Policy = DoorPolicy.InviteOnly;
        }
    }

    /// <summary>Raccompagné : il ne revient que si on l'invite de nouveau.</summary>
    public void TurnAway(string player)
    {
        _invited.Remove(player);
        _turnedAway.Add(player);
    }

    public bool IsInvited(string player) => _invited.Contains(player);

    /// <summary>Ce joueur peut-il entrer ?</summary>
    public bool Admits(string player, bool isFriend) => !_turnedAway.Contains(player) && Policy switch
    {
        DoorPolicy.InviteOnly => _invited.Contains(player),
        DoorPolicy.Friends => isFriend || _invited.Contains(player),
        _ => false,
    };

    /// <summary>La partie est finie : tout le monde repart de zéro.</summary>
    public void Reset()
    {
        Policy = DoorPolicy.Closed;
        _invited.Clear();
        _turnedAway.Clear();
    }
}

/// <summary>L'adresse d'une partie dans une invitation. Elle sert aussi d'option de lancement quand le jeu est fermé.</summary>
public static class VisitLink
{
    private const string Prefix = "--visit=";

    /// <summary>« ++ » : après ce signe, Godot laisse les options au jeu.</summary>
    public static string For(string player) => $"++ {Prefix}{player}";

    /// <summary>Lit le joueur à rejoindre, ou rien. Le texte vient de l'extérieur : on n'y accepte que lettres et chiffres.</summary>
    public static string? Read(string? text)
        => text?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => w.StartsWith(Prefix, StringComparison.Ordinal))?[Prefix.Length..] is { Length: > 0 and <= 64 } player
            && player.All(char.IsAsciiLetterOrDigit) ? player : null;
}
