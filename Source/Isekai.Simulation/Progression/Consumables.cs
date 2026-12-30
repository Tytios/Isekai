using System;

namespace Isekai.Simulation.Progression;

/// <summary>Ce que fait un objet du sac quand on l'utilise en exploration.</summary>
/// <param name="HealHp">PV rendus.</param>
/// <param name="RestoreStamina">Endurance récupérée (nourriture, §7.8).</param>
/// <param name="EstablishesCamp">Kit de campement : établit un camp là où se trouve le héros (§7.1).</param>
public sealed record ItemUse(int HealHp = 0, int RestoreStamina = 0, bool EstablishesCamp = false)
{
    public bool IsUsable => HealHp > 0 || RestoreStamina > 0 || EstablishesCamp;
}

/// <summary>Résultat de l'utilisation d'un consommable.</summary>
public sealed record ItemUseResult(int HpAfter, int Healed, int StaminaRecovered, bool CampRequested);

/// <summary>Utilisation des consommables du sac (nourriture, potions, kit de campement).</summary>
public static class Consumables
{
    /// <summary>
    /// Consomme un exemplaire et applique ses effets. Refusé (<c>null</c>) si l'objet manque, ne
    /// sert à rien ici (PV et endurance déjà pleins, pas de camp possible), ou n'est pas utilisable.
    /// </summary>
    /// <param name="itemId">Objet à utiliser.</param>
    /// <param name="use">Ses effets (données de l'objet).</param>
    /// <param name="inventory">Le sac.</param>
    /// <param name="hp">PV actuels.</param>
    /// <param name="maxHp">PV maximum.</param>
    /// <param name="stamina">Endurance du héros.</param>
    /// <param name="canCamp">Un camp peut-il être établi ici (pas de monstre au contact, sol praticable) ?</param>
    public static ItemUseResult? Use(string itemId, ItemUse use, Inventory inventory, int hp, int maxHp, Stamina stamina, bool canCamp)
    {
        if (!use.IsUsable || inventory.Count(itemId) <= 0)
        {
            return null;
        }

        bool heals = use.HealHp > 0 && hp < maxHp;
        bool refreshes = use.RestoreStamina > 0 && stamina.Current < stamina.Max;
        bool camps = use.EstablishesCamp && canCamp;
        if (!heals && !refreshes && !camps)
        {
            return null;
        }

        inventory.TryRemove(itemId, 1);
        int newHp = heals ? Math.Min(maxHp, hp + use.HealHp) : hp;
        int before = stamina.Current;
        if (refreshes)
        {
            stamina.Recover(use.RestoreStamina);
        }

        return new ItemUseResult(newHp, newHp - hp, stamina.Current - before, camps);
    }
}

/// <summary>
/// La nuit au bivouac (§7.1) : on y mange, on y soigne son arme, et on y dort. Près d'un village elle est tranquille ; loin de
/// tout, ou quand des bêtes rôdent, on peut être réveillé au milieu de la nuit.
/// </summary>
public static class CampRest
{
    /// <summary>Chance d'être réveillé par bête hostile à proximité (sur 100).</summary>
    public const int ChancePerThreat = 20;

    public const int MaxChance = 60;

    /// <summary>Distance (en dalles) au village le plus proche jusqu'où personne ne vient, puis ce que chaque dalle ajoute.</summary>
    public const int QuietCells = 6;

    public const int ChancePerCell = 2;

    /// <summary>L'éloignement seul ne va pas plus loin que ça.</summary>
    public const int MaxFar = 30;

    /// <summary>Le ventre vide, on ne reprend que cette part de ce qui manque.</summary>
    public const float HungryShare = 0.6f;

    /// <summary>Ce qu'une soirée au coin du feu rend à une arme ou à une pièce de tenue, et jusqu'où.</summary>
    public const float CareShare = 0.25f;

    public const float CareCeiling = 0.75f;

    /// <summary>On n'entretient qu'une chose par soirée : sinon, il suffirait de rester assis pour tout remettre à neuf.</summary>
    /// <param name="last">Dernière soirée passée à entretenir quelque chose (−1 : jamais).</param>
    /// <param name="hours">Heures écoulées depuis le début du monde.</param>
    public static bool CanCare(double last, double hours) => last < 0 || hours < last || hours - last >= 10;

    /// <summary>Chance (sur 100) d'être réveillé par une bête.</summary>
    public static int WakeChance(int threats, int cellsFromVillage)
        => Math.Min(MaxChance, (Math.Max(0, threats) * ChancePerThreat) + Math.Clamp((cellsFromVillage - QuietCells) * ChancePerCell, 0, MaxFar));

    /// <summary>Comment la nuit s'annonce : 0 calme, 1 un craquement, 2 ça rôde, 3 ça grogne.</summary>
    public static int Mood(int chance) => chance switch { <= 0 => 0, <= 15 => 1, <= 35 => 2, _ => 3 };

    /// <summary>PV au réveil. Réveillé en pleine nuit, on n'a repris que la moitié.</summary>
    public static int HpAfter(int hp, int maxHp, bool fed, bool woken)
    {
        float gained = Math.Max(0, maxHp - hp) * (fed ? 1f : HungryShare) * (woken ? 0.5f : 1f);
        return Math.Min(maxHp, hp + (int)MathF.Round(gained));
    }
}
