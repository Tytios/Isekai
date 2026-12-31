using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Les explications déjà données à ce personnage : chacune ne se donne qu'une fois, quand la chose sert pour de bon.</summary>
public sealed class LessonBook
{
    public const string Quest = "quest";
    public const string QuestReady = "quest_ready";
    public const string Fishing = "fishing";

    private readonly SortedSet<string> _given;

    public LessonBook(IEnumerable<string>? given = null) => _given = new SortedSet<string>(given ?? Enumerable.Empty<string>(), System.StringComparer.Ordinal);

    /// <summary>Vrai la première fois seulement.</summary>
    public bool Open(string lesson) => _given.Add(lesson);

    public List<string> Capture() => _given.ToList();
}
