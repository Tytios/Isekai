using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Living;

/// <summary>Réglages des populations de monstres (données : <c>Data/living_world.tres</c>).</summary>
public sealed record WildRules
{
    /// <summary>Petits par tête et par jour, tant que la place ne manque pas.</summary>
    public double BirthsPerDay { get; init; } = 0.4;

    /// <summary>Monstres qu'un repaire nourrit sans déborder.</summary>
    public int PerLair { get; init; } = 2;

    /// <summary>Au-delà de tant de fois la capacité, plus rien ne naît : ils se mangent entre eux.</summary>
    public double MaxCrowding { get; init; } = 2.0;

    /// <summary>Survivants que les monstres et les aventuriers laissent toujours derrière eux.</summary>
    public int Survivors { get; init; } = 2;

    /// <summary>Jours avant qu'un territoire vidé par le héros soit repris par des nouveaux venus (de un à deux fois ce temps).</summary>
    public double ReturnDays { get; init; } = 1.0;

    /// <summary>La même chose pour un solitaire ou un chef de zone, plus long à remplacer.</summary>
    public double LonerReturnDays { get; init; } = 3.0;

    /// <summary>Portée d'une incursion chez les voisins, en dalles.</summary>
    public int RaidRange { get; init; } = 16;

    /// <summary>Chance d'incursion par quart de journée, sur 100, pour chaque tête en trop.</summary>
    public int RaidChance { get; init; } = 12;
}

/// <summary>Ce qui définit un territoire : fixé par le monde, jamais sauvegardé.</summary>
/// <param name="Id">Identifiant stable : l'espèce et son premier repaire.</param>
/// <param name="Species">Espèce d'origine.</param>
/// <param name="Name">Nom de l'espèce.</param>
/// <param name="Plural">Nom au pluriel.</param>
/// <param name="Cell">Premier repaire.</param>
/// <param name="Level">Niveau, éloignement compris.</param>
/// <param name="Lairs">Nombre de repaires.</param>
/// <param name="Loner">Solitaire : il ne fait pas de petits.</param>
/// <param name="Stray">Sortis d'un donjon : ils ne sont pas chez eux. Tous en trop, sans petits, et sans retour une fois abattus.</param>
public sealed record Territory(string Id, string Species, string Name, string Plural, HexCoord Cell, int Level, int Lairs, bool Loner = false, bool Stray = false)
{
    /// <summary>Clé du repaire, celle des <see cref="Veterans"/>.</summary>
    public string LairKey => $"{Cell.Q},{Cell.R}";

    public static string IdOf(string species, HexCoord cell) => $"{species}@{cell.Q},{cell.R}";
}

/// <summary>Une population et son territoire.</summary>
public sealed class Herd
{
    internal Herd(Territory land, int population)
    {
        Land = land;
        Population = population;
    }

    public Territory Land { get; }

    public int Population { get; internal set; }

    /// <summary>Part du prochain petit déjà « faite ».</summary>
    public double Growth { get; internal set; }

    /// <summary>Jour où des nouveaux venus reprendront un territoire vide (−1 : il est habité).</summary>
    public double ReturnsOn { get; internal set; } = -1;

    /// <summary>Territoire voisin où ils partent se battre (seulement près du héros : ailleurs, c'est réglé d'un coup).</summary>
    public string? RaidOn { get; set; }
}

/// <summary>Nature d'un événement des terres sauvages.</summary>
public enum WildEventKind
{
    /// <summary>Une espèce qui déborde s'en est prise à une autre.</summary>
    Raid,

    /// <summary>Un territoire vide est habité de nouveau.</summary>
    Resettled,
}

/// <param name="Kind">Ce qui s'est passé.</param>
/// <param name="Herd">La population concernée (l'attaquante).</param>
/// <param name="Other">L'autre camp, pour une incursion.</param>
/// <param name="Won">L'attaquante a gagné.</param>
/// <param name="Crowned">Le vainqueur a battu plus fort que lui : il a désormais un alpha.</param>
public sealed record WildEvent(WildEventKind Kind, Herd Herd, Herd? Other = null, bool Won = false, bool Crowned = false);

/// <summary>
/// Les populations de monstres (demande de l'auteur du 24/12/2026) : elles grandissent si personne ne les
/// chasse, débordent chez leurs voisines, et ne s'éteignent jamais.
/// </summary>
/// <remarks>
/// <para>
/// Tout avance par quarts de journée, loin du héros comme près de lui. Chaque tirage dépend de la graine, du
/// quart et du territoire (<see cref="Draw"/>) : deux machines qui avancent du même pas voient le même monde.
/// </para>
/// <para>
/// Le héros peut tuer jusqu'au dernier : le jeu ne triche pas sous ses yeux. Le plancher de
/// <see cref="WildRules.Survivors"/> tient par ailleurs : ni les autres monstres ni les aventuriers ne vont
/// chercher les deux derniers, et un territoire vidé par le héros est repris par deux nouveaux venus.
/// </para>
/// </remarks>
public sealed class Wilds
{
    private readonly SortedDictionary<string, Herd> _herds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HerdSave> _waiting;
    private readonly int _seed;

    public Wilds(int seed, WildRules rules, Veterans veterans, IEnumerable<HerdSave>? save = null)
    {
        _seed = seed;
        Rules = rules;
        Veterans = veterans;
        _waiting = (save ?? Enumerable.Empty<HerdSave>()).ToDictionary(h => h.Id, StringComparer.Ordinal);
    }

    public WildRules Rules { get; }

    /// <summary>Mémoire des alphas, par repaire.</summary>
    public Veterans Veterans { get; }

    /// <summary>Territoires où rien ne bouge (l'alpha promis au héros, pendant que le joueur est absent).</summary>
    internal Func<Herd, bool>? IsFrozen { get; set; }

    public IReadOnlyCollection<Herd> Herds => _herds.Values;

    public Herd? Of(string id) => _herds.GetValueOrDefault(id);

    /// <summary>Déclare un territoire découvert ; sa population vient de la sauvegarde, ou d'un tirage.</summary>
    public Herd Settle(Territory land)
    {
        if (_herds.TryGetValue(land.Id, out Herd? known))
        {
            return known;
        }

        Herd herd;
        if (_waiting.Remove(land.Id, out HerdSave? saved))
        {
            herd = new Herd(land, Math.Clamp(saved.Population, 0, Limit(land))) { Growth = saved.Growth, ReturnsOn = saved.ReturnsOn };
        }
        else if (land.Stray)
        {
            herd = new Herd(land, 0);
        }
        else
        {
            // Au départ, chaque repaire est habité, avec un peu de marge avant de déborder.
            int extra = land.Loner ? 0 : Draw.For(_seed, "settle", land.Cell.Q, land.Cell.R).Next(0, land.Lairs + 1);
            herd = new Herd(land, Math.Min(Capacity(land), land.Lairs + extra));
        }

        _herds[land.Id] = herd;
        return herd;
    }

    /// <summary>Monstres que ce territoire nourrit sans déborder.</summary>
    public int Capacity(Territory land) => land.Loner ? land.Lairs : Math.Max(Rules.Survivors, land.Lairs * Rules.PerLair);

    /// <summary>Le plus grand nombre qu'on y verra jamais.</summary>
    public int Limit(Territory land) => land.Stray ? Depths.MaxOutside : land.Loner ? land.Lairs : (int)Math.Round(Capacity(land) * Rules.MaxCrowding);

    /// <summary>Têtes en trop.</summary>
    public int Excess(Herd herd) => herd.Land.Stray ? herd.Population : Math.Max(0, herd.Population - Capacity(herd.Land));

    /// <summary>Le niveau de l'alpha s'il y en a un, sinon celui du territoire.</summary>
    public int LevelOf(Herd herd) => herd.Land.Level + Veterans.LevelsOf(herd.Land.LairKey);

    /// <summary>Un monstre de ce territoire est mort, quel que soit le coupable.</summary>
    public void Fell(string id, double day, int count = 1)
    {
        if (Of(id) is not { } herd)
        {
            return;
        }

        herd.Population = Math.Max(0, herd.Population - count);
        if (herd.Population == 0 && herd.ReturnsOn < 0 && !herd.Land.Stray)
        {
            double wait = herd.Land.Loner ? Rules.LonerReturnDays : Rules.ReturnDays;
            herd.ReturnsOn = day + (wait * (1.0 + (Draw.For(_seed, "return", herd.Land.Cell.Q, herd.Land.Cell.R, (int)(day * 4)).Next(0, 101) / 100.0)));
        }
    }

    /// <summary>
    /// Une chasse promise ne reste pas sans gibier : si l'espèce a disparu des environs, son territoire vide le plus proche se
    /// repeuple au prochain quart de journée, au lieu d'envoyer le chasseur au bout du monde.
    /// </summary>
    public void Beckon(string species, HexCoord near, int within, double day)
    {
        List<Herd> around = _herds.Values.Where(h => h.Land.Species == species && !h.Land.Stray && h.Land.Cell.DistanceTo(near) <= within).ToList();
        if (around.All(h => h.Population == 0) && around.OrderBy(h => h.Land.Cell.DistanceTo(near)).ThenBy(h => h.Land.Id, StringComparer.Ordinal).FirstOrDefault() is { } closest)
        {
            closest.ReturnsOn = closest.ReturnsOn < 0 ? day + 0.25 : Math.Min(closest.ReturnsOn, day + 0.25);
        }
    }

    /// <summary>Des bêtes venues d'ailleurs grossissent cette population.</summary>
    public void Join(string id, int count)
    {
        if (Of(id) is { } herd)
        {
            herd.Population = Math.Min(Limit(herd.Land), herd.Population + count);
        }
    }

    /// <summary>Des chasseurs autres que le héros passent : ils laissent toujours les derniers.</summary>
    /// <returns>Le nombre de bêtes abattues.</returns>
    public int Hunt(Herd herd, int count, double day)
    {
        int floor = herd.Land.Loner || herd.Land.Stray ? 0 : Rules.Survivors;
        int slain = Math.Clamp(count, 0, Math.Max(0, herd.Population - floor));
        Fell(herd.Land.Id, day, slain);
        return slain;
    }

    /// <summary>Ce territoire a un alpha : il a battu plus fort que lui, ou un groupe d'aventuriers.</summary>
    /// <param name="herd">La population.</param>
    /// <param name="victim">Qui il a battu.</param>
    /// <param name="rival">Une autre espèce (sinon des aventuriers).</param>
    /// <param name="spoil">L'arme qu'il a gardée des vaincus.</param>
    public void Crown(Herd herd, string victim, bool rival, Spoil? spoil = null)
        => Veterans.RecordVictory(herd.Land.LairKey, victim, victimIsHero: false, evolution: null, rival: rival, spoil: spoil);

    /// <summary>Un quart de journée passe.</summary>
    /// <param name="step">Numéro absolu du quart.</param>
    /// <param name="isNear">Le héros est assez près pour voir : la querelle se jouera devant lui, pas ici.</param>
    public IReadOnlyList<WildEvent> Step(int step, Func<Herd, bool>? isNear = null)
    {
        var events = new List<WildEvent>();
        double day = step / 4.0;
        foreach (Herd herd in _herds.Values.Where(h => IsFrozen?.Invoke(h) != true))
        {
            Grow(herd, day, events);
        }

        foreach (Herd herd in _herds.Values.ToList())
        {
            herd.RaidOn = null;
            Raid(herd, step, day, isNear, events);
        }

        return events;
    }

    private void Grow(Herd herd, double day, List<WildEvent> events)
    {
        Territory land = herd.Land;
        if (land.Stray)
        {
            return;
        }

        if (herd.Population == 0)
        {
            if (herd.ReturnsOn < 0)
            {
                Fell(land.Id, day, 0);
            }
            else if (day >= herd.ReturnsOn)
            {
                herd.Population = land.Loner ? land.Lairs : Rules.Survivors;
                herd.ReturnsOn = -1;
                herd.Growth = 0;
                events.Add(new WildEvent(WildEventKind.Resettled, herd));
            }

            return;
        }

        herd.ReturnsOn = -1;
        if (land.Loner)
        {
            return;
        }

        // Un survivant seul attire un congénère ; à deux et plus, la meute se reproduit, de moins en moins vite.
        herd.Growth += herd.Population < 2 ? 0.25 : herd.Population * Rules.BirthsPerDay * Math.Max(0, 1.0 - (herd.Population / (double)Limit(land))) / 4.0;
        while (herd.Growth >= 1 && herd.Population < Limit(land))
        {
            herd.Growth -= 1;
            herd.Population++;
        }

        herd.Growth = Math.Min(herd.Growth, 1);
    }

    /// <summary>Trop nombreux, ils sortent : le voisin le plus proche d'une autre espèce en fait les frais.</summary>
    private void Raid(Herd herd, int step, double day, Func<Herd, bool>? isNear, List<WildEvent> events)
    {
        int excess = Excess(herd);
        if (excess == 0)
        {
            return;
        }

        SeededRandom random = Draw.For(_seed, "raid" + herd.Land.Species, step, herd.Land.Cell.Q, herd.Land.Cell.R);
        if (random.Next(0, 100) >= Math.Min(60, excess * Rules.RaidChance) || Neighbor(herd) is not { } target || IsFrozen?.Invoke(herd) == true || IsFrozen?.Invoke(target) == true)
        {
            return;
        }

        if (isNear?.Invoke(herd) == true && isNear(target))
        {
            herd.RaidOn = target.Land.Id;
            return;
        }

        int raiders = Math.Max(1, Math.Min(excess + 1, herd.Population - (herd.Land.Stray ? 0 : Rules.Survivors)));
        int defenders = Math.Max(1, Math.Min(target.Population, 1 + (target.Population / 2)));
        double attack = Strength(raiders, LevelOf(herd));
        double defense = Strength(defenders, LevelOf(target));
        double odds = attack * attack / ((attack * attack) + (defense * defense));
        bool won = random.Next(0, 1000) < odds * 1000;
        (Herd winner, Herd loser, int losers, int winners, double ease) = won ? (herd, target, defenders, raiders, odds) : (target, herd, raiders, defenders, 1 - odds);
        // Plus fort que soi, c'est au niveau de l'espèce : les titres déjà gagnés n'y changent rien.
        bool upset = winner.Land.Level < loser.Land.Level;
        Hunt(loser, (int)Math.Ceiling(losers * 0.7), day);
        Hunt(winner, (int)Math.Round(winners * (1 - ease) * 0.6), day);

        // L'alpha est en tête des siens : battus, c'est lui qui tombe. Sans cela, les titres s'accumuleraient sans fin.
        // Celui qui porte l'arme d'un aventurier s'en tire : cette arme attend quelqu'un.
        if (Veterans.Of(loser.Land.LairKey) is { Spoil: null })
        {
            Veterans.Slain(loser.Land.LairKey);
        }

        if (upset)
        {
            Crown(winner, loser.Land.Name, rival: true);
        }

        events.Add(new WildEvent(WildEventKind.Raid, herd, target, won, upset));
    }

    /// <summary>La plus proche population d'une autre espèce, à portée d'incursion.</summary>
    public Herd? Neighbor(Herd herd) => _herds.Values
        .Where(h => h.Population > 0 && h.Land.Species != herd.Land.Species && h.Land.Cell.DistanceTo(herd.Land.Cell) <= Rules.RaidRange)
        .OrderBy(h => h.Land.Cell.DistanceTo(herd.Land.Cell))
        .ThenBy(h => h.Land.Id, StringComparer.Ordinal)
        .FirstOrDefault();

    private static double Strength(int count, int level) => count * Math.Pow(1.25, level);

    /// <summary>Photographie, y compris des territoires pas encore redécouverts depuis le chargement.</summary>
    public List<HerdSave> Capture() => _herds.Values
        .Select(h => new HerdSave(h.Land.Id, h.Population, Math.Round(h.Growth, 3), h.ReturnsOn))
        .Concat(_waiting.Values)
        .OrderBy(h => h.Id, StringComparer.Ordinal)
        .ToList();
}

/// <summary>Une population dans une sauvegarde.</summary>
public sealed record HerdSave(string Id, int Population, double Growth = 0, double ReturnsOn = -1);
