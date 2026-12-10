using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Common;

/// <summary>Hasard reproductible : la même graine donne toujours la même suite de tirages.</summary>
public sealed class SeededRandom : IRandom
{
    private readonly Random _random;

    public SeededRandom(int seed) => _random = new Random(seed);

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);
}

/// <summary>Outils communs autour de <see cref="IRandom"/>.</summary>
public static class RandomExtensions
{
    /// <summary>Mélange la liste sur place (algorithme de Fisher-Yates, sans biais).</summary>
    public static void Shuffle<T>(this IRandom random, IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
