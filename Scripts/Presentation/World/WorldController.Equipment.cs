using System.Collections.Generic;
using System.Linq;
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
        IEnumerable<WeaponResource> known = Hero.Weapons.Concat(Village?.WeaponStock ?? new Godot.Collections.Array<WeaponResource>());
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
        if (save.Weapons is { Count: > 0 } owned)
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
            : $"Avec un bouclier, ton arme ne fournit que {Loadout.MainHandCardsWithOffHand} cartes au deck.";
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
            return "Impossible de porter cela maintenant (un arc se tient à deux mains).";
        }

        ShowHeldItems();
        SaveNow();
        WeaponResource weapon = _weaponsById[weaponId];
        int dead = _progress.Deck.Count(id => _loadout.IsDead(FamilyOf(id)));
        return dead > 0
            ? $"Tu portes : {weapon.Name}. {dead} carte(s) du deck sont mortes jusqu'à ta prochaine halte au feu de camp."
            : $"Tu portes : {weapon.Name}.";
    }

    /// <summary>Armes possédées, pour le sac.</summary>
    private IReadOnlyList<BagWeapon> BagWeapons()
        => _loadout.OwnedWeapons
            .Where(w => _weaponsById.ContainsKey(w.Id))
            .Select(w => new BagWeapon(w.Id, w.Name, _weaponsById[w.Id].Description, _weaponsById[w.Id].Icon, w == _loadout.MainHand || w == _loadout.OffHand, w.Slot == EquipSlot.OffHand))
            .ToList();

    /// <summary>Range le bouclier.</summary>
    private string UnequipOffHand()
    {
        if (!_loadout.Unequip(EquipSlot.OffHand))
        {
            return "Rien à ranger.";
        }

        ShowHeldItems();
        SaveNow();
        return "Bouclier rangé.";
    }

    /// <summary>Achète une arme au marchand : ses cartes rejoignent la collection.</summary>
    private string? BuyWeapon(string weaponId)
    {
        if (!_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) || _loadout.Owned.Contains(weaponId) || !_purse.TrySpend(weapon.BuyPrice))
        {
            return null;
        }

        _loadout.Acquire(weaponId);
        foreach (CardResource card in weapon.Cards)
        {
            _progress.TryAddToCollection(card.Id);
        }

        Log.Info(LogCategory, $"Arme achetée : {weaponId}.");
        SaveNow();
        return $"{weapon.Name} acheté(e). Porte-le depuis le sac (touche I), puis compose ton deck au feu de camp.";
    }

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

    /// <summary>Accroche aux mains du héros les modèles de l'équipement porté.</summary>
    private void ShowHeldItems()
    {
        var held = new List<(Godot.PackedScene Model, string Bone)>();
        foreach (WeaponDefinition? weapon in new[] { _loadout.MainHand, _loadout.OffHand })
        {
            if (weapon is not null && _weaponsById.TryGetValue(weapon.Id, out WeaponResource? data) && data.Model is { } model)
            {
                held.Add((model, data.Bone));
            }
        }

        _heroView.SetHeldItems(held);
    }
}
