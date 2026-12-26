using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Ce qu'un aventurier fait pour la première fois. Le nombre est écrit dans les sauvegardes : ne jamais le changer.</summary>
public enum FirstDeed
{
    /// <summary>Gagner un vrai combat.</summary>
    Hunt = 0,

    /// <summary>Changer d'arme en plein combat.</summary>
    Swap = 1,

    /// <summary>Rendre un contrat à la guilde.</summary>
    Quest = 2,

    /// <summary>Apprendre une compétence.</summary>
    Skill = 3,

    /// <summary>Fabriquer ou cuisiner quelque chose.</summary>
    Craft = 4,

    /// <summary>Choisir la voie d'une carte.</summary>
    Evolve = 5,

    /// <summary>Gagner un combat dans un donjon.</summary>
    Dungeon = 6,
}

/// <summary>Un pas des premiers jours : ce qu'il faut faire.</summary>
/// <param name="Id">Identifiant stable (sauvegardes).</param>
/// <param name="Deed">Ce qui le remplit.</param>
public sealed record FirstDay(string Id, FirstDeed Deed);

/// <summary>
/// Les premiers jours après la formation (§10.2) : un pas à la fois, puis quelqu'un à aller voir, qui explique la suite.
/// Ce qui a été fait en avance compte : on ne redemande jamais une chose déjà faite.
/// </summary>
public sealed class FirstDays
{
    private readonly IReadOnlyList<FirstDay> _days;
    private readonly HashSet<FirstDeed> _deeds;
    private int _at;

    /// <param name="days">Les pas, dans l'ordre.</param>
    /// <param name="current">Le pas en cours ; <c>null</c> ou inconnu : tout est derrière le joueur.</param>
    /// <param name="deeds">Ce qu'il a déjà fait.</param>
    public FirstDays(IReadOnlyList<FirstDay> days, string? current, IEnumerable<FirstDeed>? deeds = null)
    {
        _days = days;
        _deeds = new HashSet<FirstDeed>(deeds ?? Enumerable.Empty<FirstDeed>());
        _at = Enumerable.Range(0, days.Count).Where(i => days[i].Id == current).DefaultIfEmpty(days.Count).First();
    }

    /// <summary>Le pas en cours (<c>null</c> : fini).</summary>
    public FirstDay? Current => _at < _days.Count ? _days[_at] : null;

    /// <summary>C'est fait : il reste à aller le raconter.</summary>
    public bool IsReady => Current is { } day && _deeds.Contains(day.Deed);

    public IReadOnlyCollection<FirstDeed> Deeds => _deeds;

    /// <summary>Note ce qui vient d'être fait. Vrai si c'est ce qu'on attendait.</summary>
    public bool Record(FirstDeed deed) => Current is { } day && _deeds.Add(deed) && day.Deed == deed;

    /// <summary>Raconté à la bonne personne : on passe au pas suivant. Renvoie celui qui vient de finir.</summary>
    public FirstDay? Tell()
    {
        if (!IsReady)
        {
            return null;
        }

        return _days[_at++];
    }

    /// <summary>Le joueur préfère se débrouiller.</summary>
    public void Skip() => _at = _days.Count;
}
