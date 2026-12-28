using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Les pouvoirs (§6.2 bis, demandé par l'auteur le 28/12/2026) : un tous les cinq niveaux, choisi parmi trois. Une
/// compétence ajoute un chiffre ; un pouvoir change la façon de jouer, d'un petit rien : jamais de carte gratuite.
/// </summary>
/// <remarks>Les effets sont dans <see cref="Combat.CombatSession"/>, les textes dans <c>Data/skill_tree.tres</c>.</remarks>
[Flags]
public enum HeroPower
{
    None = 0,

    /// <summary>La première attaque de chaque tour coûte 1 PD de moins (elle ne coûtait rien : bien trop fort, l'auteur l'a vu tout de suite).</summary>
    QuickStart = 1,

    /// <summary>Une parade parfaite rend des PD au tour suivant, une fois par tour.</summary>
    ParryPoints = 2,

    /// <summary>Ses attaques atteignent aussi, au tiers, l'ennemi placé derrière la cible.</summary>
    Pierce = 4,

    /// <summary>Le coup appuyé rapporte moitié plus.</summary>
    HeavyPress = 8,

    /// <summary>Abattre un ennemi rend des PV.</summary>
    Feast = 16,

    /// <summary>Un tiers de sa parade reste d'un tour à l'autre.</summary>
    Bulwark = 32,

    /// <summary>La troisième attaque du tour frappe encore, à moitié.</summary>
    ThirdBlow = 64,

    /// <summary>Sous le tiers de sa vie, ses attaques coûtent 1 PD de moins.</summary>
    ColdBlood = 128,

    /// <summary>Une parade parfaite blesse tous les ennemis au contact.</summary>
    Shockwave = 256,
}

/// <summary>Quand un pouvoir se gagne, et lesquels sont proposés.</summary>
public static class HeroPowers
{
    /// <summary>Un pouvoir tous les tant de niveaux.</summary>
    public const int Every = 5;

    public const int Choices = 3;

    // Les réglages des pouvoirs : ici plutôt que dans les données, car leurs textes les citent.
    public const int ParryPoints = 2;
    public const int FeastHeal = 2;
    public const int ShockwaveDamage = 2;

    /// <summary>Dans l'ordre où ils se proposent, trois par trois.</summary>
    public static readonly IReadOnlyList<HeroPower> All = Enum.GetValues<HeroPower>().Where(p => p != HeroPower.None).ToList();

    public static int EarnedAt(int level) => Math.Min(level / Every, All.Count);

    public static int CountOf(HeroPower owned) => System.Numerics.BitOperations.PopCount((uint)owned);

    /// <summary>
    /// Les pouvoirs proposés maintenant (vide : rien à choisir). Les trois premiers choix ont chacun leur trio ; ensuite,
    /// ceux qu'on avait laissés reviennent.
    /// </summary>
    public static IReadOnlyList<HeroPower> Offered(int level, HeroPower owned)
    {
        int taken = CountOf(owned);
        if (taken >= EarnedAt(level))
        {
            return Array.Empty<HeroPower>();
        }

        List<HeroPower> trio = All.Skip(taken * Choices).Take(Choices).Where(p => !owned.HasFlag(p)).ToList();
        return trio.Count == Choices ? trio : All.Where(p => !owned.HasFlag(p)).Take(Choices).ToList();
    }
}
