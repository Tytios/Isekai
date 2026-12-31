using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Living;

/// <summary>Ce qui définit un donjon : fixé par le monde et les données, jamais sauvegardé.</summary>
/// <param name="Id">Lequel.</param>
/// <param name="Name">Son nom.</param>
/// <param name="Species">Espèce la plus nombreuse : c'est elle qui sort quand la place manque.</param>
/// <param name="SpeciesName">Son nom.</param>
/// <param name="Plural">Son nom au pluriel.</param>
/// <param name="Cell">Dalle de l'entrée.</param>
/// <param name="Level">Niveau des occupants.</param>
/// <param name="Rooms">Nombre de salles.</param>
/// <param name="Crowd">Occupants d'une salle quand tout est calme.</param>
public sealed record Delve(string Id, string Name, string Species, string SpeciesName, string Plural, HexCoord Cell, int Level, int Rooms, int Crowd)
{
    public string StrayId => Depths.StrayPrefix + Id;
}

/// <summary>Un donjon a débordé, ou d'autres l'ont repris.</summary>
/// <param name="Land">Lequel.</param>
/// <param name="Out">Combien sont sortis (0 : il vient d'être repris).</param>
public sealed record DepthEvent(Delve Land, int Out);

/// <summary>
/// La population des donjons (idée de l'auteur du 25/12/2026) : elle grandit si personne n'y descend, et finit par sortir.
/// </summary>
/// <remarks>
/// <para>
/// Pas d'explosion : à l'étroit, ils s'en vont par petits groupes, et ce qui sort devient une population du monde comme
/// une autre (<see cref="Territory.Stray"/>), que les voisins, les aventuriers et le héros peuvent chasser. Elle ne fait
/// pas de petits et ne revient pas une fois abattue. Le nombre de bêtes dehors est plafonné : un donjon oublié rend ses
/// abords dangereux, il ne noie pas le monde.
/// </para>
/// <para>
/// Les aventuriers éclaircissent un donjon, mais ne touchent ni à son maître ni à son coffre : c'est au héros de finir.
/// </para>
/// </remarks>
public sealed class Depths
{
    public const string StrayPrefix = "stray@";

    /// <summary>Naissances et arrivées par jour, pour chaque occupant prévu.</summary>
    public const double GrowthPerDay = 0.11;

    /// <summary>À partir de tant de fois sa population ordinaire, on s'en inquiète au village.</summary>
    public const double Worrying = 1.35;

    /// <summary>À tant de fois, ils sortent.</summary>
    public const double Bursting = 1.8;

    /// <summary>Combien sortent d'un coup, et combien il peut y en avoir dehors.</summary>
    public const int Outing = 3;
    public const int MaxOutside = 6;

    private readonly int _seed;
    private readonly Wilds _wilds;
    private readonly Dictionary<string, DungeonState> _states = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, Delve> _lands = new(StringComparer.Ordinal);

    public Depths(int seed, Wilds wilds)
    {
        _seed = seed;
        _wilds = wilds;
    }

    public IReadOnlyCollection<Delve> Lands => _lands.Values;

    /// <summary>Donjons où rien ne bouge : le héros y est, ou a promis de s'en occuper pendant une absence.</summary>
    public Func<string, bool> IsHeld { get; set; } = _ => false;

    /// <summary>Un étage d'expédition, quitté : il ne reviendra pas.</summary>
    public void Forget(string id) => _states.Remove(id);

    public DungeonState StateOf(string id) => _states.GetValueOrDefault(id) ?? new DungeonState(id);

    /// <summary>Déclare un donjon ; son état vient de la sauvegarde, ou de son premier jour.</summary>
    public void Open(Delve land, DungeonState? saved = null)
    {
        _lands[land.Id] = land;
        DungeonState state = saved ?? new DungeonState(land.Id);
        // Au premier jour, ils ont leurs aises. Une ancienne sauvegarde n'a pas de compte : on suppose le cours ordinaire.
        _states[land.Id] = state.Population >= 0 ? state : state with { Population = state.EmptyAt is null ? Math.Max(1, Normal(land) - 1) : 0 };
        _wilds.Settle(new Territory(land.StrayId, land.Species, land.SpeciesName, land.Plural, land.Cell, land.Level, 1, Stray: true));
    }

    /// <summary>Occupants quand tout est calme, maître compris.</summary>
    public static int Normal(Delve land) => (land.Rooms * land.Crowd) + 1;

    /// <summary>Le plus qui y tienne.</summary>
    public static int Limit(Delve land) => Math.Min(land.Rooms * DenPlan.MaxPosts, (int)Math.Round(Normal(land) * Bursting));

    public double Crowding(Delve land) => StateOf(land.Id).Population / (double)Normal(land);

    /// <summary>Bêtes sorties de ce donjon et encore dehors.</summary>
    public int Outside(Delve land) => _wilds.Of(land.StrayId)?.Population ?? 0;

    public bool IsWorrying(Delve land) => StateOf(land.Id).EmptyAt is null && (Crowding(land) >= Worrying || Outside(land) > 0);

    /// <summary>
    /// Qui est dans quelle salle : le maître au fond, et les autres répartis de proche en proche. Une salle vidée le reste.
    /// </summary>
    public IReadOnlyList<int> Crowds(Delve land)
    {
        DungeonState state = StateOf(land.Id);
        var crowds = new int[land.Rooms];
        List<int> open = Enumerable.Range(0, land.Rooms).Where(r => !state.IsCleared(r)).Reverse().ToList();
        // Une salle encore habitée n'est jamais tout à fait vide : sinon on la croirait vidée.
        int left = Math.Max(state.Population, open.Count);
        for (int i = 0; left > 0 && open.Count > 0 && i < land.Rooms * DenPlan.MaxPosts; i++)
        {
            int room = open[i % open.Count];
            if (crowds[room] < DenPlan.MaxPosts)
            {
                crowds[room]++;
                left--;
            }
        }

        return crowds;
    }

    /// <summary>Le héros a vidé une salle.</summary>
    /// <param name="land">Le donjon.</param>
    /// <param name="room">La salle.</param>
    /// <param name="now">Temps de jeu (s).</param>
    public DungeonState Clear(Delve land, int room, double now)
        => _states[land.Id] = StateOf(land.Id).Clear(room, land.Rooms, now);

    /// <summary>Le héros ressort (voir <see cref="Dungeons.Leave"/>).</summary>
    public DungeonState Leave(Delve land, double now) => _states[land.Id] = Dungeons.Leave(StateOf(land.Id), land.Rooms, now);

    /// <summary>Des occupants sont tombés.</summary>
    public void Fell(Delve land, int count)
    {
        DungeonState state = StateOf(land.Id);
        _states[land.Id] = state with { Population = Math.Max(state.EmptyAt is null ? 1 : 0, state.Population - count) };
    }

    /// <summary>Un recoin a donné ce qu'il avait.</summary>
    public void Spend(Delve land, int side) => _states[land.Id] = StateOf(land.Id).Spend(side);

    /// <summary>Le gardien d'un recoin est tombé.</summary>
    public void Unguard(Delve land, int side) => _states[land.Id] = StateOf(land.Id).Unguard(side);

    public void Loot(Delve land) => _states[land.Id] = StateOf(land.Id) with { Looted = true };

    /// <summary>Le héros croise un groupe en bas ; une seule fois par jour, ou l'on viderait un donjon en remontant les marches.</summary>
    /// <param name="land">Le donjon.</param>
    /// <param name="day">Jour du monde.</param>
    /// <param name="now">Temps de jeu (s).</param>
    /// <param name="strong">Ils ont eu raison de la première salle encore habitée ; sinon, ils n'ont pas dépassé l'entrée.</param>
    /// <returns>La salle où ils se reposent (−1 : l'entrée).</returns>
    public int MeetCrew(Delve land, int day, double now, bool strong)
    {
        _states[land.Id] = StateOf(land.Id) with { CrewDay = day };
        int room = strong ? Enumerable.Range(0, land.Rooms - 1).Where(r => !StateOf(land.Id).IsCleared(r)).DefaultIfEmpty(-1).First() : -1;
        if (room >= 0)
        {
            Fell(land, Crowds(land)[room]);
            Clear(land, room, now);
        }

        return room;
    }

    /// <summary>Quelqu'un est-il déjà en bas ? Plus le donjon inquiète, plus il attire de monde.</summary>
    public bool HasCrew(Delve land, int day)
        => StateOf(land.Id) is { EmptyAt: null } state && state.CrewDay != day && Draw.For(_seed, "crew-" + land.Id, day).Next(0, 100) < (IsWorrying(land) ? 45 : 20);

    /// <summary>D'autres que le héros sont descendus : ils font de la place, et laissent toujours le maître et les siens.</summary>
    /// <returns>Ce qu'ils ont abattu, dehors et dedans.</returns>
    public int Thin(Delve land, double day)
    {
        int slain = _wilds.Of(land.StrayId) is { Population: > 0 } outside ? _wilds.Hunt(outside, MaxOutside, day) : 0;
        DungeonState state = StateOf(land.Id);
        int left = Math.Min(state.Population, Math.Max(1, (int)Math.Round(Normal(land) * 0.6)));
        _states[land.Id] = state with { Population = left, Growth = 0 };
        return slain + state.Population - left;
    }

    /// <summary>Un quart de journée passe.</summary>
    /// <param name="step">Numéro absolu du quart.</param>
    /// <param name="stepSeconds">Durée d'un quart (s).</param>
    public IReadOnlyList<DepthEvent> Step(int step, double stepSeconds)
    {
        var events = new List<DepthEvent>();
        foreach (Delve land in _lands.Values.Where(l => !IsHeld(l.Id)))
        {
            DungeonState state = StateOf(land.Id);
            if (state.EmptyAt is not null)
            {
                DungeonState back = Dungeons.Refill(state, step * stepSeconds, stepSeconds * 4);
                if (back != state)
                {
                    _states[land.Id] = back with { Population = Math.Max(land.Rooms, Normal(land) / 2) };
                    events.Add(new DepthEvent(land, 0));
                }

                continue;
            }

            state = Grow(land, Dungeons.Regroup(state, Normal(land), step * stepSeconds, stepSeconds * 4));
            int room = MaxOutside - Outside(land);
            // Il en sort quand il n'y a plus la place, et pas tous les jours : le hasard évite un métronome.
            if (state.Population >= Limit(land) && room > 0 && Draw.For(_seed, "outing" + land.Id, step).Next(0, 100) < 50)
            {
                int gone = Math.Min(Outing, room);
                state = state with { Population = state.Population - gone, Growth = 0 };
                _wilds.Join(land.StrayId, gone);
                events.Add(new DepthEvent(land, gone));
            }

            _states[land.Id] = state;
        }

        return events;
    }

    private static DungeonState Grow(Delve land, DungeonState state)
    {
        double growth = state.Growth + (Normal(land) * GrowthPerDay / 4.0);
        int population = state.Population;
        int rooms = state.Rooms;
        while (growth >= 1)
        {
            growth -= 1;
            if (population >= Limit(land))
            {
                growth = 0;
                break;
            }

            population++;
            // À l'étroit dans ce qui leur reste, ils reprennent les salles perdues, du fond vers l'entrée.
            int open = Enumerable.Range(0, land.Rooms).Count(r => (rooms & (1 << r)) == 0);
            if (population > (open * land.Crowd) + 1 && open < land.Rooms)
            {
                rooms &= ~(1 << Enumerable.Range(0, land.Rooms).Last(r => (rooms & (1 << r)) != 0));
            }
        }

        return state with { Population = population, Growth = Math.Round(growth, 4), Rooms = rooms };
    }

    public List<DungeonState> Capture() => _states.Values.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
}
