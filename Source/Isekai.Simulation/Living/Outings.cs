using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Living;

/// <summary>Ce qui attend au bout d'un passage : son danger, et ce qui le paie.</summary>
public enum OutingWay
{
    /// <summary>Du monde partout ; ils ont les poches pleines.</summary>
    Crowd,

    /// <summary>Noir complet ; personne n'a pu fouiller avant.</summary>
    Dark,

    /// <summary>L'eau monte ; elle a tout charrié jusque-là.</summary>
    Water,

    /// <summary>La Carrière : le plafond est descendu ; dessous, un filon.</summary>
    Rubble,

    /// <summary>Le Puits : tout est tendu de soie, et la soie se vend.</summary>
    Silk,

    /// <summary>La Garnison : un seul garde par salle, le meilleur. Il a une carte sur lui.</summary>
    Relief,

    /// <summary>La Citerne : on paie, on passe. Et il n'y a rien à prendre.</summary>
    Toll,

    /// <summary>Les Forges : il pleut des braises, mais au bout on retrempe son arme.</summary>
    Heat,
}

/// <summary>Ce que le héros garde de ses expéditions dans un donjon.</summary>
/// <param name="Count">Combien de fois il est passé sous la trappe.</param>
/// <param name="Deepest">L'étage le plus bas d'où il est remonté sur ses jambes.</param>
/// <param name="Bag">Le sac resté en bas à sa dernière chute (<c>null</c> : aucun).</param>
public sealed record OutingRecord(int Count = 0, int Deepest = 0, LostBag? Bag = null);

/// <summary>
/// Ce qui est resté en bas quand on est tombé. On peut retourner le chercher, une fois : une nouvelle chute l'efface.
/// </summary>
/// <param name="Depth">L'étage où il attend (0 : le donjon lui-même).</param>
/// <param name="Items">Les objets.</param>
/// <param name="Copper">Les pièces.</param>
/// <param name="Cards">Les cartes trouvées ce jour-là.</param>
/// <param name="Room">La salle où l'on est tombé (−1 : au fond).</param>
public sealed record LostBag(int Depth, Dictionary<string, int> Items, int Copper, List<string> Cards, int Room = -1);

/// <summary>
/// L'expédition (demande de l'auteur du 30/12/2026, essai sur un seul donjon) : sous le donjon, des étages qui changent à
/// chaque sortie. En bas de chacun, on remonte avec ce qu'on a, ou l'on s'enfonce pour davantage.
/// </summary>
public static class Outings
{
    /// <summary>Salles d'un étage : une sortie complète doit tenir en une demi-heure.</summary>
    public const int Rooms = 2;

    /// <summary>Un étage sur deux, des braises où souffler.</summary>
    public static bool HasEmbers(int depth) => depth % 2 == 0;

    /// <summary>
    /// Chaque étage a deux routes : la première salle, ou celle d'à côté, un coffre ou des braises à la clé, et quelqu'un devant.
    /// </summary>
    public static List<DenSide> Sides(int depth)
        => new() { HasEmbers(depth) ? new DenSide(0, DenSideKind.Rest, 1, true) : new DenSide(0, DenSideKind.Cache, 2, true) };

    /// <summary>Les murs d'un passage ; la règle de ses combats en découle.</summary>
    public static DenStyle StyleOf(OutingWay way) => way switch
    {
        OutingWay.Dark => DenStyle.Quarry,
        OutingWay.Water => DenStyle.Cistern,
        OutingWay.Silk => DenStyle.Nest,
        OutingWay.Relief or OutingWay.Toll or OutingWay.Heat => DenStyle.Garrison,
        _ => DenStyle.Camp,
    };

    /// <summary>La règle des combats qu'on y livre.</summary>
    public static RoomRule RuleOf(OutingWay way) => way switch
    {
        OutingWay.Dark => RoomRule.Dark,
        OutingWay.Water => RoomRule.Tide,
        OutingWay.Rubble => RoomRule.Rubble,
        OutingWay.Silk => RoomRule.Webs,
        OutingWay.Heat => RoomRule.Embers,
        _ => RoomRule.None,
    };

    /// <summary>Les passages qu'on trouve partout ; les autres n'existent que dans leur donjon.</summary>
    private static readonly OutingWay[] Common = { OutingWay.Crowd, OutingWay.Dark, OutingWay.Water };

    /// <summary>Le nom d'un étage : à chaque sortie d'autres murs, les mêmes pour deux joueurs.</summary>
    public static string FloorId(string dungeon, int number, int depth, OutingWay way) => $"{dungeon}#{number}-{depth}-{(int)way}";

    /// <summary>Les deux passages qui s'ouvrent vers cet étage, toujours différents.</summary>
    /// <remarks>Le passage propre à ce donjon (« own »), s'il en a un, est toujours l'un des deux.</remarks>
    public static (OutingWay Left, OutingWay Right) Ways(int seed, string dungeon, int number, int depth, OutingWay? own = null)
    {
        OutingWay[] all = Common;
        SeededRandom random = Draw.For(seed, "outing-" + dungeon, number, depth);
        int left = random.Next(0, all.Length);
        if (own is { } special)
        {
            return random.Next(0, 2) == 0 ? (special, all[left]) : (all[left], special);
        }

        return (all[left], all[(left + 1 + random.Next(0, all.Length - 1)) % all.Length]);
    }

    /// <summary>Occupants de chaque salle.</summary>
    public static IReadOnlyList<int> Crowds(OutingWay way, int crowd) 
        => Enumerable.Repeat(way switch { OutingWay.Crowd => crowd + 1, OutingWay.Relief => 1, OutingWay.Toll => Math.Max(1, crowd - 1), _ => crowd }, Rooms).ToList();

    /// <summary>Niveaux de plus pour celui qui garde seul une salle.</summary>
    public static int LevelBonus(OutingWay way) => way == OutingWay.Relief ? 2 : 0;

    /// <summary>Et ses PV, comparés à ceux des autres.</summary>
    public static float Toughness(OutingWay way) => way == OutingWay.Relief ? 1.5f : 1f;

    /// <summary>Ce que coûte le passage, en cuivre (0 : on se bat, c'est gratuit).</summary>
    public static int Price(OutingWay way, int level) => way == OutingWay.Toll ? 20 + (5 * level) : 0;

    /// <summary>Une carte attend au bout, même si personne ne garde l'étage.</summary>
    public static bool HoldsCard(OutingWay way) => way == OutingWay.Relief;

    /// <summary>On y retrempe son arme.</summary>
    public static bool Tempers(OutingWay way) => way == OutingWay.Heat;

    /// <summary>Le coffre d'un étage, en cuivre.</summary>
    public static int Hoard(int level, OutingWay way) => way == OutingWay.Toll ? 0 : (int)Math.Round((10 + (6 * level)) * (way == OutingWay.Crowd ? 2 : 1.0));

    /// <summary>Combien de fois on pioche dans la table des trouvailles.</summary>
    public static int Finds(OutingWay way) => way switch { OutingWay.Water => 3, OutingWay.Toll => 0, _ => 1 };

    /// <summary>Chances sur cent d'une pièce rare qu'on n'a pas.</summary>
    public static int RareChance(OutingWay way) => way == OutingWay.Dark ? 25 : 0;
}

/// <summary>
/// Une sortie en cours : ce qu'on avait en entrant, et ce qu'on y a gagné. Tant qu'on n'est pas remonté, rien n'est acquis.
/// </summary>
public sealed class Outing
{
    private Dictionary<string, int> _before = new();
    private int _copper;
    private readonly List<string> _cards = new();

    /// <param name="number">Rang de cette sortie : il change les étages.</param>
    /// <param name="bag">Le sac en entrant.</param>
    /// <param name="copper">La bourse en entrant.</param>
    public Outing(int number, IEnumerable<KeyValuePair<string, int>> bag, int copper)
    {
        Number = number;
        Secure(bag, copper);
    }

    /// <summary>Le maître est battu : ce qu'on a jusqu'ici est acquis, on ne risque plus que la suite.</summary>
    public void Secure(IEnumerable<KeyValuePair<string, int>> bag, int copper)
    {
        _before = bag.ToDictionary(b => b.Key, b => b.Value, StringComparer.Ordinal);
        _copper = copper;
    }

    public int Number { get; }

    /// <summary>L'étage où l'on est ; 0 : encore dans le donjon ordinaire.</summary>
    public int Depth { get; private set; }

    public OutingWay Way { get; private set; }

    /// <summary>Cartes trouvées : elles se jouent tout de suite, mais ne sont apprises qu'une fois remonté.</summary>
    public IReadOnlyList<string> Cards => _cards;

    public void GoDown(OutingWay way)
    {
        Depth++;
        Way = way;
    }

    /// <summary>Dégâts d'arme gagnés aux fournaises : ils durent le temps de la sortie.</summary>
    public int Temper { get; private set; }

    public void TemperBlade() => Temper++;

    public void Find(string card) => _cards.Add(card);

    /// <summary>Ce que le sac a de plus qu'en entrant.</summary>
    public SortedDictionary<string, int> Haul(IEnumerable<KeyValuePair<string, int>> bag)
        => new(bag.Select(b => (b.Key, More: b.Value - _before.GetValueOrDefault(b.Key))).Where(b => b.More > 0).ToDictionary(b => b.Key, b => b.More), StringComparer.Ordinal);

    public int CopperHaul(int purse) => Math.Max(0, purse - _copper);

    /// <summary>
    /// Ce qui reste en bas quand on tombe : la moitié de chaque trouvaille, arrondie contre le héros. Jamais ce qu'il avait
    /// en entrant, ni ce que <paramref name="isSafe"/> protège (équipement, pièces rares, objets d'une histoire).
    /// </summary>
    public (SortedDictionary<string, int> Items, int Copper) Lost(IEnumerable<KeyValuePair<string, int>> bag, int purse, Func<string, bool> isSafe)
        => (new(Haul(bag).Where(h => !isSafe(h.Key)).ToDictionary(h => h.Key, h => (h.Value + 1) / 2), StringComparer.Ordinal), CopperHaul(purse) / 2);
}
