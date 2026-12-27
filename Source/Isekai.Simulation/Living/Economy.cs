using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.Living;

/// <summary>Une marchandise, telle que l'économie la voit.</summary>
/// <param name="Id">Objet (ou « w:arme »).</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Price">Valeur de base, en cuivre.</param>
/// <param name="Freight">Elle voyage dans les carrioles des marchands.</param>
/// <param name="Gear">Équipement ou fiole : les aventuriers en achètent.</param>
public sealed record Good(string Id, string Name, int Price, bool Freight = false, bool Gear = false);

/// <summary>Un artisan : il transforme ce qu'on lui apporte, s'il en a.</summary>
/// <param name="Who">Comment il signe ses annonces.</param>
/// <param name="Output">Ce qu'il produit.</param>
/// <param name="Count">Combien à la fois.</param>
/// <param name="Inputs">Ce qu'il lui faut pour cela.</param>
/// <param name="PerDay">Fournées par jour, au mieux.</param>
public sealed record Workshop(string Who, string Output, int Count, IReadOnlyDictionary<string, int> Inputs, double PerDay);

/// <summary>Ce dont un village vit (données).</summary>
/// <param name="Id">Identifiant du village.</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Cell">Sa place.</param>
/// <param name="Flows">Ce qu'il fait (positif) ou consomme (négatif) chaque jour.</param>
/// <param name="Workshops">Ses artisans.</param>
/// <param name="IsRemote">Trop loin pour les colporteurs (la capitale).</param>
public sealed record TownPlan(string Id, string Name, HexCoord Cell, IReadOnlyDictionary<string, double> Flows, IReadOnlyList<Workshop> Workshops, bool IsRemote = false);

/// <summary>Un village dans l'économie : son plan, et son marché.</summary>
public sealed class Township
{
    private readonly Dictionary<string, double> _work = new(StringComparer.Ordinal);

    public Township(TownPlan plan, Market market)
    {
        Plan = plan;
        Market = market;
    }

    public TownPlan Plan { get; }

    /// <summary>Il commerce avec les autres. Un village mort n'achète ni ne vend rien : ses routes s'ouvrent quand il revit.</summary>
    public bool IsOpen { get; set; } = true;

    /// <summary>Il a un tableau de guilde : on peut y afficher ses ennuis.</summary>
    public bool HasBoard { get; set; } = true;

    /// <summary>Remplacé au chargement d'une partie.</summary>
    public Market Market { get; set; }

    /// <summary>Un quart de journée de travail et de repas.</summary>
    public void Step()
    {
        Market.Relax(DayClock.DayLengthSeconds / 4.0);
        foreach ((string id, double perDay) in Plan.Flows.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            Market.Flow(id, perDay / 4.0);
        }

        foreach (Workshop shop in Plan.Workshops)
        {
            Work(shop);
        }
    }

    private void Work(Workshop shop)
    {
        double ready = Math.Min(1.0, _work.GetValueOrDefault(shop.Output) + (shop.PerDay / 4.0));
        _work[shop.Output] = ready;
        // Il garde de quoi vendre, et n'entasse pas : deux fois sa réserve habituelle, c'est assez.
        double enough = Math.Max(2, Market.Normal.GetValueOrDefault(shop.Output) * 2);
        if (ready < 1.0 || Market.Exact(shop.Output) >= enough || !shop.Inputs.All(i => Market.Exact(i.Key) >= i.Value))
        {
            return;
        }

        _work[shop.Output] = 0;
        foreach ((string id, int count) in shop.Inputs)
        {
            Market.Flow(id, -count);
        }

        Market.Flow(shop.Output, shop.Count);
    }

    /// <summary>Qui, ici, attend cette marchandise : l'artisan qui s'en sert, ou le village.</summary>
    public Workshop? UserOf(string itemId) => Plan.Workshops.FirstOrDefault(w => w.Inputs.ContainsKey(itemId));
}

/// <summary>Un marchand itinérant et sa carriole.</summary>
/// <param name="Id">Identifiant stable.</param>
/// <param name="Name">Nom affiché.</param>
public sealed record Peddler(string Id, string Name);

/// <summary>Le voyage d'un marchand (sauvegardé tel quel).</summary>
public sealed record Journey
{
    public string Peddler { get; init; } = string.Empty;

    /// <summary>Villages de départ et d'arrivée, par rang.</summary>
    public int From { get; init; }

    public int To { get; init; }

    /// <summary>Numéro du voyage : il distingue les tirages et les quêtes d'escorte.</summary>
    public int Trip { get; init; }

    /// <summary>Temps de jeu du départ (prévu, ou passé).</summary>
    public double DepartsAt { get; init; }

    public double ArrivesAt { get; init; }

    public bool OnRoad { get; init; }

    public Dictionary<string, int> Cargo { get; init; } = new();

    /// <summary>Il a demandé une escorte à la guilde avant de partir.</summary>
    public bool WantsEscort { get; init; }

    /// <summary>D'autres aventuriers l'accompagnent.</summary>
    public bool Guarded { get; init; }

    /// <summary>Le héros l'accompagne : la route se joue devant lui.</summary>
    public bool WithHero { get; init; }

    /// <summary>Part du trajet où des bandits l'attendent (−1 : la route est libre).</summary>
    public double AmbushAt { get; init; } = -1;

    /// <summary>Quête d'escorte de ce voyage.</summary>
    public string EscortId => $"escort_{Peddler}_{Trip}";

    /// <summary>Où il en est sur la route, de 0 à 1.</summary>
    public double Progress(double now) => !OnRoad || ArrivesAt <= DepartsAt ? 0 : Math.Clamp((now - DepartsAt) / (ArrivesAt - DepartsAt), 0, 1);
}

/// <summary>Choix des marchands : ce qu'ils chargent, et pourquoi.</summary>
public static class Freight
{
    /// <summary>Colis qu'une carriole emporte.</summary>
    public const int Crates = 8;

    /// <summary>
    /// Remplit une carriole avec ce qui manque le plus à l'arrivée et déborde au départ. C'est ainsi que les
    /// marchands rapprochent les prix, sans les égaliser : ils n'achètent que si l'écart paie le voyage.
    /// </summary>
    public static Dictionary<string, int> Load(Township from, Township to, IEnumerable<Good> goods, int crates = Crates)
    {
        var cargo = new Dictionary<string, int>(StringComparer.Ordinal);
        List<Good> freight = goods.Where(g => g.Freight).OrderBy(g => g.Id, StringComparer.Ordinal).ToList();
        for (int i = 0; i < crates; i++)
        {
            Good? best = freight
                .Where(g => from.Market.Stock(g.Id) >= 1)
                .Select(g => (Good: g, Gain: Gain(from, to, g, cargo.GetValueOrDefault(g.Id))))
                .Where(g => g.Gain > 0.3)
                // À écart égal, un colis de valeur paie mieux la place qu'il prend.
                .OrderByDescending(g => g.Gain * Math.Sqrt(Math.Min(30, g.Good.Price)))
                .Select(g => g.Good)
                .FirstOrDefault();
            if (best is null)
            {
                break;
            }

            from.Market.Flow(best.Id, -1);
            cargo[best.Id] = cargo.GetValueOrDefault(best.Id) + 1;
        }

        return cargo;
    }

    /// <summary>Écart de prix, en part de la valeur, compte tenu de ce qui est déjà chargé.</summary>
    private static double Gain(Township from, Township to, Good good, int loaded) => to.Market.Factor(good.Id) - (loaded * 0.08) - from.Market.Factor(good.Id);
}
