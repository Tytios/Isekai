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
/// Repos au campement établi en pleine nature (§7.1) : il peut être interrompu par une attaque
/// nocturne si des monstres hostiles rôdent près du camp. Le repos ne rend alors que la moitié.
/// </summary>
public static class CampRest
{
    /// <summary>Chance d'attaque par monstre hostile à proximité (sur 100), plafonnée.</summary>
    public const int ChancePerThreat = 20;

    public const int MaxChance = 60;

    /// <summary>Le repos est-il interrompu ? Aucun risque sans monstre hostile autour.</summary>
    public static bool Interrupted(int nearbyThreats, Common.IRandom random)
        => nearbyThreats > 0 && random.Next(0, 100) < Math.Min(MaxChance, nearbyThreats * ChancePerThreat);
}
