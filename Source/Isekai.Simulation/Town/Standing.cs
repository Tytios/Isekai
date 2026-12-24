using System;

namespace Isekai.Simulation.Town;

/// <summary>Comment on est vu dans un village, de −6 (indésirable) à +6 (chez soi).</summary>
public static class Standing
{
    public const int Most = 6;

    public static int Shift(int standing, int change) => Math.Clamp(standing + change, -Most, Most);

    /// <summary>L'auberge et la table font un prix aux gens qu'elles aiment bien : 3 % par point.</summary>
    public static int Price(int price, int standing) => price <= 0 ? 0 : Math.Max(1, (int)Math.Round(price * (1 - (0.03 * standing)), MidpointRounding.AwayFromZero));

    public static string Describe(int standing) => standing switch
    {
        <= -4 => "on te surveille",
        < 0 => "on se méfie de toi",
        0 => "on ne te connaît pas encore",
        < 4 => "on t'aime bien",
        _ => "tu es ici chez toi",
    };
}
