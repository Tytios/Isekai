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
}

/// <summary>Un groupe d'aventuriers présent dans le hall.</summary>
public sealed class HallGroup
{
    internal HallGroup(int id, int table, int size)
    {
        Id = id;
        Table = table;
        Size = size;
    }

    public int Id { get; }

    /// <summary>Table occupée, libérée au départ.</summary>
    public int Table { get; }

    public int Size { get; }

    /// <summary>Compagnons partis avec eux et jamais revenus : leur place reste vide à table.</summary>
    public int Missing { get; internal set; }

    /// <summary>De retour d'une quête ratée : on boit, on ne chante pas.</summary>
    public bool IsSombre { get; internal set; }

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
    public const double LeaveSeconds = 14;

    private readonly IRandom _random;
    private readonly IReadOnlyList<int> _seats;
    private readonly List<HallGroup> _groups = new();
    private int _nextId;
    private double _nextArrival;

    /// <param name="seats">Places assises de chaque table.</param>
    /// <param name="random">Hasard des arrivées, des tables et des durées.</param>
    public HallLife(IReadOnlyList<int> seats, IRandom random)
    {
        _seats = seats;
        _random = random;
    }

    public IReadOnlyList<HallGroup> Groups => _groups;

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
        while (_groups.Count < Wanted(hour))
        {
            HallGroup group = Seat(now);
            // Chacun en est à un moment différent de son repas.
            group.Until = now + _random.Next(8, 90);
        }

        _nextArrival = now + _random.Next(6, 14);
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
            if (_groups.Count < Wanted(hour))
            {
                HallGroup group = Seat(now);
                group.Until = now + _random.Next(50, 130);
                arrived.Add(group);
            }
        }

        return (arrived, changed, gone);
    }

    /// <summary>Un groupe revient d'une quête ratée et reprend une table.</summary>
    /// <returns><c>null</c> si la salle est pleine ou si personne n'est revenu.</returns>
    public HallGroup? Return(double now, int size, int survivors)
    {
        int seats = _groups.Count < _seats.Count && survivors > 0
            ? Enumerable.Range(0, _seats.Count).Where(t => _groups.All(g => g.Table != t)).Max(t => _seats[t])
            : 0;
        if (seats == 0)
        {
            return null;
        }

        int table = Enumerable.Range(0, _seats.Count).First(t => _seats[t] == seats && _groups.All(g => g.Table != t));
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

    private int Wanted(double hour) => Math.Clamp((int)Math.Round(_seats.Count * Crowd(hour)), Math.Min(1, _seats.Count), _seats.Count);

    private HallGroup Seat(double now)
    {
        List<int> free = Enumerable.Range(0, _seats.Count).Where(t => _groups.All(g => g.Table != t)).ToList();
        int table = free[_random.Next(0, free.Count)];
        var group = new HallGroup(_nextId++, table, _random.Next(Math.Min(2, _seats[table]), _seats[table] + 1)) { Until = now };
        _groups.Add(group);
        return group;
    }
}
