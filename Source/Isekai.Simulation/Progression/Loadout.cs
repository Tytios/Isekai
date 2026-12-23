using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Main où se porte un équipement.</summary>
public enum EquipSlot
{
    /// <summary>Arme principale (épée, arc…).</summary>
    MainHand,

    /// <summary>Main secondaire : bouclier, dague de main gauche, grimoire…</summary>
    OffHand,
}

/// <summary>
/// Une arme ou un bouclier (données). Les cartes sont <b>génériques</b> : elles appartiennent à
/// une famille (« sword », « bow », « shield »), pas à l'objet, et gardent leur XP d'une épée à
/// l'autre (§7.1).
/// </summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Family">Famille de cartes donnée par l'arme.</param>
/// <param name="Slot">Main où elle se porte.</param>
/// <param name="TwoHanded">Arme à deux mains : pas de main secondaire avec elle (arc).</param>
/// <param name="CardIds">Cartes données par l'arme (6 pour une arme, 3 pour un bouclier).</param>
public sealed record WeaponDefinition(string Id, string Name, string Family, EquipSlot Slot, bool TwoHanded, IReadOnlyList<string> CardIds);

/// <summary>
/// L'équipement du héros (§7.1) : armes possédées, arme principale et main secondaire.
/// </summary>
/// <remarks>
/// <para>
/// Règles du prototype (questions ouvertes §7.7, tranchées ici) :
/// </para>
/// <list type="bullet">
/// <item>Avec un objet en main secondaire (bouclier), le deck ne garde que
/// <see cref="MainHandCardsWithOffHand"/> cartes de l'arme principale, <b>au choix du joueur</b> :
/// les 3 autres places reviennent aux cartes du bouclier.</item>
/// <item>Changer d'arme est permis partout. Une carte d'une famille qui n'est plus portée devient
/// « morte » : elle encombre la main sans pouvoir être jouée, jusqu'à la prochaine composition
/// du deck en lieu sûr.</item>
/// <item>Les cartes sans famille (compétences rares, cartes de statut) ne dépendent d'aucune arme.</item>
/// </list>
/// </remarks>
public sealed class Loadout
{
    /// <summary>
    /// La magie s'apprend et ne dépend d'aucun objet : un épéiste peut lancer un sort. Le bâton ou le
    /// grimoire la <b>canalisent</b> (<see cref="Combat.Combatant.SpellPower"/>) : ils la rendent plus forte.
    /// </summary>
    public const string MagicFamily = "magic";

    /// <summary>Cartes de l'arme principale gardées dans le deck quand on porte un bouclier.</summary>
    public const int MainHandCardsWithOffHand = 3;

    private readonly Dictionary<string, WeaponDefinition> _known;
    private readonly HashSet<string> _owned = new(StringComparer.Ordinal);

    /// <param name="known">Toutes les armes du jeu.</param>
    /// <param name="owned">Armes possédées.</param>
    /// <param name="mainHand">Arme principale portée.</param>
    /// <param name="offHand">Objet en main secondaire (facultatif).</param>
    public Loadout(IEnumerable<WeaponDefinition> known, IEnumerable<string> owned, string? mainHand, string? offHand = null)
    {
        _known = known.ToDictionary(w => w.Id, StringComparer.Ordinal);
        foreach (string id in owned.Where(_known.ContainsKey))
        {
            _owned.Add(id);
        }

        if (mainHand is not null)
        {
            Equip(mainHand);
        }

        if (offHand is not null)
        {
            Equip(offHand);
        }
    }

    public IReadOnlyCollection<string> Owned => _owned;

    public WeaponDefinition? MainHand { get; private set; }

    public WeaponDefinition? OffHand { get; private set; }

    public IEnumerable<WeaponDefinition> OwnedWeapons => _known.Values.Where(w => _owned.Contains(w.Id)).OrderBy(w => w.Slot).ThenBy(w => w.Name, StringComparer.Ordinal);

    /// <summary>Familles de cartes actuellement portées.</summary>
    public IReadOnlySet<string> EquippedFamilies
        => new[] { MainHand?.Family, OffHand?.Family }.OfType<string>().ToHashSet(StringComparer.Ordinal);

    public WeaponDefinition? Find(string weaponId) => _known.GetValueOrDefault(weaponId);

    /// <summary>Ajoute une arme aux possessions ; renvoie faux si elle est inconnue ou déjà possédée.</summary>
    public bool Acquire(string weaponId) => _known.ContainsKey(weaponId) && _owned.Add(weaponId);

    /// <summary>Rend une arme (l'épée de bois de la formation) ; elle est rangée si elle était portée.</summary>
    public void Remove(string weaponId)
    {
        _owned.Remove(weaponId);
        MainHand = MainHand?.Id == weaponId ? null : MainHand;
        OffHand = OffHand?.Id == weaponId ? null : OffHand;
    }

    /// <summary>
    /// Porte une arme possédée. Une arme à deux mains libère la main secondaire ; un objet de
    /// main secondaire est refusé tant qu'une arme à deux mains est portée.
    /// </summary>
    public bool Equip(string weaponId)
    {
        if (!_owned.Contains(weaponId) || Find(weaponId) is not { } weapon)
        {
            return false;
        }

        if (weapon.Slot == EquipSlot.MainHand)
        {
            MainHand = weapon;
            if (weapon.TwoHanded)
            {
                OffHand = null;
            }

            return true;
        }

        if (MainHand is { TwoHanded: true })
        {
            return false;
        }

        OffHand = weapon;
        return true;
    }

    /// <summary>Range l'objet de la main secondaire.</summary>
    public bool Unequip(EquipSlot slot)
    {
        if (slot == EquipSlot.OffHand && OffHand is not null)
        {
            OffHand = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Une carte de cette famille est-elle « morte » (arme non portée) ? Une carte hybride
    /// (« sword+shield ») demande toutes ses familles.
    /// </summary>
    public bool IsDead(string family)
    {
        if (string.IsNullOrEmpty(family))
        {
            return false;
        }

        IReadOnlySet<string> equipped = EquippedFamilies;
        return family.Split('+').Any(part => part != MagicFamily && !equipped.Contains(part));
    }

    /// <summary>
    /// Recompose le deck en lieu sûr (feu de camp, auberge) : retire les cartes mortes et, avec un
    /// bouclier, les cartes de l'arme principale en trop (les dernières ajoutées). Le deck n'est
    /// jamais vidé : s'il ne resterait rien, il est rendu tel quel.
    /// </summary>
    /// <param name="deck">Deck actuel, dans l'ordre.</param>
    /// <param name="familyOf">Famille de chaque carte.</param>
    public IReadOnlyList<string> Prune(IReadOnlyList<string> deck, Func<string, string> familyOf)
    {
        var kept = new List<string>();
        foreach (string id in deck)
        {
            if (CanAddToDeck(familyOf(id), kept.Select(familyOf)))
            {
                kept.Add(id);
            }
        }

        return kept.Count == 0 ? deck : kept;
    }

    /// <summary>
    /// Peut-on ajouter cette carte au deck ? Elle doit venir d'une arme portée (ou n'avoir pas de
    /// famille), et, avec un bouclier, l'arme principale ne fournit que
    /// <see cref="MainHandCardsWithOffHand"/> cartes.
    /// </summary>
    /// <param name="family">Famille de la carte à ajouter.</param>
    /// <param name="deckFamilies">Familles des cartes déjà dans le deck.</param>
    public bool CanAddToDeck(string family, IEnumerable<string> deckFamilies)
    {
        if (IsDead(family))
        {
            return false;
        }

        // Deux objets de la même famille (une dague dans chaque main) : rien à partager.
        if (OffHand is null || MainHand is null || family != MainHand.Family || OffHand.Family == MainHand.Family)
        {
            return true;
        }

        return deckFamilies.Count(f => f == MainHand.Family) < MainHandCardsWithOffHand;
    }
}

/// <summary>
/// Cartes hybrides (§6 : synergies) : combiner deux familles de cartes débloque une carte qui
/// mêle les deux, quand une carte de chaque famille atteint le niveau demandé.
/// </summary>
/// <param name="CardId">La carte hybride.</param>
/// <param name="FamilyA">Première famille requise.</param>
/// <param name="FamilyB">Seconde famille requise.</param>
/// <param name="Level">Niveau de carte à atteindre dans chacune des deux familles.</param>
public sealed record HybridCard(string CardId, string FamilyA, string FamilyB, int Level);

public static class Hybrids
{
    /// <summary>Cartes hybrides nouvellement débloquées (absentes de la collection, conditions remplies).</summary>
    /// <param name="hybrids">Les hybrides du jeu.</param>
    /// <param name="progress">La progression du héros (collection et niveaux des cartes).</param>
    /// <param name="familyOf">Famille de chaque carte.</param>
    public static IReadOnlyList<string> Unlocked(IEnumerable<HybridCard> hybrids, HeroProgress progress, Func<string, string> familyOf)
    {
        int BestLevel(string family) => progress.Collection
            .Where(id => familyOf(id) == family)
            .Select(id => progress.Card(id).Level)
            .DefaultIfEmpty(0)
            .Max();

        return hybrids
            .Where(h => !progress.Collection.Contains(h.CardId))
            .Where(h => BestLevel(h.FamilyA) >= h.Level && BestLevel(h.FamilyB) >= h.Level)
            .Select(h => h.CardId)
            .ToList();
    }
}
