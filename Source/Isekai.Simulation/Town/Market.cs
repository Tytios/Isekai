using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>
/// Marché du village : les prix suivent l'offre et la demande (demande de l'auteur du 14/12/2026).
/// </summary>
/// <remarks>
/// <para>
/// Pour chaque objet, le marché tient un <b>surplus</b> : il monte quand on vend au marchand (le
/// héros ou les aventuriers qui écoulent leur butin), il baisse quand on achète. Le prix est le
/// prix de base multiplié par un facteur : −6 % par unité de surplus, +6 % par unité de manque,
/// borné entre ×0,4 et ×2.
/// </para>
/// <para>
/// Le surplus revient doucement vers zéro (<see cref="Relax"/>, demi-vie ≈ 7 minutes de jeu) :
/// le village consomme, des caravanes passent. Inonder le marché de peaux de loup fait chuter
/// leur prix un moment, puis il remonte.
/// </para>
/// </remarks>
public sealed class Market
{
    public const double StepPerUnit = 0.06;
    public const double MinFactor = 0.4;
    public const double MaxFactor = 2.0;

    /// <summary>Temps (s) pour que le surplus soit divisé par e (≈ 7 min de demi-vie).</summary>
    public const double RelaxSeconds = 600;

    private readonly Dictionary<string, double> _surplus;
    private readonly IReadOnlyDictionary<string, double> _local;

    /// <param name="surplus">Surplus et manques (sauvegarde).</param>
    /// <param name="local">Ce qui est toujours cher ou bon marché ici : on ne vend pas de pierre à des mineurs.</param>
    public Market(IReadOnlyDictionary<string, double>? surplus = null, IReadOnlyDictionary<string, double>? local = null)
    {
        _local = local ?? new Dictionary<string, double>();
        _surplus = surplus?.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal) ?? new Dictionary<string, double>(StringComparer.Ordinal);
    }

    /// <summary>Surplus par objet (sauvegarde).</summary>
    public IReadOnlyDictionary<string, double> Surplus => _surplus;

    /// <summary>Facteur appliqué au prix de base de l'objet.</summary>
    public double Factor(string itemId) => Scarcity(itemId) * _local.GetValueOrDefault(itemId, 1.0);

    /// <summary>L'offre et la demande seules, sans les prix habituels du village.</summary>
    public double Scarcity(string itemId)
        => Math.Clamp(1.0 - StepPerUnit * _surplus.GetValueOrDefault(itemId), MinFactor, MaxFactor);

    /// <summary>Prix courant (au moins 1 si le prix de base est positif).</summary>
    public int Price(string itemId, int basePrice)
        => basePrice <= 0 ? 0 : Math.Max(1, (int)Math.Round(basePrice * Factor(itemId), MidpointRounding.AwayFromZero));

    /// <summary>Des objets ont été vendus au marchand : l'offre augmente.</summary>
    public void Sold(string itemId, int count) => _surplus[itemId] = _surplus.GetValueOrDefault(itemId) + Math.Max(0, count);

    /// <summary>Des objets ont été achetés au marchand (ou demandés par le village) : ils se raréfient.</summary>
    public void Bought(string itemId, int count) => _surplus[itemId] = _surplus.GetValueOrDefault(itemId) - Math.Max(0, count);

    /// <summary>Le temps passe : surplus et manques se résorbent.</summary>
    public void Relax(double seconds)
    {
        double keep = Math.Exp(-Math.Max(0, seconds) / RelaxSeconds);
        foreach (string id in _surplus.Keys.ToList())
        {
            double value = _surplus[id] * keep;
            if (Math.Abs(value) < 0.05)
            {
                _surplus.Remove(id);
            }
            else
            {
                _surplus[id] = value;
            }
        }
    }
}
