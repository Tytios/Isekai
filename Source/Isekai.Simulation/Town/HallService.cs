using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Ce qu'un client a devant lui.</summary>
public enum Dish
{
    /// <summary>Rien commandé : tout le monde n'a pas soif.</summary>
    None,
    Mug,
    Stew,
    Meal,
    Bottle,
}

/// <summary>Ce qu'une serveuse va faire à une table.</summary>
public enum ServiceKind
{
    /// <summary>Apporter ce qui a été commandé (et reprendre ce qui est vide).</summary>
    Bring,

    /// <summary>Débarrasser et essuyer la table de clients partis.</summary>
    Clear,
}

/// <summary>Une tâche confiée à une serveuse.</summary>
/// <param name="Kind">Servir ou débarrasser.</param>
/// <param name="Table">Table concernée.</param>
/// <param name="Visit">Numéro de la visite : d'autres clients ont pu s'asseoir entre-temps.</param>
/// <param name="Dishes">Place → plat à apporter (service).</param>
public sealed record ServiceTask(ServiceKind Kind, int Table, int Visit, IReadOnlyDictionary<int, Dish> Dishes);

/// <summary>
/// Le service en salle : qui commande quoi, quand la chope est vide, et quelles tables attendent un
/// coup de chiffon.
/// </summary>
/// <remarks>
/// Seules les décisions sont ici ; l'affichage fait marcher les serveuses. Une tâche confiée et jamais
/// terminée redevient à faire au bout de <see cref="Patience"/> : la salle ne reste jamais bloquée.
/// </remarks>
public sealed class HallService
{
    /// <summary>Temps laissé à une serveuse avant qu'une autre s'en charge.</summary>
    public const double Patience = 90;

    private readonly IRandom _random;
    private readonly Dictionary<int, Table> _tables = new();
    private int _visits;

    private sealed class Table
    {
        public required int Visit { get; init; }

        public required bool Loner { get; init; }

        public Dish[] Ordered { get; init; } = Array.Empty<Dish>();

        public Dish[] Served { get; init; } = Array.Empty<Dish>();

        public double[] EmptyAt { get; init; } = Array.Empty<double>();

        public bool Left { get; set; }

        /// <summary>Moment où une serveuse peut s'en occuper (null : rien à faire).</summary>
        public double? DueAt { get; set; }

        public double? TakenAt { get; set; }
    }

    public HallService(IRandom random) => _random = random;

    /// <summary>Oublie tout (le héros sort).</summary>
    public void Reset() => _tables.Clear();

    /// <summary>Des clients s'assoient et passent commande.</summary>
    /// <param name="table">Leur table.</param>
    /// <param name="size">Combien ils sont.</param>
    /// <param name="loner">Quelqu'un de seul commande moins volontiers, et plutôt une bouteille.</param>
    /// <param name="now">Temps de la salle.</param>
    /// <param name="served">Ils sont là depuis un moment : tout est déjà sur la table.</param>
    /// <returns>Ce que chacun a commandé.</returns>
    public IReadOnlyList<Dish> Seated(int table, int size, bool loner, double now, bool served = false)
    {
        Dish[] ordered = Enumerable.Range(0, size).Select(_ => Order(loner)).ToArray();
        var state = new Table { Visit = ++_visits, Loner = loner, Ordered = (Dish[])ordered.Clone(), Served = new Dish[size], EmptyAt = new double[size] };
        _tables[table] = state;
        if (served)
        {
            for (int seat = 0; seat < size; seat++)
            {
                Serve(state, seat, now, _random.Next(5, 70));
            }
        }
        else if (ordered.Any(d => d != Dish.None))
        {
            state.DueAt = now + _random.Next(2, 9);
        }

        return ordered;
    }

    /// <summary>Les clients se lèvent. S'ils ont été servis, la table attend un coup de chiffon.</summary>
    public void Left(int table, double now)
    {
        if (!_tables.TryGetValue(table, out Table? state) || state.Left)
        {
            return;
        }

        state.Left = true;
        state.TakenAt = null;
        state.DueAt = now + 3;
        if (state.Served.All(d => d == Dish.None))
        {
            _tables.Remove(table);
        }
    }

    /// <summary>Table de clients partis, pas encore débarrassée.</summary>
    public bool IsDirty(int table) => _tables.TryGetValue(table, out Table? state) && state.Left;

    /// <summary>Quelqu'un à cette place attend-il d'être servi ?</summary>
    public bool Wants(int table, int seat)
        => _tables.TryGetValue(table, out Table? state) && !state.Left && seat < state.Ordered.Length && state.Ordered[seat] != Dish.None;

    /// <summary>Chopes et assiettes qui viennent de se vider ; certains repassent commande.</summary>
    public IReadOnlyList<(int Table, int Seat, Dish Dish)> Emptied(double now)
    {
        var emptied = new List<(int, int, Dish)>();
        foreach ((int table, Table state) in _tables.Where(t => !t.Value.Left))
        {
            for (int seat = 0; seat < state.Served.Length; seat++)
            {
                if (state.Served[seat] == Dish.None || state.EmptyAt[seat] > now)
                {
                    continue;
                }

                emptied.Add((table, seat, state.Served[seat]));
                state.EmptyAt[seat] = double.MaxValue;
                state.Ordered[seat] = _random.Next(0, 100) < 65 ? (state.Loner ? Order(true) : Dish.Mug) : Dish.None;
                if (state.Ordered[seat] != Dish.None)
                {
                    state.DueAt ??= now + _random.Next(4, 16);
                }
            }
        }

        return emptied;
    }

    /// <summary>Une chope renversée : vide avant l'heure, et à remplacer.</summary>
    public void Spilled(int table, int seat, double now)
    {
        if (_tables.TryGetValue(table, out Table? state) && !state.Left && state.Served[seat] == Dish.Mug)
        {
            state.EmptyAt[seat] = double.MaxValue;
            state.Ordered[seat] = Dish.Mug;
            state.DueAt ??= now + 4;
        }
    }

    /// <summary>Tournée générale : une chope pour tous ceux qui n'en ont pas une pleine devant eux.</summary>
    /// <returns>Combien de chopes partent.</returns>
    public int Round(double now)
    {
        int mugs = 0;
        foreach (Table state in _tables.Values.Where(t => !t.Left))
        {
            for (int seat = 0; seat < state.Served.Length; seat++)
            {
                if (state.Served[seat] == Dish.Mug && state.EmptyAt[seat] < double.MaxValue)
                {
                    // Elle tiendra bien jusqu'au toast.
                    state.EmptyAt[seat] = Math.Max(state.EmptyAt[seat], now + 90);
                    continue;
                }

                state.Ordered[seat] = Dish.Mug;
                state.DueAt = now;
                state.TakenAt = null;
                mugs++;
            }
        }

        return mugs;
    }

    /// <summary>Quelqu'un attend-il encore d'être servi ?</summary>
    public bool Pending => _tables.Values.Any(t => !t.Left && t.Ordered.Any(d => d != Dish.None));

    /// <summary>Une serveuse est libre : que faire ? On sert avant de nettoyer, sauf si une table attend depuis longtemps.</summary>
    public ServiceTask? Next(double now)
    {
        var due = _tables
            .Where(t => t.Value.DueAt <= now && !(t.Value.TakenAt is { } taken && now - taken < Patience))
            .OrderBy(t => t.Value.DueAt + (t.Value.Left ? 12 : 0))
            .ToList();
        if (due.Count == 0)
        {
            return null;
        }

        (int table, Table state) = due[0];
        state.TakenAt = now;
        Dictionary<int, Dish> dishes = state.Left
            ? new()
            : Enumerable.Range(0, state.Ordered.Length).Where(i => state.Ordered[i] != Dish.None).ToDictionary(i => i, i => state.Ordered[i]);
        return new ServiceTask(state.Left ? ServiceKind.Clear : ServiceKind.Bring, table, state.Visit, dishes);
    }

    /// <summary>La tâche a-t-elle encore un sens ? Les clients peuvent partir pendant que la serveuse arrive.</summary>
    public bool IsValid(ServiceTask task)
        => _tables.TryGetValue(task.Table, out Table? state) && state.Visit == task.Visit && state.Left == (task.Kind == ServiceKind.Clear);

    /// <summary>La serveuse a fini.</summary>
    public void Done(ServiceTask task, double now)
    {
        if (!IsValid(task))
        {
            return;
        }

        Table state = _tables[task.Table];
        if (task.Kind == ServiceKind.Clear)
        {
            _tables.Remove(task.Table);
            return;
        }

        foreach (int seat in task.Dishes.Keys)
        {
            Serve(state, seat, now, _random.Next(45, 85));
        }

        state.TakenAt = null;
        state.DueAt = state.Ordered.Any(d => d != Dish.None) ? now + 4 : null;
    }

    private static void Serve(Table state, int seat, double now, double lasts)
    {
        state.Served[seat] = state.Ordered[seat];
        state.EmptyAt[seat] = state.Served[seat] == Dish.None ? double.MaxValue : now + lasts;
        state.Ordered[seat] = Dish.None;
    }

    private Dish Order(bool loner)
    {
        int roll = _random.Next(0, 100);
        return loner
            ? roll switch { < 35 => Dish.None, < 60 => Dish.Bottle, < 85 => Dish.Mug, _ => Dish.Stew }
            : roll switch { < 15 => Dish.None, < 65 => Dish.Mug, < 80 => Dish.Stew, < 95 => Dish.Meal, _ => Dish.Bottle };
    }
}
