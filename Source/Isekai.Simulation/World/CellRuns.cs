using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Écrit un grand ensemble de cases en peu de place (carte explorée, dans la sauvegarde) : une ligne par
/// colonne Q, « q:début_fin » ou « q:r », séparés par des espaces.
/// </summary>
public static class CellRuns
{
    public static List<string> Encode(IEnumerable<HexCoord> cells)
    {
        var lines = new List<string>();
        foreach (var column in cells.GroupBy(c => c.Q).OrderBy(g => g.Key))
        {
            var runs = new List<(int From, int To)>();
            foreach (int r in column.Select(c => c.R).Distinct().Order())
            {
                if (runs.Count > 0 && runs[^1].To == r - 1)
                {
                    runs[^1] = (runs[^1].From, r);
                }
                else
                {
                    runs.Add((r, r));
                }
            }

            lines.Add($"{column.Key}:{string.Join(' ', runs.Select(run => run.From == run.To ? $"{run.From}" : $"{run.From}_{run.To}"))}");
        }

        return lines;
    }

    /// <summary>Relit un ensemble de cases ; une ligne abîmée est ignorée.</summary>
    public static IEnumerable<HexCoord> Decode(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            string[] parts = line.Split(':');
            if (parts.Length != 2 || !Parse(parts[0], out int q))
            {
                continue;
            }

            foreach (string run in parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] ends = run.Split('_');
                // Une sauvegarde trafiquée ne doit pas faire boucler le jeu.
                if (!Parse(ends[0], out int from) || !Parse(ends[^1], out int to) || to - from > 10000)
                {
                    continue;
                }

                for (int r = from; r <= to; r++)
                {
                    yield return new HexCoord(q, r);
                }
            }
        }
    }

    private static bool Parse(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
}
