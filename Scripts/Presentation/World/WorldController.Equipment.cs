using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;

namespace Isekai.Presentation.World;

/// <summary>
/// L'équipement du héros (notes de conception §7.1) : armes possédées, arme portée, bouclier,
/// cartes « mortes » d'une arme rangée, et cartes hybrides (§6). Les règles sont dans
/// <see cref="Loadout"/> et <see cref="Hybrids"/>.
/// </summary>
public partial class WorldController
{
    private readonly Dictionary<string, WeaponResource> _weaponsById = new();
    private readonly List<HybridCard> _hybrids = new();
    private Loadout _loadout = null!;

    /// <summary>Armes connues (celles du héros et celles du marchand), leurs cartes et les hybrides.</summary>
    private void SetUpEquipment()
    {
        IEnumerable<WeaponResource> known = Hero.Weapons.Concat(Catalog.Weapons).Concat(_settlements.SelectMany(s => s.Data.WeaponStock));
        // Les poings ne sont pas une arme : on n'en possède pas, mais leurs cartes se jouent.
        foreach (CardResource card in Catalog.Fists?.Cards ?? new())
        {
            _cardsById[card.Id] = card;
        }

        foreach (WeaponResource weapon in known)
        {
            _weaponsById[weapon.Id] = weapon;
            foreach (CardResource card in weapon.Cards.SelectMany(c => c.WithEvolutions()))
            {
                _cardsById[card.Id] = card;
            }
        }

        foreach (HybridCardResource hybrid in Hero.Hybrids)
        {
            if (hybrid.Card is { } card)
            {
                _cardsById[card.Id] = card;
                _hybrids.Add(hybrid.ToHybrid());
            }
        }

        _loadout = NewLoadout(Hero.Weapons.Select(w => w.Id), Hero.MainHand?.Id, Hero.OffHand?.Id);
    }

    private Loadout NewLoadout(IEnumerable<string> owned, string? mainHand, string? offHand)
        => new(_weaponsById.Values.Select(w => w.ToDefinition()), owned, mainHand, offHand);

    /// <summary>Reprend l'équipement sauvegardé (les anciennes sauvegardes gardent celui de départ).</summary>
    private void LoadEquipment(HeroSave save)
    {
        if (save.Tutorial is not (null or TutorialStep.Done))
        {
            // En pleine formation, le héros peut ne posséder encore aucune arme.
            _loadout = NewLoadout(save.Weapons ?? new List<string>(), save.MainHand, save.OffHand);
        }
        else if (save.Weapons is { Count: > 0 } owned)
        {
            _loadout = NewLoadout(owned, save.MainHand ?? Hero.MainHand?.Id, save.OffHand);
        }
    }

    private string FamilyOf(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) ? card.Family : string.Empty;

    /// <summary>Le feu de camp accepte-t-il cette carte dans le deck ? (Renvoie le motif du refus.)</summary>
    private string? CanAddToDeck(string cardId)
    {
        string family = FamilyOf(cardId);
        if (_loadout.IsDead(family))
        {
            return "Cette carte vient d'une arme que tu ne portes pas.";
        }

        return _loadout.CanAddToDeck(family, _progress.Deck.Select(FamilyOf))
            ? null
            : $"Avec un objet en main gauche, ton arme ne fournit que {Loadout.MainHandCardsWithOffHand} cartes au deck.";
    }

    /// <summary>En lieu sûr, le deck se recompose : les cartes mortes (ou en trop avec un bouclier) en sortent.</summary>
    private void PruneDeck()
    {
        IReadOnlyList<string> pruned = _loadout.Prune(_progress.Deck.ToList(), FamilyOf);
        if (pruned.Count != _progress.Deck.Count && _progress.TrySetDeck(pruned.ToList()))
        {
            Log.Info(LogCategory, $"Deck recomposé pour l'équipement : {string.Join(", ", pruned)}.");
        }
    }

    /// <summary>Porte une arme possédée ; renvoie le message à afficher.</summary>
    private string EquipWeapon(string weaponId)
    {
        if (_combat is not null || !_loadout.Equip(weaponId))
        {
            return "Impossible de porter cela maintenant (l'arme portée se tient à deux mains).";
        }

        ShowHeldItems();
        SaveNow();
        WeaponResource weapon = _weaponsById[weaponId];
        int dead = _progress.Deck.Count(id => _loadout.IsDead(FamilyOf(id)));
        return dead > 0
            ? $"Tu portes : {weapon.Name}. {dead} carte(s) du deck sont mortes jusqu'à ta prochaine halte au feu de camp."
            : $"Tu portes : {weapon.Name}.";
    }

    /// <summary>Range l'objet de la main gauche.</summary>
    private string UnequipOffHand()
    {
        if (!_loadout.Unequip(EquipSlot.OffHand))
        {
            return "Rien à ranger.";
        }

        ShowHeldItems();
        SaveNow();
        return "Main gauche libérée.";
    }

    /// <summary>Achète une arme au marchand : ses cartes rejoignent la collection.</summary>
    private string? BuyWeapon(string weaponId)
    {
        if (!_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) || _loadout.Owned.Contains(weaponId)
            || Market.Stock(WeaponGood(weaponId)) < 1 || !_purse.TrySpend(Market.Price(WeaponGood(weaponId), weapon.BuyPrice)))
        {
            return null;
        }

        Market.Bought(WeaponGood(weaponId), 1);
        GainWeapon(weapon);
        Log.Info(LogCategory, $"Arme achetée : {weaponId}.");
        SaveNow();
        return $"{weapon.Name} acheté(e). Porte-le depuis le sac (touche {InputActions.KeyOf(InputActions.Bag)}), puis compose ton deck au feu de camp.";
    }

    /// <summary>L'arme et ses cartes rejoignent ce que possède le héros.</summary>
    private void GainWeapon(WeaponResource weapon)
    {
        _loadout.Acquire(weapon.Id);
        // Une arme n'apprend pas la magie : elle porte seulement plus loin celle qu'on a déjà.
        foreach (CardResource card in weapon.Cards.Where(c => !c.IsMagic))
        {
            _progress.TryAddToCollection(card.Id);
        }
    }

    /// <summary>Ce que le héros tient : puissance, magie et critiques des deux mains s'ajoutent.</summary>
    private IEnumerable<WeaponResource> Held => new[] { _loadout.MainHand, _loadout.OffHand }
        .OfType<WeaponDefinition>()
        .Where(w => _weaponsById.ContainsKey(w.Id))
        .Select(w => _weaponsById[w.Id]);

    /// <summary>Cartes hybrides débloquées par ce combat (§6) ; elles rejoignent la collection.</summary>
    private IEnumerable<string> UnlockHybrids()
    {
        foreach (string id in Hybrids.Unlocked(_hybrids, _progress, FamilyOf))
        {
            if (_progress.TryAddToCollection(id))
            {
                yield return $"NOUVELLE CARTE HYBRIDE : {CardName(id)}. Place-la dans ton deck au feu de camp.";
            }
        }
    }

    /// <summary>Enchaînements connus en combat : ceux des armes en main, débloqués (§7.11).</summary>
    private List<ComboResource> HeroCombos() => new[] { _loadout.MainHand, _loadout.OffHand }
        .OfType<WeaponDefinition>()
        .Where(w => _weaponsById.ContainsKey(w.Id))
        .SelectMany(w => _weaponsById[w.Id].Combos)
        .Where(c => c.ToDefinition().IsUnlocked(_progress.CardLevel))
        .Distinct()
        .ToList();

    /// <summary>Tous les enchaînements des armes en main, y compris ceux qui demandent encore quelque chose.</summary>
    private IReadOnlyList<ComboLine> ComboLines()
    {
        var lines = new List<ComboLine>();
        foreach (ComboResource combo in new[] { _loadout.MainHand, _loadout.OffHand }.OfType<WeaponDefinition>().Where(w => _weaponsById.ContainsKey(w.Id)).SelectMany(w => _weaponsById[w.Id].Combos).Distinct())
        {
            List<string> absent = combo.Sequence.Where(c => !_progress.Deck.Contains(c.Id)).Select(c => c.Name).Distinct().ToList();
            string? missing = !combo.ToDefinition().IsUnlocked(_progress.CardLevel)
                ? $"Se débloque avec « {combo.UnlockCard?.Name} » au niveau {System.Math.Max(1, combo.UnlockLevel)}."
                : absent.Count > 0 ? $"Pas dans ton deck : {string.Join(", ", absent)}." : null;
            lines.Add(new ComboLine(combo.Name, combo.Description, combo.Sequence.Select(c => (c.Name, (Texture2D?)c.Illustration)).ToList(), combo.Damage, combo.PerfectDamage, missing, combo.Hidden && !_progress.DiscoveredCombos.Contains(combo.Id)));
        }

        return lines;
    }

    /// <summary>Accroche aux mains du héros les modèles de l'équipement porté.</summary>
    private void ShowHeldItems()
    {
        _heroView.SetHeldItems(WornItems());
        _ = TakePortrait();
    }

    private IEnumerable<HeldItemResource> WornItems()
        => new[] { _loadout.MainHand, _loadout.OffHand }
            .Select(w => w is not null && _weaponsById.TryGetValue(w.Id, out WeaponResource? data) ? data.Look : null)
            .OfType<HeldItemResource>();
}
