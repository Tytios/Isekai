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
/// Le surplus revient doucement vers zéro (<see cref="Relax"/>) : le village consomme, des
/// marchands passent. Inonder le marché de peaux de loup fait chuter leur prix un moment, puis il remonte.
/// </para>
/// <para>
/// Un village garde d'habitude une <b>réserve</b> de ce qu'il fait ou utilise. Pour ces marchandises, le
/// stock est la réserve plus le surplus, et le prix monte jusqu'à ×1,9 quand il n'en reste plus.
/// </para>
/// </remarks>
public sealed class Market
{
    public const double StepPerUnit = 0.06;
    public const double MinFactor = 0.4;
    public const double MaxFactor = 2.0;

    /// <summary>Temps (s) pour que le surplus soit divisé par e : deux jours du monde.</summary>
    /// <remarks>Plus court, un voyageur trouverait à l'arrivée le même prix qu'au départ : le transport ne servirait à rien.</remarks>
    public const double RelaxSeconds = 2400;

    /// <summary>Prix quand il ne reste plus rien d'une marchandise que le village a d'habitude.</summary>
    public const double EmptyFactor = 1.9;

    private readonly Dictionary<string, double> _surplus;
    private readonly IReadOnlyDictionary<string, double> _local;
    private readonly IReadOnlyDictionary<string, double> _normal;

    /// <param name="surplus">Surplus et manques (sauvegarde).</param>
    /// <param name="local">Ce qui est toujours cher ou bon marché ici : on ne vend pas de pierre à des mineurs.</param>
    /// <param name="normal">Réserve habituelle, par marchandise.</param>
    public Market(IReadOnlyDictionary<string, double>? surplus = null, IReadOnlyDictionary<string, double>? local = null, IReadOnlyDictionary<string, double>? normal = null)
    {
        _normal = normal ?? new Dictionary<string, double>();
        _local = local ?? new Dictionary<string, double>();
        _surplus = surplus?.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal) ?? new Dictionary<string, double>(StringComparer.Ordinal);
    }

    /// <summary>Surplus par objet (sauvegarde).</summary>
    public IReadOnlyDictionary<string, double> Surplus => _surplus;

    /// <summary>Facteur appliqué au prix de base de l'objet.</summary>
    public double Factor(string itemId) => Scarcity(itemId) * _local.GetValueOrDefault(itemId, 1.0);

    /// <summary>L'offre et la demande seules, sans les prix habituels du village.</summary>
    public double Scarcity(string itemId) => ScarcityAt(itemId, _surplus.GetValueOrDefault(itemId));

    private double ScarcityAt(string itemId, double surplus)
    {
        double normal = _normal.GetValueOrDefault(itemId);
        double step = surplus < 0 && normal > 0 ? (EmptyFactor - 1.0) / normal : StepPerUnit;
        return Math.Clamp(1.0 - (step * surplus), MinFactor, MaxFactor);
    }

    /// <summary>Marchandises que le village a d'habitude.</summary>
    public IReadOnlyDictionary<string, double> Normal => _normal;

    /// <summary>Ce qu'il en reste à vendre.</summary>
    public int Stock(string itemId) => (int)Math.Floor(Math.Max(0, Exact(itemId)) + 0.001);

    /// <summary>La même chose, sans arrondir : une demi-miche compte pour demain.</summary>
    public double Exact(string itemId) => _normal.GetValueOrDefault(itemId) + _surplus.GetValueOrDefault(itemId);

    /// <summary>Tout ce qui a un stock, ou devrait en avoir un.</summary>
    public IEnumerable<string> Goods => _normal.Keys.Union(_surplus.Keys).Order(StringComparer.Ordinal);

    /// <summary>Le village fait ou consomme une marchandise ; le stock ne passe jamais sous zéro.</summary>
    /// <returns>Ce qui a vraiment changé.</returns>
    public double Flow(string itemId, double amount)
    {
        double change = Math.Max(amount, -Math.Max(0, Exact(itemId)));
        _surplus[itemId] = _surplus.GetValueOrDefault(itemId) + change;
        return change;
    }

    /// <summary>
    /// Ce que le marchand paie pour <paramref name="count"/> exemplaires. Chacun est payé au prix qu'il aura une
    /// fois sur l'étal, et fait baisser celui du suivant : racheter ce qu'on vient de vendre coûte toujours plus.
    /// </summary>
    /// <param name="itemId">Objet vendu.</param>
    /// <param name="basePrice">Sa valeur.</param>
    /// <param name="count">Quantité.</param>
    /// <param name="bonus">
    /// Ce qu'un spécialiste paie en plus (<see cref="Trader.ExpertBonus"/>), arrondi en dessous pour chaque
    /// exemplaire : sur la petite monnaie, il n'y a rien à gagner à faire l'aller-retour.
    /// </param>
    public int SaleValue(string itemId, int basePrice, int count, double bonus = 1.0)
        => Enumerable.Range(0, Math.Max(0, count)).Sum(i => (int)Math.Floor((PriceAt(itemId, basePrice, _surplus.GetValueOrDefault(itemId) + i + 1) * bonus) + 1e-9));

    /// <summary>Ce que coûtent <paramref name="count"/> exemplaires : chacun, en partant, fait monter le prix du suivant.</summary>
    public int PurchaseValue(string itemId, int basePrice, int count)
        => Enumerable.Range(0, Math.Max(0, count)).Sum(i => PriceAt(itemId, basePrice, _surplus.GetValueOrDefault(itemId) - i));

    /// <summary>Prix courant (au moins 1 si le prix de base est positif).</summary>
    public int Price(string itemId, int basePrice) => PriceAt(itemId, basePrice, _surplus.GetValueOrDefault(itemId));

    private int PriceAt(string itemId, int basePrice, double surplus)
        => basePrice <= 0 ? 0 : Math.Max(1, (int)Math.Round(basePrice * ScarcityAt(itemId, surplus) * _local.GetValueOrDefault(itemId, 1.0), MidpointRounding.AwayFromZero));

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
