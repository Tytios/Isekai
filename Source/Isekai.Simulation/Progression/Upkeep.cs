using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>État d'une arme ou d'une pièce de tenue.</summary>
public enum Condition
{
    /// <summary>Rien à signaler.</summary>
    Good,

    /// <summary>Moins d'un quart de sa solidité : elle commence à le faire sentir.</summary>
    Worn,

    /// <summary>Au bout du rouleau. Elle ne casse jamais, mais elle ne vaut presque plus rien.</summary>
    Spent,
}

/// <summary>
/// L'usure de l'équipement. Elle se compte par identifiant : le héros ne possède qu'une arme de chaque sorte.
/// </summary>
/// <remarks>
/// L'usure ne détruit jamais rien : perdre une arme au milieu d'un donjon punirait sans rien apporter. Elle donne une
/// raison de passer chez le forgeron et de ramasser l'arme d'un vaincu.
/// </remarks>
public sealed class Upkeep
{
    /// <summary>Part de solidité sous laquelle l'objet est usé.</summary>
    public const float WornBelow = 0.25f;

    /// <summary>Dégâts perdus par une arme usée, puis par une arme au bout du rouleau.</summary>
    public const int WornPenalty = 1;
    public const int SpentPenalty = 2;

    private readonly SortedDictionary<string, int> _wear = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _handled = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _perfect = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _fine = new(StringComparer.Ordinal);

    /// <param name="wear">Usure sauvegardée, par objet.</param>
    /// <param name="handled">Cartes jouées avec chaque arme de fortune.</param>
    /// <param name="perfect">Pièces martelées sans un faux coup.</param>
    /// <param name="fine">Pièces martelées avec un seul faux coup.</param>
    public Upkeep(IEnumerable<KeyValuePair<string, int>>? wear = null, IEnumerable<KeyValuePair<string, int>>? handled = null, IEnumerable<string>? perfect = null, IEnumerable<string>? fine = null)
    {
        _fine.UnionWith(fine ?? Enumerable.Empty<string>());
        _perfect.UnionWith(perfect ?? Enumerable.Empty<string>());
        foreach ((string id, int times) in handled ?? Enumerable.Empty<KeyValuePair<string, int>>())
        {
            _handled[id] = Math.Max(0, times);
        }

        foreach ((string id, int points) in wear ?? Enumerable.Empty<KeyValuePair<string, int>>())
        {
            if (points > 0)
            {
                _wear[id] = points;
            }
        }
    }

    /// <summary>Points d'usure, par objet (rien : comme neuf).</summary>
    public IReadOnlyDictionary<string, int> Wear => _wear;

    /// <summary>Cartes jouées avec chaque arme qu'on apprend à améliorer : à force de s'en servir, on sait où elle pèche.</summary>
    public IReadOnlyDictionary<string, int> Handled => _handled;

    /// <summary>Les pièces parfaites du héros : elles tiennent plus longtemps.</summary>
    public IReadOnlyCollection<string> Perfect => _perfect;

    public bool IsPerfect(string id) => _perfect.Contains(id);

    /// <summary>Les belles pièces : un seul faux coup.</summary>
    public IReadOnlyCollection<string> Fine => _fine;

    public bool IsFine(string id) => _fine.Contains(id);

    /// <summary>Le héros vient de la forger lui-même. Elle est neuve ; elle ne perd jamais une qualité déjà acquise.</summary>
    /// <param name="id">La pièce.</param>
    /// <param name="good">Coups justes (voir <see cref="Town.HammerWork"/>).</param>
    public void Forged(string id, int good)
    {
        _wear.Remove(id);
        if (good >= Town.HammerWork.Blows)
        {
            _fine.Remove(id);
            _perfect.Add(id);
        }
        else if (good >= Town.HammerWork.FineBlows && !_perfect.Contains(id))
        {
            _fine.Add(id);
        }
    }

    /// <summary>Solidité neuve, avec ce que gagne une belle pièce.</summary>
    public int Solidity(string id, int durability) => (int)Math.Round(durability * (_perfect.Contains(id) ? Town.HammerWork.PerfectSolidity : _fine.Contains(id) ? Town.HammerWork.FineSolidity : 1.0));

    public void Handle(string id) => _handled[id] = _handled.GetValueOrDefault(id) + 1;

    /// <summary>Solidité restante. Un objet de solidité nulle ne s'use pas.</summary>
    public int Left(string id, int durability) => Math.Max(0, durability - _wear.GetValueOrDefault(id));

    /// <summary>Part de solidité restante, de 0 à 1.</summary>
    public float Ratio(string id, int durability) => durability <= 0 ? 1f : (float)Left(id, durability) / durability;

    public Condition ConditionOf(string id, int durability) => Ratio(id, durability) switch
    {
        <= 0f => Condition.Spent,
        < WornBelow => Condition.Worn,
        _ => Condition.Good,
    };

    /// <summary>Dégâts que l'usure retire à une arme.</summary>
    public int PowerPenalty(string id, int durability) => ConditionOf(id, durability) switch
    {
        Condition.Spent => SpentPenalty,
        Condition.Worn => WornPenalty,
        _ => 0,
    };

    /// <summary>Use un objet ; dit s'il vient de changer d'état.</summary>
    public bool Use(string id, int durability, int points)
    {
        if (durability <= 0 || points <= 0)
        {
            return false;
        }

        Condition before = ConditionOf(id, durability);
        _wear[id] = Math.Min(durability, _wear.GetValueOrDefault(id) + points);
        return ConditionOf(id, durability) != before;
    }

    /// <summary>Rend une part de sa solidité à un objet (1 : tout), sans dépasser <c>upTo</c>. Faux s'il n'en avait pas besoin.</summary>
    public bool Mend(string id, int durability, float share = 1f, float upTo = 1f)
    {
        if (!_wear.TryGetValue(id, out int wear))
        {
            return false;
        }

        int least = (int)MathF.Round(durability * (1f - upTo));
        if (wear <= least)
        {
            return false;
        }

        int left = Math.Max(least, share >= 1f ? 0 : wear - Math.Max(1, (int)MathF.Ceiling(durability * share)));
        if (left > 0)
        {
            _wear[id] = left;
        }
        else
        {
            _wear.Remove(id);
        }

        return true;
    }

    /// <summary>L'objet n'est plus à nous : le prochain sera neuf.</summary>
    public void Forget(string id)
    {
        _wear.Remove(id);
        _handled.Remove(id);
        _perfect.Remove(id);
        _fine.Remove(id);
    }

    /// <summary>Prix de la réparation, selon ce qu'elle rend (0 : rien à y gagner).</summary>
    /// <param name="id">L'objet.</param>
    /// <param name="durability">Sa solidité neuve.</param>
    /// <param name="fullPrice">Prix d'une remise à neuf depuis le bout du rouleau.</param>
    /// <param name="upTo">Jusqu'où l'artisan sait aller : 1, comme neuf.</param>
    public int RepairPrice(string id, int durability, int fullPrice, float upTo = 1f)
    {
        float gain = durability <= 0 || !_wear.ContainsKey(id) ? 0f : upTo - Ratio(id, durability);
        return gain <= 0.001f ? 0 : Math.Max(1, (int)MathF.Ceiling((fullPrice * gain) - 0.01f));
    }

    /// <summary>Ce qu'une pièce de tenue apporte encore : au bout du rouleau, la moitié.</summary>
    /// <remarks>Les poches d'une ceinture restent des poches.</remarks>
    public GearStats Effective(GearDefinition piece, int durability)
        => ConditionOf(piece.ItemId, durability) != Condition.Spent ? (IsPerfect(piece.ItemId) ? piece.Stats with { MaxHp = piece.Stats.MaxHp + Town.HammerWork.PerfectHp } : piece.Stats) : piece.Stats with
        {
            MaxHp = piece.Stats.MaxHp / 2,
            Armor = piece.Stats.Armor / 2,
            Power = piece.Stats.Power / 2,
            DecisionPoints = piece.Stats.DecisionPoints / 2,
            Speed = piece.Stats.Speed / 2,
        };
}
