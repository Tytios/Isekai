using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Feel;

/// <summary>
/// Ce que dit la touche « interagir » : un seul mot, et seulement tant qu'on en a besoin. Après
/// <see cref="Enough"/> fois, le geste est connu et la touche suffit.
/// </summary>
public sealed class ActionHabits
{
    /// <summary>Nombre de fois après lequel on n'explique plus.</summary>
    public const int Enough = 5;

    private readonly Dictionary<string, int> _done = new(StringComparer.Ordinal);

    public bool Knows(string habit) => _done.GetValueOrDefault(habit) >= Enough;

    public void Did(string habit)
    {
        if (habit.Length > 0 && !Knows(habit))
        {
            _done[habit] = _done.GetValueOrDefault(habit) + 1;
        }
    }

    public void Restore(IReadOnlyDictionary<string, int> save)
    {
        _done.Clear();
        foreach ((string habit, int count) in save)
        {
            _done[habit] = Math.Clamp(count, 0, Enough);
        }
    }

    public Dictionary<string, int> Capture() => _done.ToDictionary(d => d.Key, d => d.Value);

    /// <summary>« cueillir de l'ayapana » : « Cueillir ». L'objet est sous les yeux, inutile de le redire.</summary>
    public static string WordOf(string prompt)
    {
        string text = prompt.Trim().Replace('’', '\'').ToLowerInvariant();
        string first = text.Split(' ', 2)[0];
        string word = first switch
        {
            // On s'adresse au joueur (« te coucher ») : le mot seul se lit mieux à l'infinitif simple.
            "te" or "se" => text.Split(' ') is [_, var verb, ..] ? verb switch { "glisser" => "entrer", "coucher" => "dormir", "pencher" => "regarder", "mêler" => "s'en mêler", _ => verb } : first,
            "t'asseoir" => "s'asseoir",
            "s'adresser" => "parler",
            "s'approcher" => "approcher",
            "aller" => "voir",
            _ => first,
        };
        return word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
    }

    /// <summary>« entrer chez Odric » : la porte ne dit pas chez qui, on garde le nom.</summary>
    public static string PlaceOf(string prompt)
    {
        const string at = " chez ";
        int start = prompt.IndexOf(at, StringComparison.Ordinal);
        return start < 0 || !char.IsUpper(prompt[Math.Min(start + at.Length, prompt.Length - 1)]) ? string.Empty : prompt[(start + at.Length)..];
    }
}
