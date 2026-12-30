using System;
using System.Linq;

namespace Isekai.Simulation.Cards;

/// <summary>
/// La fourchette des dégâts (demande de l'auteur, 30/12/2026) : un coup ne fait jamais tout à fait le même mal. Sa largeur
/// tient à l'arme : une dague est sûre, une hache à deux mains rate ou écrase. La moyenne, elle, ne change pas.
/// </summary>
public static class DamageSpread
{
    /// <summary>Griffes, crocs, cailloux : tout ce qui n'a pas d'école.</summary>
    public const int Wild = 25;

    /// <summary>Écart possible de part et d'autre de la moyenne, en pour cent.</summary>
    /// <param name="family">Famille de la carte ; une hybride prend la plus large des siennes.</param>
    public static int Of(string family) => family.Split('+').Max(part => part switch
    {
        "dagger" => 10,
        "shield" => 15,
        "sword" or "fists" => 20,
        "lance" or "staff" => 25,
        "bow" or "magic" or "grimoire" => 30,
        "axe" => 45,
        _ => Wild,
    });

    /// <summary>Le moins et le plus que peut faire un coup de cette moyenne.</summary>
    public static (int Low, int High) Around(int damage, int percent)
    {
        int gap = damage <= 0 ? 0 : (int)Math.Round(damage * percent / 100.0, MidpointRounding.AwayFromZero);
        // Autant d'un côté que de l'autre : sinon les petits coups gagneraient à être tirés au sort.
        gap = Math.Min(gap, Math.Max(0, damage - 1));
        return (damage - gap, damage + gap);
    }

    /// <summary>« 4–6 », ou « 4 » quand il n'y a pas d'écart.</summary>
    public static string Text(int damage, int percent) => Around(damage, percent) is var (low, high) && low == high ? $"{low}" : $"{low}–{high}";
}
