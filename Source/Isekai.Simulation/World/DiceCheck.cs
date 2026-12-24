using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.World;

/// <summary>Ce qui pèse dans un lancer : « tu connais les lieux », +1.</summary>
public sealed record DiceBonus(string Reason, int Value);

/// <summary>Les dés sont tombés.</summary>
public sealed record DiceRoll(int First, int Second, int Bonus, int Target)
{
    public int Total => First + Second + Bonus;

    /// <summary>Double un : raté quoi qu'il arrive. Double six : réussi quoi qu'il arrive.</summary>
    public bool Success => (First, Second) switch { (1, 1) => false, (6, 6) => true, _ => Total >= Target };
}

/// <summary>
/// Un lancer de deux dés à six faces contre un score à battre. Deux dés plutôt qu'un seul : les
/// résultats moyens sortent plus souvent, si bien qu'un point de préparation compte vraiment.
/// </summary>
public sealed class DiceCheck
{
    public DiceCheck(int target, IEnumerable<DiceBonus> bonuses)
    {
        Target = target;
        Bonuses = bonuses.Where(b => b.Value != 0).ToList();
    }

    public int Target { get; }

    public IReadOnlyList<DiceBonus> Bonuses { get; }

    public int Bonus => Bonuses.Sum(b => b.Value);

    /// <summary>Chances de réussir, sur 100 : le joueur les voit avant de se décider.</summary>
    public int Chance
    {
        get
        {
            int won = 0;
            for (int a = 1; a <= 6; a++)
            {
                for (int b = 1; b <= 6; b++)
                {
                    won += new DiceRoll(a, b, Bonus, Target).Success ? 1 : 0;
                }
            }

            return (int)System.Math.Round(won * 100 / 36.0);
        }
    }

    public DiceRoll Roll(IRandom random) => new(random.Next(1, 7), random.Next(1, 7), Bonus, Target);
}
