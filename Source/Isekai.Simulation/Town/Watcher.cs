namespace Isekai.Simulation.Town;

/// <summary>
/// Le rôdeur que Hilda a payé (demande de l'auteur, 01/01/2027) : pendant trois jours du monde, il suit le héros sans se
/// montrer et le ramène s'il tombe. Ensuite il vient signer à la guilde, et une vraie mort a son vrai prix.
/// </summary>
public sealed class Watcher
{
    /// <summary>Ce que Hilda a payé, en jours du monde.</summary>
    public const int Days = 3;

    /// <param name="endsAt">Fin de la garde, en secondes de partie (<c>null</c> : il n'a pas été engagé ; zéro : tout est réglé).</param>
    public Watcher(double? endsAt = null) => EndsAt = endsAt;

    /// <summary>Fin de la garde, en secondes de partie. Zéro une fois que le héros le sait.</summary>
    public double? EndsAt { get; private set; }

    public void Hire(double now) => EndsAt = now + (Days * DayClock.DayLengthSeconds);

    /// <summary>Il est là, quelque part derrière.</summary>
    public bool IsWatching(double now) => now < EndsAt;

    /// <summary>Il a fini, et le héros ne le sait pas encore.</summary>
    public bool HasLeft(double now) => EndsAt > 0 && now >= EndsAt;

    /// <summary>On vient de l'apprendre au héros.</summary>
    public void Settle() => EndsAt = 0;
}
