using System;
using System.Collections.Generic;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>La bourse du héros, comptée en pièces de cuivre (voir <see cref="Coins"/>).</summary>
public sealed class Purse
{
    public Purse(int copper = 0) => Copper = Math.Clamp(copper, 0, Coins.Most);

    public int Copper { get; private set; }

    public void Earn(int amount) => Copper = (int)Math.Min(Coins.Most, (long)Copper + Math.Max(0, amount));

    /// <summary>Paie si la bourse contient assez ; sinon ne change rien.</summary>
    public bool TrySpend(int amount)
    {
        if (amount < 0 || Copper < amount)
        {
            return false;
        }

        Copper -= amount;
        return true;
    }
}

/// <summary>
/// La maison familiale : tout y est gratuit, mais à ses heures. L'auberge garde ainsi son métier : un lit à toute heure,
/// et des repas qui rendent plus fort.
/// </summary>
public static class FamilyHome
{
    /// <summary>On se couche à partir de cette heure…</summary>
    public const double BedFrom = 20;

    /// <summary>… et jusqu'à celle-ci.</summary>
    public const double BedUntil = 5;

    /// <summary>Part des PV que rend une assiette de soupe.</summary>
    public const float SoupHealth = 0.5f;

    /// <summary>Le lit est-il prêt ? Seulement la nuit : le jour, il est fait.</summary>
    public static bool BedIsReady(double hour) => hour is >= BedFrom or < BedUntil;

    /// <summary>
    /// Les PV après une assiette : de quoi se remettre debout, jamais mieux que la moitié. On peut donc en reprendre
    /// autant qu'on veut sans que cela remplace une nuit ou une potion.
    /// </summary>
    public static int Soup(int hp, int maxHp) => Math.Max(hp, (int)MathF.Ceiling(maxHp * SoupHealth));
}

/// <summary>L'auberge : le seul repos complet (le campement n'offre qu'un répit, §7.8).</summary>
public static class Inn
{
    /// <summary>Part de l'endurance rendue par un somme dans le foin, gagné en faisant la plonge.</summary>
    public const float HayloftStamina = 0.4f;

    /// <summary>
    /// Sans le sou : on lave la vaisselle, et on dort quelques heures au-dessus des chevaux. Assez pour repartir,
    /// jamais assez pour être en forme. Faux si le héros est déjà plus reposé que cela.
    /// </summary>
    public static bool WorkForHayloft(Stamina stamina)
    {
        int target = (int)MathF.Round(stamina.Max * HayloftStamina);
        if (stamina.Current >= target)
        {
            return false;
        }

        stamina.Recover(target - stamina.Current);
        return true;
    }

    /// <summary>Le héros a-t-il besoin de dormir (PV ou endurance incomplets) ?</summary>
    public static bool NeedsRest(int hp, int maxHp, Stamina stamina) => hp < maxHp || stamina.Current < stamina.Max;

    /// <summary>
    /// Paie la chambre et repose complètement le héros. Renvoie les PV après le repos, ou
    /// <c>null</c> si la bourse est trop légère (rien n'est changé).
    /// </summary>
    public static int? Rest(int maxHp, Stamina stamina, Purse purse, int price)
    {
        if (!purse.TrySpend(price))
        {
            return null;
        }

        stamina.RestFully();
        return maxHp;
    }
}
