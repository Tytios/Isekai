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
/// <param name="Level">Niveau du héros demandé pour la porter.</param>
public sealed record GearDefinition(string ItemId, GearKind Kind, GearStats Stats, GearKnack Knack = GearKnack.None, int Amount = 0, int Level = 1);

/// <summary>Ce qu'un ensemble apporte à partir d'un certain nombre de pièces portées.</summary>
public sealed record GearSetBonus(int Pieces, GearStats Stats, GearKnack Knack = GearKnack.None, int Amount = 0);

/// <summary>Des pièces faites pour aller ensemble (§7.19 bis). Deux emplacements restent libres : de quoi garder une pièce rare.</summary>
public sealed record GearSet(string Id, IReadOnlyList<string> Pieces, IReadOnlyList<GearSetBonus> Bonuses);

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

    public GearStats Stats => _worn.Values.Select(id => Effective(_known[id])).Concat(ActiveBonuses.Select(b => b.Stats)).Aggregate(new GearStats(), (a, b) => a + b);

    /// <summary>Tous les ensembles du jeu.</summary>
    public IReadOnlyList<GearSet> Sets { get; set; } = Array.Empty<GearSet>();

    /// <summary>Niveau du héros : une pièce trop forte pour lui reste au sac (par défaut : aucune limite).</summary>
    public Func<int> HeroLevel { get; set; } = () => int.MaxValue;

    public bool CanWear(string itemId) => _known.TryGetValue(itemId, out GearDefinition? piece) && piece.Level <= HeroLevel();

    /// <summary>Pièces de cet ensemble portées et en état de servir.</summary>
    public int CountOf(GearSet set) => _worn.Values.Count(id => set.Pieces.Contains(id) && Works(_known[id]));

    private IEnumerable<GearSetBonus> ActiveBonuses => Sets.SelectMany(set => set.Bonuses.Where(b => CountOf(set) >= b.Pieces));

    /// <summary>Une pièce est-elle en état de servir ? Au bout du rouleau, elle perd son tour particulier.</summary>
    public Func<GearDefinition, bool> Works { get; set; } = _ => true;

    /// <summary>Ajoute aux compétences apprises ce que les pièces rares et les ensembles portés permettent.</summary>
    public Perks PerksWith(Perks learned)
        => _worn.Values.Select(id => _known[id]).Where(Works).Select(p => (p.Knack, p.Amount))
            .Concat(ActiveBonuses.Select(b => (b.Knack, b.Amount)))
            .Aggregate(learned, (perks, more) => Add(perks, more.Knack, more.Amount));

    private static Perks Add(Perks perks, GearKnack knack, int more) => knack switch
    {
        GearKnack.Stride => perks with { Stride = perks.Stride + more },
        GearKnack.Ease => perks with { Ease = perks.Ease + more },
        GearKnack.Spare => perks with { Spare = perks.Spare + more },
        GearKnack.Grudge => perks with { Grudge = perks.Grudge + more },
        GearKnack.Thorns => perks with { Thorns = perks.Thorns + more },
        GearKnack.Patience => perks with { Patience = perks.Patience + more },
        GearKnack.Pact => perks with { Pact = perks.Pact + more },
        GearKnack.Chase => perks with { Chase = perks.Chase + more },
        GearKnack.Rooted => perks with { Rooted = perks.Rooted + more },
        GearKnack.Shell => perks with { Shell = more },
        GearKnack.Spark => perks with { Spark = perks.Spark + more },
        GearKnack.Press => perks with { Press = perks.Press + more },
        _ => perks,
    };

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
        if (!CanWear(itemId) || !_known.TryGetValue(itemId, out GearDefinition? piece) || SlotsFor(piece.Kind) is not { Count: > 0 } slots || !inventory.TryRemove(itemId, 1))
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
