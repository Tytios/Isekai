namespace Isekai.Simulation.Common;

/// <summary>
/// Tirages rejouables : un même événement (« la ruine 3,−2, première visite ») donne toujours le même
/// résultat dans un même monde.
/// </summary>
/// <remarks>
/// Deux raisons. Recharger la partie ne change pas les dés : inutile de s'y reprendre à dix fois. Et à
/// plusieurs, l'hôte et l'invité retrouvent le même résultat sans avoir à se faire confiance (§12).
/// </remarks>
public static class Draw
{
    /// <param name="seed">Graine du monde.</param>
    /// <param name="what">Nature de l'événement (« ruin », « dice »…).</param>
    /// <param name="numbers">Ce qui le distingue des autres : case, jour, numéro de la partie.</param>
    public static SeededRandom For(int seed, string what, params int[] numbers)
    {
        // FNV-1a : string.GetHashCode change à chaque lancement du jeu, il ne peut pas servir ici.
        unchecked
        {
            uint hash = 2166136261;
            void Mix(int value)
            {
                for (int i = 0; i < 4; i++)
                {
                    hash = (hash ^ (byte)(value >> (i * 8))) * 16777619;
                }
            }

            Mix(seed);
            foreach (char letter in what)
            {
                Mix(letter);
            }

            foreach (int number in numbers)
            {
                Mix(number);
            }

            return new SeededRandom((int)hash);
        }
    }
}
