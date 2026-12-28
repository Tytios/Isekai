using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Progression;

/// <summary>Type de pièce d'équipement (hors armes, voir <see cref="Loadout"/>).</summary>
public enum GearKind
{
    None,
    Hat,
    Necklace,
    Earring,
    Chest,
    Gloves,
    Belt,
    Pants,
    Boots,
}

/// <summary>Emplacement porté. Les boucles d'oreilles en ont deux.</summary>
public enum WornSlot
{
    Hat,
    Necklace,
    LeftEar,
    RightEar,
    Chest,
    Gloves,
    Belt,
    Pants,
    Boots,
}

/// <summary>Ce qu'apporte une pièce (ou toute la tenue).</summary>
/// <param name="MaxHp">PV maximum en plus.</param>
/// <param name="Armor">Dégâts retirés à chaque coup reçu (jamais sous 1).</param>
/// <param name="Power">Dégâts ajoutés à chaque attaque.</param>
/// <param name="DecisionPoints">PD en plus par tour.</param>
/// <param name="Speed">Vitesse de marche en plus, en pour cent.</param>
/// <param name="BeltSlots">Emplacements d'utilitaires : autant de cartes de consommables en combat.</param>
public sealed record GearStats(int MaxHp = 0, int Armor = 0, int Power = 0, int DecisionPoints = 0, int Speed = 0, int BeltSlots = 0)
{
    public static GearStats operator +(GearStats a, GearStats b)
        => new(a.MaxHp + b.MaxHp, a.Armor + b.Armor, a.Power + b.Power, a.DecisionPoints + b.DecisionPoints, a.Speed + b.Speed, a.BeltSlots + b.BeltSlots);
}

/// <summary>Ce qu'une pièce rare change à la façon de se battre (§7.19) ; les règles sont dans <see cref="Perks"/>.</summary>
/// <remarks>Le numéro est écrit dans les données : une valeur nouvelle s'ajoute à la fin.</remarks>
public enum GearKnack
{
    None,
    Stride,
    Ease,
    Spare,
    Grudge,
    Thorns,
    Patience,
    Pact,
    Chase,
    Rooted,
    Shell,
    Spark,
    Press,
}

/// <summary>Une pièce d'équipement (données de l'objet du même identifiant).</summary>
/// <param name="ItemId">L'objet.</param>
/// <param name="Kind">Où elle se porte.</param>
/// <param name="Stats">Ce qu'elle apporte en chiffres.</param>
/// <param name="Knack">Ce qu'elle change au combat (pièces rares).</param>
/// <param name="Amount">De combien.</param>
public sealed record GearDefinition(string ItemId, GearKind Kind, GearStats Stats, GearKnack Knack = GearKnack.None, int Amount = 0);

/// <summary>
/// La tenue du héros et ce qu'il accroche à sa ceinture. Une pièce portée quitte le sac ; un
/// consommable à la ceinture, lui, y reste : la ceinture dit seulement lequel sortir en combat.
/// </summary>
public sealed class Outfit
{
    private readonly IReadOnlyDictionary<string, GearDefinition> _known;
    private readonly SortedDictionary<WornSlot, string> _worn = new();
    private readonly List<string?> _belt = new();

    /// <param name="known">Toutes les pièces du jeu, par identifiant d'objet.</param>
    /// <param name="worn">Pièces portées (sauvegarde) ; une pièce inconnue est ignorée.</param>
    /// <param name="belt">Consommables accrochés, dans l'ordre (sauvegarde).</param>
    public Outfit(IReadOnlyDictionary<string, GearDefinition> known, IEnumerable<KeyValuePair<WornSlot, string>>? worn = null, IEnumerable<string?>? belt = null)
    {
        _known = known;
        foreach ((WornSlot slot, string id) in worn ?? Enumerable.Empty<KeyValuePair<WornSlot, string>>())
        {
            if (known.TryGetValue(id, out GearDefinition? piece) && SlotsFor(piece.Kind).Contains(slot))
            {
                _worn[slot] = id;
            }
        }

        _belt.AddRange(belt ?? Enumerable.Empty<string?>());
        FitBelt();
    }

    public IReadOnlyDictionary<WornSlot, string> Worn => _worn;

    /// <summary>Une pièce a été mise ou retirée : le héros se rhabille à l'écran.</summary>
    public event Action? Changed;

    /// <summary>Un élément par emplacement de la ceinture portée (<c>null</c> : libre).</summary>
    public IReadOnlyList<string?> Belt => _belt;

    /// <summary>Ce qu'une pièce apporte vraiment, selon son état (par défaut : tout).</summary>
    public Func<GearDefinition, GearStats> Effective { get; set; } = piece => piece.Stats;

    public GearStats Stats => _worn.Values.Select(id => Effective(_known[id])).Aggregate(new GearStats(), (a, b) => a + b);

    /// <summary>Une pièce est-elle en état de servir ? Au bout du rouleau, elle perd son tour particulier.</summary>
    public Func<GearDefinition, bool> Works { get; set; } = _ => true;

    /// <summary>Ajoute aux compétences apprises ce que les pièces rares portées permettent.</summary>
    public Perks PerksWith(Perks learned)
    {
        foreach (GearDefinition piece in _worn.Values.Select(id => _known[id]).Where(p => p.Knack != GearKnack.None && Works(p)))
        {
            int more = piece.Amount;
            learned = piece.Knack switch
            {
                GearKnack.Stride => learned with { Stride = learned.Stride + more },
                GearKnack.Ease => learned with { Ease = learned.Ease + more },
                GearKnack.Spare => learned with { Spare = learned.Spare + more },
                GearKnack.Grudge => learned with { Grudge = learned.Grudge + more },
                GearKnack.Thorns => learned with { Thorns = learned.Thorns + more },
                GearKnack.Patience => learned with { Patience = learned.Patience + more },
                GearKnack.Pact => learned with { Pact = learned.Pact + more },
                GearKnack.Chase => learned with { Chase = learned.Chase + more },
                GearKnack.Rooted => learned with { Rooted = learned.Rooted + more },
                GearKnack.Shell => learned with { Shell = more },
                GearKnack.Spark => learned with { Spark = learned.Spark + more },
                GearKnack.Press => learned with { Press = learned.Press + more },
                _ => learned,
            };
        }

        return learned;
    }

    public static IReadOnlyList<WornSlot> SlotsFor(GearKind kind) => kind switch
    {
        GearKind.Hat => new[] { WornSlot.Hat },
        GearKind.Necklace => new[] { WornSlot.Necklace },
        GearKind.Earring => new[] { WornSlot.LeftEar, WornSlot.RightEar },
        GearKind.Chest => new[] { WornSlot.Chest },
        GearKind.Gloves => new[] { WornSlot.Gloves },
        GearKind.Belt => new[] { WornSlot.Belt },
        GearKind.Pants => new[] { WornSlot.Pants },
        GearKind.Boots => new[] { WornSlot.Boots },
        _ => Array.Empty<WornSlot>(),
    };

    /// <summary>Porte une pièce du sac ; celle qu'elle remplace y retourne. Une boucle va d'abord à l'oreille libre.</summary>
    public bool Equip(string itemId, Inventory inventory)
    {
        if (!_known.TryGetValue(itemId, out GearDefinition? piece) || SlotsFor(piece.Kind) is not { Count: > 0 } slots || !inventory.TryRemove(itemId, 1))
        {
            return false;
        }

        WornSlot slot = slots.Where(s => !_worn.ContainsKey(s)).Append(slots[0]).First();
        if (_worn.TryGetValue(slot, out string? old))
        {
            inventory.Add(old, 1);
        }

        _worn[slot] = itemId;
        FitBelt();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Range une pièce portée dans le sac.</summary>
    public bool Unequip(WornSlot slot, Inventory inventory)
    {
        if (!_worn.Remove(slot, out string? id))
        {
            return false;
        }

        inventory.Add(id, 1);
        FitBelt();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Accroche un consommable au premier emplacement libre (sinon au premier).</summary>
    public bool Attach(string itemId)
    {
        if (_belt.Count == 0)
        {
            return false;
        }

        int free = _belt.IndexOf(null);
        _belt[Math.Max(0, free)] = itemId;
        return true;
    }

    /// <summary>Décroche un objet partout où il pend (le sac n'en a plus).</summary>
    public void DetachAll(string itemId)
    {
        for (int i = 0; i < _belt.Count; i++)
        {
            _belt[i] = _belt[i] == itemId ? null : _belt[i];
        }
    }

    public void Detach(int index)
    {
        if (index >= 0 && index < _belt.Count)
        {
            _belt[index] = null;
        }
    }

    /// <summary>
    /// Consommables disponibles pour un combat : un par emplacement, dans la limite de ce que
    /// contient le sac (deux emplacements de potion et une seule potion → une seule carte).
    /// </summary>
    public IReadOnlyList<string> ReadyForCombat(Inventory inventory)
    {
        var ready = new List<string>();
        foreach (string id in _belt.OfType<string>())
        {
            if (ready.Count(r => r == id) < inventory.Count(id))
            {
                ready.Add(id);
            }
        }

        return ready;
    }

    /// <summary>Une ceinture plus petite laisse tomber les derniers emplacements.</summary>
    private void FitBelt()
    {
        int slots = Stats.BeltSlots;
        while (_belt.Count > slots)
        {
            _belt.RemoveAt(_belt.Count - 1);
        }

        while (_belt.Count < slots)
        {
            _belt.Add(null);
        }
    }
}
