using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>
/// Le coût caché de la mort (lore §1, chapitre 1) : quand le héros meurt, quelqu'un est effacé, et un autre porte son nom.
/// La première fois, c'est toujours Hilda. Personne ne l'annonce, et personne d'autre que le héros ne s'en aperçoit.
/// </summary>
public sealed class Erasures
{
    /// <summary>La première à disparaître.</summary>
    public const string First = "hilda";

    private readonly List<string> _gone;

    public Erasures(IEnumerable<string>? gone = null) => _gone = gone?.Distinct(StringComparer.Ordinal).ToList() ?? new List<string>();

    /// <summary>Le héros est déjà mort une fois pour de bon.</summary>
    public bool HasBegun => _gone.Count > 0;

    public List<string> Capture() => _gone.ToList();

    public bool IsGone(string person) => _gone.Contains(person);

    /// <summary>Le héros vient de mourir : quelqu'un prend la place de quelqu'un.</summary>
    /// <param name="others">Ceux qui peuvent l'être, une fois Hilda partie.</param>
    /// <param name="seed">Graine du monde : la même partie efface toujours les mêmes.</param>
    /// <returns>Qui (<c>null</c> : il ne reste personne à prendre).</returns>
    public string? Take(IReadOnlyCollection<string> others, int seed)
    {
        List<string> left = others.Where(o => !IsGone(o)).OrderBy(o => o, StringComparer.Ordinal).ToList();
        string? taken = !IsGone(First) ? First : left.Count == 0 ? null : left[Draw.For(seed, "erased", _gone.Count).Next(0, left.Count)];
        if (taken is not null)
        {
            _gone.Add(taken);
        }

        return taken;
    }
}
