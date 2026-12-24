using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Ce que fait un groupe dans le hall de la guilde.</summary>
public enum HallActivity
{
    /// <summary>Attablé : on mange, on boit, on rit.</summary>
    Feasting,

    /// <summary>Devant le tableau, à choisir une quête.</summary>
    AtBoard,

    /// <summary>En route vers la porte.</summary>
    Leaving,

    /// <summary>De passage : debout devant les annonces, sans table.</summary>
    Browsing,

    /// <summary>La nuit : l'escalier, et une chambre.</summary>
    GoingUp,
}

/// <summary>Sorte de place où l'on s'installe dans le hall.</summary>
public enum SeatKind
{
    /// <summary>Table de groupe.</summary>
    Table,

    /// <summary>Petite table d'angle : quelqu'un qui veut boire seul, et longtemps.</summary>
    Corner,

    /// <summary>Tabouret au bar.</summary>
    Stool,
}

/// <summary>Une table (ou un tabouret) du hall.</summary>
/// <param name="Places">Places assises.</param>
/// <param name="Kind">Qui s'y installe.</param>
public sealed record HallSeat(int Places, SeatKind Kind = SeatKind.Table);

/// <summary>Un groupe d'aventuriers présent dans le hall.</summary>
public sealed class HallGroup
{
    internal HallGroup(int id, int table, int size, SeatKind kind = SeatKind.Table)
    {
        Id = id;
        Table = table;
        Size = size;
        Kind = kind;
    }

    public int Id { get; }

    /// <summary>Table occupée, libérée au départ (−1 : aucune, on est debout).</summary>
    public int Table { get; internal set; }

    /// <summary>Sorte de place occupée.</summary>
    public SeatKind Kind { get; internal set; }

    /// <summary>Pour qui est de passage : sa place devant les annonces (−1 sinon).</summary>
    public int Spot { get; internal set; } = -1;

    public int Size { get; }

    /// <summary>Compagnons partis avec eux et jamais revenus : leur place reste vide à table.</summary>
    public int Missing { get; internal set; }

    /// <summary>De retour d'une quête ratée : on boit, on ne chante pas.</summary>
    public bool IsSombre { get; internal set; }

    /// <summary>Des gens du pays, venus en voisins ; sinon, des aventuriers.</summary>
    public bool IsLocal { get; internal set; }

    /// <summary>Ils ont dormi ici : on les voit descendre l'escalier, pas pousser la porte.</summary>
    public bool FromRooms { get; internal set; }

    public HallActivity Activity { get; internal set; } = HallActivity.Feasting;

    internal double Until { get; set; }
}

/// <summary>
/// Les allées et venues du hall : des groupes arrivent, s'attablent, passent au tableau et repartent.
/// La salle est pleine le soir, presque vide à l'aube.
/// </summary>
/// <remarks>Seules les décisions sont ici ; l'affichage fait marcher et asseoir les personnages.</remarks>
public sealed class HallLife
{
    /// <summary>Temps passé devant le tableau.</summary>
    public const double BoardSeconds = 16;

    /// <summary>Temps laissé pour gagner la porte ; la table n'est libre qu'ensuite.</summary>
    public const double LeaveSeconds = 20;

    private readonly IRandom _random;
    private readonly IReadOnlyList<HallSeat> _seats;
    private readonly int _spots;
    private readonly List<HallGroup> _groups = new();
    private int _nextId;
    private double _nextArrival;
    private double _nextPasserby;

    /// <param name="seats">Places assises de chaque table.</param>
    /// <param name="random">Hasard des arrivées, des tables et des durées.</param>
    public HallLife(IReadOnlyList<int> seats, IRandom random)
        : this(seats.Select(s => new HallSeat(s)).ToList(), 0, random)
    {
    }

    /// <param name="seats">Tables et tabourets.</param>
    /// <param name="spots">Places debout devant les annonces.</param>
    /// <param name="random">Hasard des arrivées, des places et des durées.</param>
    public HallLife(IReadOnlyList<HallSeat> seats, int spots, IRandom random)
    {
        _seats = seats;
        _spots = spots;
        _random = random;
    }

    /// <summary>Une table libre est-elle prête ? Celle des clients partis attend d'être débarrassée.</summary>
    public Func<int, bool> IsReady { get; set; } = _ => true;

    /// <summary>Y a-t-il un tableau de quêtes ? Dans une simple taverne, on se lève pour rentrer chez soi.</summary>
    public bool HasBoard { get; init; } = true;

    /// <summary>Y a-t-il des chambres à l'étage ? Les aventuriers y montent la nuit.</summary>
    public bool HasRooms { get; init; }

    /// <summary>Part des gens du pays parmi les clients, selon l'heure (0 à 1). Au hall de la guilde : personne.</summary>
    public Func<double, double> Locals { get; init; } = _ => 0;

    public IReadOnlyList<HallGroup> Groups => _groups;

    /// <summary>
    /// Dans une taverne de village : le jour, les voisins ; le soir, les groupes de passage arrivent,
    /// fourbus ; au milieu de la nuit, il ne reste qu'eux.
    /// </summary>
    public static double VillageLocals(double hour) => hour switch
    {
        < 5 => 0.15,
        < 10 => 0.55,
        < 18 => 0.9,
        < 20 => 0.7,
        < 23 => 0.5,
        _ => 0.3,
    };

    /// <summary>L'heure de monter se coucher.</summary>
    public static bool IsBedtime(double hour) => hour is >= 20 or < 5;

    /// <summary>Part des tables occupées selon l'heure (0 à 1).</summary>
    public static double Crowd(double hour) => hour switch
    {
        < 6 => 0.35,
        < 11 => 0.5,
        < 14 => 0.8,
        < 18 => 0.6,
        _ => 1.0,
    };

    /// <summary>Le héros pousse la porte : la salle a déjà vécu, des groupes sont attablés.</summary>
    public void Settle(double now, double hour)
    {
        _groups.Clear();
        foreach (SeatKind kind in Enum.GetValues<SeatKind>())
        {
            while (Count(kind) < Wanted(kind, hour) && Seat(kind, hour) is { } group)
            {
                // Chacun en est à un moment différent de son repas.
                group.Until = now + _random.Next(8, kind == SeatKind.Corner ? 300 : 90);
            }
        }

        while (Browsers < WantedBrowsers(hour))
        {
            Browse(now);
        }

        _nextPasserby = now + _random.Next(10, 20);
        _nextArrival = now + _random.Next(6, 14);
    }

    /// <summary>La salle retient son souffle (une bagarre) : personne n'arrive ni ne part pendant ce temps.</summary>
    public void Postpone(double seconds)
    {
        _nextArrival += seconds;
        _nextPasserby += seconds;
        foreach (HallGroup group in _groups)
        {
            group.Until += seconds;
        }
    }

    /// <summary>Fait avancer la salle.</summary>
    /// <returns>Groupes arrivés, groupes qui changent d'activité, groupes partis.</returns>
    public (IReadOnlyList<HallGroup> Arrived, IReadOnlyList<HallGroup> Changed, IReadOnlyList<HallGroup> Gone) Tick(double now, double hour)
    {
        var arrived = new List<HallGroup>();
        var changed = new List<HallGroup>();
        var gone = new List<HallGroup>();
        foreach (HallGroup group in _groups.Where(g => now >= g.Until).ToList())
        {
            switch (group.Activity)
            {
                case HallActivity.Browsing:
                    // Rien ne le tente : une chope au bar, ou la porte.
                    if (_random.Next(0, 100) < 55 && Free(SeatKind.Stool) is { Count: > 0 } stools)
                    {
                        group.Table = stools[_random.Next(0, stools.Count)];
                        group.Kind = SeatKind.Stool;
                        group.Spot = -1;
                        group.Activity = HallActivity.Feasting;
                        group.Until = now + Stay(SeatKind.Stool);
                    }
                    else
                    {
                        group.Spot = -1;
                        group.Activity = HallActivity.Leaving;
                        group.Until = now + LeaveSeconds;
                    }

                    changed.Add(group);
                    break;
                // Qui boit seul repart souvent sans un regard pour le tableau.
                case HallActivity.Feasting when group.Kind != SeatKind.Table && _random.Next(0, 100) < (group.Kind == SeatKind.Corner ? 75 : 50):
                case HallActivity.Feasting when !HasBoard:
                    // Le voisin rentre chez lui ; le voyageur a une chambre là-haut.
                    group.Activity = HasRooms && !group.IsLocal && IsBedtime(hour) ? HallActivity.GoingUp : HallActivity.Leaving;
                    group.Until = now + LeaveSeconds;
                    changed.Add(group);
                    break;
                // Un seul groupe à la fois devant le tableau ; sinon, encore une tournée.
                case HallActivity.Feasting when _groups.Any(g => g.Activity == HallActivity.AtBoard):
                    group.Until = now + 10;
                    break;
                case HallActivity.Feasting:
                    group.Activity = HallActivity.AtBoard;
                    group.Until = now + BoardSeconds;
                    changed.Add(group);
                    break;
                case HallActivity.AtBoard:
                    group.Activity = HallActivity.Leaving;
                    group.Until = now + LeaveSeconds;
                    changed.Add(group);
                    break;
                default:
                    _groups.Remove(group);
                    gone.Add(group);
                    break;
            }
        }

        if (now >= _nextArrival)
        {
            _nextArrival = now + _random.Next(12, 28);
            List<SeatKind> wanting = Enum.GetValues<SeatKind>().Where(k => Count(k) < Wanted(k, hour) && Free(k).Count > 0).ToList();
            if (wanting.Count > 0 && Seat(wanting[_random.Next(0, wanting.Count)], hour) is { } group)
            {
                group.Until = now + Stay(group.Kind);
                group.FromRooms = HasRooms && !group.IsLocal && hour is >= 5 and < 11;
                arrived.Add(group);
            }
        }

        if (now >= _nextPasserby)
        {
            _nextPasserby = now + _random.Next(8, 18);
            if (Browsers < WantedBrowsers(hour))
            {
                arrived.Add(Browse(now));
            }
        }

        return (arrived, changed, gone);
    }

    /// <summary>Un groupe revient d'une quête ratée et reprend une table.</summary>
    /// <returns><c>null</c> si la salle est pleine ou si personne n'est revenu.</returns>
    public HallGroup? Return(double now, int size, int survivors)
    {
        List<int> free = Free(SeatKind.Table);
        if (free.Count == 0 || survivors <= 0)
        {
            return null;
        }

        int seats = free.Max(t => _seats[t].Places);
        int table = free.First(t => _seats[t].Places == seats);
        int back = Math.Min(survivors, seats);
        var group = new HallGroup(_nextId++, table, back)
        {
            Until = now + _random.Next(120, 200),
            IsSombre = true,
            Missing = Math.Min(Math.Max(0, size - survivors), seats - back),
        };
        _groups.Add(group);
        return group;
    }

    private int Browsers => _groups.Count(g => g.Activity == HallActivity.Browsing);

    private int Count(SeatKind kind) => _groups.Count(g => g.Table >= 0 && g.Kind == kind);

    private int Wanted(SeatKind kind, double hour)
    {
        int all = _seats.Count(s => s.Kind == kind);
        return Math.Clamp((int)Math.Round(all * Crowd(hour)), kind == SeatKind.Table ? Math.Min(1, all) : 0, all);
    }

    /// <summary>Il y a presque toujours quelqu'un devant les annonces, sauf au cœur de la nuit.</summary>
    private int WantedBrowsers(double hour) => Math.Min(_spots, hour switch { < 5 => 0, < 9 => 1, < 22 => 2, _ => 1 });

    /// <summary>Combien de temps on reste assis : le solitaire du fond n'est pas pressé.</summary>
    private int Stay(SeatKind kind) => kind switch { SeatKind.Corner => _random.Next(200, 420), SeatKind.Stool => _random.Next(80, 200), _ => _random.Next(50, 130) };

    private List<int> Free(SeatKind kind)
        => Enumerable.Range(0, _seats.Count).Where(t => _seats[t].Kind == kind && _groups.All(g => g.Table != t) && IsReady(t)).ToList();

    private HallGroup? Seat(SeatKind kind, double hour)
    {
        List<int> free = Free(kind);
        if (free.Count == 0)
        {
            return null;
        }

        int table = free[_random.Next(0, free.Count)];
        int places = _seats[table].Places;
        // Aux heures pleines on se serre : une table de quatre n'accueille pas deux personnes.
        int least = Math.Min(Crowd(hour) >= 1 ? Math.Max(2, places - 1) : 2, places);
        var group = new HallGroup(_nextId++, table, _random.Next(least, places + 1), kind) { IsLocal = _random.Next(0, 100) < Locals(hour) * 100 };
        _groups.Add(group);
        return group;
    }

    private HallGroup Browse(double now)
    {
        int spot = Enumerable.Range(0, _spots).First(s => _groups.All(g => g.Spot != s));
        var group = new HallGroup(_nextId++, -1, 1) { Activity = HallActivity.Browsing, Spot = spot, Until = now + _random.Next(25, 50) };
        _groups.Add(group);
        return group;
    }
}
