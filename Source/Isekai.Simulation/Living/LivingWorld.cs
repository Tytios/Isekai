using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Living;

/// <summary>Réglages du monde vivant (données : <c>Data/living_world.tres</c>).</summary>
public sealed record LivingRules
{
    public WildRules Wild { get; init; } = new();

    /// <summary>Annonces nées du monde affichées en même temps, tous villages confondus.</summary>
    public int MaxPosted { get; init; } = 6;

    /// <summary>Et par village.</summary>
    public int MaxPerTown { get; init; } = 4;

    /// <summary>Annonces d'une même sorte à la fois : un tableau plein d'alphas cacherait les besoins du boulanger.</summary>
    public int MaxPerKind { get; init; } = 2;

    /// <summary>Jours pendant lesquels un ennui est laissé au héros avant que d'autres s'en chargent.</summary>
    public double HeroFirstDays { get; init; } = 1.0;

    /// <summary>Portée des aventuriers autour d'un village, en dalles.</summary>
    public int Reach { get; init; } = 14;

    /// <summary>Sorties d'aventuriers par jour quand tout va bien, et quand plus rien ne va.</summary>
    public double CalmCrews { get; init; } = 0.6;

    public double PanicCrews { get; init; } = 5;

    /// <summary>Rareté à partir de laquelle un village demande de l'aide (×1,3 : le stock a nettement baissé, sans être vide).</summary>
    public double ShortageFactor { get; init; } = 1.3;

    /// <summary>Allure d'une carriole, en mètres par seconde.</summary>
    public double CartSpeed { get; init; } = 1.9;

    /// <summary>Halte d'un marchand dans un village, en jours.</summary>
    public double RestDays { get; init; } = 0.7;

    /// <summary>Chance par jour que des bandits s'installent quand la région n'en a pas, sur 100.</summary>
    public int BanditChance { get; init; } = 28;

    /// <summary>Premier jour où ils peuvent paraître.</summary>
    public int BanditsFromDay { get; init; } = 3;

    public int BanditMax { get; init; } = 8;
}

/// <summary>Un repaire de bandits.</summary>
/// <param name="Number">Combientième repaire de la région (il fixe le plan du lieu).</param>
/// <param name="Q">Dalle.</param>
/// <param name="R">Dalle.</param>
/// <param name="Strength">Bandits qui y vivent.</param>
/// <param name="Hoard">Valeur volée qui dort au fond, en cuivre.</param>
/// <param name="Since">Jour de leur arrivée.</param>
public sealed record BanditCamp(int Number, int Q, int R, int Strength, int Hoard, double Since)
{
    public HexCoord Cell => new(Q, R);

    public string QuestId => $"lair_{Number}";
}

/// <summary>Nature d'un ennui.</summary>
public enum TroubleKind
{
    /// <summary>Une espèce déborde de son territoire.</summary>
    Crowding,

    /// <summary>Un alpha qui a goûté aux aventuriers.</summary>
    Alpha,

    /// <summary>Un village manque de quelque chose.</summary>
    Shortage,

    /// <summary>Un repaire de bandits.</summary>
    Bandits,

    /// <summary>Un marchand ne veut pas partir seul.</summary>
    Escort,

    /// <summary>Un donjon se remplit, ou a débordé.</summary>
    Depths,
}

/// <summary>Quelque chose ne va pas, et quelqu'un paierait pour que cela s'arrange.</summary>
/// <param name="Kind">Nature.</param>
/// <param name="Town">Rang du village que cela regarde.</param>
/// <param name="Subject">Territoire, marchandise, repaire ou marchand.</param>
/// <param name="Gravity">Plus c'est grand, plus cela presse.</param>
/// <param name="Quest">L'annonce qu'on en ferait.</param>
public sealed record Trouble(TroubleKind Kind, int Town, string Subject, double Gravity, QuestDefinition Quest);

/// <summary>Une nouvelle du pays, à raconter dans les tavernes (jamais par une bannière).</summary>
public sealed record WorldNews(string Text);

/// <summary>
/// Le mécanisme de contrôle global (demande de l'auteur du 24/12/2026) : populations, marchés, marchands,
/// bandits, et la guilde qui tient le tout ensemble.
/// </summary>
/// <remarks>
/// <para>
/// Le monde produit seul ses ennuis (<see cref="Troubles"/>). Les plus graves deviennent des annonces à la
/// guilde ; le héros se sert, et les autres aventuriers prennent le reste. Ils sortent d'autant plus que les
/// choses vont mal (<see cref="CrewsPerDay"/>) : c'est ce qui ramène l'équilibre sans jamais l'imposer. Le
/// héros peut l'aider, ou le casser.
/// </para>
/// <para>
/// Aucune horloge ni hasard caché : <see cref="Advance"/> reçoit le temps de jeu, et chaque tirage vient de la
/// graine. L'état tient dans <see cref="LivingSave"/>, prêt pour la sauvegarde comme pour le réseau.
/// </para>
/// </remarks>
public sealed class LivingWorld
{
    public const string CullPrefix = "cull_";
    public const string AlphaPrefix = "alpha_";
    public const string NeedPrefix = "need_";
    public const string DelvePrefix = "delve_";

    /// <summary>Durée d'un pas : un quart de journée.</summary>
    public const double StepSeconds = DayClock.DayLengthSeconds / 4.0;

    private readonly int _seed;
    private readonly IReadOnlyList<Peddler> _peddlers;
    private readonly List<Journey> _journeys = new();
    private readonly Dictionary<string, Good> _goods;
    private readonly Dictionary<string, double> _since = new(StringComparer.Ordinal);
    private double _crewsReady;
    private readonly Companies _companies;
    private int _camps;
    private double _campGoneOn;

    public LivingWorld(int seed, LivingRules rules, Veterans veterans, IEnumerable<Township> towns, IEnumerable<Good> goods, IReadOnlyList<Peddler> peddlers, LivingSave? save = null)
    {
        _seed = seed;
        Rules = rules;
        Towns = towns.ToList();
        _goods = goods.ToDictionary(g => g.Id, StringComparer.Ordinal);
        foreach (PartyPack pack in save?.Packs ?? new List<PartyPack>())
        {
            _packs[pack.Party] = pack;
        }

        _peddlers = peddlers;
        Wilds = new Wilds(seed, rules.Wild, veterans, save?.Herds);
        Depths = new Depths(seed, Wilds);
        LastStep = save?.Step ?? -1;
        Camp = save?.Camp;
        _camps = save?.Camps ?? 0;
        _campGoneOn = save?.CampGoneOn ?? 0;
        _crewsReady = save?.CrewsReady ?? 0;
        _companies = new Companies(save?.Companies);
        _companies.Found(Draw.For(seed, "companies", 0));
        foreach ((string id, double day) in save?.Since ?? new Dictionary<string, double>())
        {
            _since[id] = day;
        }

        foreach (Journey trip in (save?.Journeys ?? new List<Journey>()).Where(j => peddlers.Any(p => p.Id == j.Peddler) && j.From < Towns.Count && j.To < Towns.Count))
        {
            // Partie quittée au milieu d'une escorte : la carriole attend de nouveau le héros au village.
            _journeys.Add(trip.WithHero ? Rewind(trip) : trip);
        }
    }

    public LivingRules Rules { get; }

    public Wilds Wilds { get; }

    /// <summary>Les donjons et ceux qui y vivent.</summary>
    public Depths Depths { get; }

    public IReadOnlyList<Township> Towns { get; }

    public IReadOnlyList<Journey> Journeys => _journeys;

    public BanditCamp? Camp { get; private set; }

    /// <summary>Dernier quart de journée simulé.</summary>
    public int LastStep { get; private set; }

    /// <summary>Une route mène-t-elle droit de l'un à l'autre ? Un colporteur va de voisin en voisin.</summary>
    public Func<int, int, bool> AreNeighbours { get; set; } = (_, _) => true;

    /// <summary>Longueur d'une route entre deux villages, en mètres.</summary>
    public Func<int, int, double> RoadLength { get; set; } = (_, _) => 110;

    /// <summary>Où des bandits pourraient se cacher, au bord d'une route (le terrain décide).</summary>
    public Func<IRandom, HexCoord?> Hideout { get; set; } = _ => null;

    /// <summary>Butin qu'un chasseur tire d'une bête de cette espèce (tiré par l'appelant, d'après les données).</summary>
    public Func<string, IRandom, IEnumerable<(string Item, int Count)>> LootOf { get; set; } = (_, _) => Array.Empty<(string, int)>();

    /// <summary>Armes que des aventuriers vaincus peuvent laisser.</summary>
    public IReadOnlyList<string> Weapons { get; set; } = Array.Empty<string>();

    /// <summary>Le héros voit ce territoire (les querelles s'y jouent pour de vrai).</summary>
    public Func<Herd, bool> IsNear { get; set; } = _ => false;

    private static double Days(double seconds) => seconds / DayClock.DayLengthSeconds;

    // ───────────────────────────── Le temps passe ─────────────────────────────

    /// <summary>Amène le monde jusqu'à ce temps de jeu.</summary>
    /// <param name="now">Temps de jeu cumulé (s).</param>
    /// <param name="hands">Annonces auxquelles personne d'autre ne touche : celles du héros, et des groupes déjà partis.</param>
    /// <returns>Ce qu'on en racontera.</returns>
    public IReadOnlyList<WorldNews> Advance(double now, IReadOnlySet<string>? hands = null)
    {
        hands ??= new HashSet<string>();
        var news = new List<WorldNews>();
        int target = (int)Math.Floor(now / StepSeconds);
        if (LastStep < 0)
        {
            LastStep = target - 1;
        }

        while (LastStep < target)
        {
            Travel((LastStep + 1) * StepSeconds, hands, news);
            LastStep++;
            // Le héros n'a rien vu de ce qui s'est passé pendant qu'il dormait : seul le dernier quart peut se jouer devant lui.
            bool live = LastStep == target;
            foreach (WildEvent e in Wilds.Step(LastStep, live ? IsNear : null))
            {
                if (Tell(e) is { } text)
                {
                    news.Add(new WorldNews(text));
                }
            }

            foreach (DepthEvent e in Depths.Step(LastStep, StepSeconds))
            {
                news.Add(new WorldNews(Notices.Tell(e)));
            }

            foreach (Township town in Towns)
            {
                if (town.IsOpen)
                {
                    town.Step();
                }
                else
                {
                    // Il ne vit pas encore, mais ce qu'on y a pris ou laissé finit par s'arranger.
                    town.Market.Relax(StepSeconds);
                }
            }

            StepBandits(news);
            SendCrews(hands, news);
        }

        Travel(now, hands, news);
        return news;
    }

    /// <summary>
    /// Le joueur était absent : le monde vit sans que rien ne se joue devant le héros, et ce qu'il a promis de
    /// faire l'attend tel quel. L'alpha qu'il traque ne tombe pas sous d'autres griffes, le repaire ne grossit pas.
    /// </summary>
    /// <param name="now">Temps de jeu au retour (s).</param>
    /// <param name="hands">Annonces du héros, et des groupes déjà partis.</param>
    public IReadOnlyList<WorldNews> Sleep(double now, IReadOnlySet<string> hands)
    {
        BanditCamp? promised = Camp is { } camp && hands.Contains(camp.QuestId) ? camp : null;
        Func<Herd, bool> near = IsNear;
        IsNear = _ => false;
        Wilds.IsFrozen = herd => hands.Contains(AlphaPrefix + herd.Land.Id);
        Func<string, bool> held = Depths.IsHeld;
        Depths.IsHeld = id => held(id) || hands.Contains(DelvePrefix + id);
        try
        {
            return Advance(now, hands);
        }
        finally
        {
            IsNear = near;
            Wilds.IsFrozen = null;
            Depths.IsHeld = held;
            Camp = promised ?? Camp;
        }
    }

    private string? Tell(WildEvent e) => e.Kind switch
    {
        // Loin des villages, personne ne l'a vu, donc personne ne le raconte.
        _ when TownNear(e.Herd.Land.Cell) is null => null,
        WildEventKind.Raid when e.Crowned && e.Won => $"{Sentence(e.Herd.Land.Plural)} débordent. Ils ont chassé plus fort qu'eux, et l'un d'eux est devenu un alpha.",
        WildEventKind.Raid when e.Crowned => $"{Sentence(e.Herd.Land.Plural)} ont attaqué plus faible qu'eux, et l'ont regretté. Il y a un alpha chez les autres, maintenant.",
        WildEventKind.Resettled => $"{Sentence(e.Herd.Land.Plural)} sont revenus. On les croyait partis.",
        _ => null,
    };

    private static string Sentence(string plural) => plural.Length == 0 ? plural : $"Des {char.ToLowerInvariant(plural[0])}{plural[1..]}";

    // ───────────────────────────── Bandits ─────────────────────────────

    private void StepBandits(List<WorldNews> news)
    {
        double day = LastStep / 4.0;
        SeededRandom random = Draw.For(_seed, "bandits", LastStep);
        if (Camp is { } camp)
        {
            // Ils attirent du monde tant que personne ne les déloge.
            if (LastStep % 8 == 0 && camp.Strength < Rules.BanditMax)
            {
                Camp = camp with { Strength = camp.Strength + 1 };
            }

            return;
        }

        if (LastStep % 4 != 0 || day < Rules.BanditsFromDay || day < _campGoneOn + 2 || random.Next(0, 100) >= Rules.BanditChance || Hideout(random) is not { } cell)
        {
            return;
        }

        Camp = new BanditCamp(++_camps, cell.Q, cell.R, 3, 20, day);
        news.Add(new WorldNews("Il y a des traces de bottes autour de la route, et aucune ne va jusqu'aux villages. Des bandits, si tu veux mon avis."));
    }

    /// <summary>Un ou plusieurs bandits sont tombés hors de leur repaire.</summary>
    public void BanditFell(int count = 1)
    {
        if (Camp is { } camp)
        {
            // Le repaire n'est détruit que chez lui : il y reste toujours quelqu'un.
            Camp = camp with { Strength = Math.Max(2, camp.Strength - count) };
        }
    }

    /// <summary>Le repaire est détruit : la région respire quelques jours.</summary>
    /// <returns>Le magot qui s'y trouvait.</returns>
    public int DestroyCamp()
    {
        int hoard = Camp?.Hoard ?? 0;
        Camp = null;
        _campGoneOn = LastStep / 4.0;
        return hoard;
    }

    /// <summary>Danger d'une route, de 0 à 1 : les bandits d'abord, puis les meutes qui débordent.</summary>
    public double RoadDanger => Math.Min(0.85, ((Camp?.Strength ?? 0) * 0.09) + (0.03 * Wilds.Herds.Count(h => Wilds.Excess(h) > 1 && TownNear(h.Land.Cell) is not null)));

    // ───────────────────────────── Marchands ─────────────────────────────

    private void Travel(double now, IReadOnlySet<string> hands, List<WorldNews> news)
    {
        // La capitale est trop loin pour les colporteurs : ils font la navette entre les villages.
        List<int> served = Enumerable.Range(0, Towns.Count).Where(IsServed).ToList();
        if (served.Count < 2)
        {
            return;
        }

        foreach (Peddler peddler in _peddlers.Where(p => _journeys.All(j => j.Peddler != p.Id)))
        {
            int first = _journeys.Count % served.Count;
            _journeys.Add(Plan(peddler.Id, served[first], served[(first + 1) % served.Count], 1, now));
        }

        // Dans l'ordre où les choses arrivent : avancer d'un coup ou pas à pas donne le même monde.
        while (true)
        {
            Journey? next = _journeys.Where(j => !j.WithHero && NextEvent(j, hands) <= now).MinBy(j => NextEvent(j, hands));
            if (next is null)
            {
                return;
            }

            double at = NextEvent(next, hands);
            Replace(next, !next.OnRoad ? Depart(next, at) : next.AmbushAt >= 0 ? Ambush(next, news) : Unload(next, at));
        }
    }

    private bool IsServed(int town) => Towns[town].IsOpen && !Towns[town].Plan.IsRemote;

    /// <summary>
    /// Où aller ensuite. Entre deux villages, on fait la navette. Quand d'autres revivent, on n'y retourne pas aussitôt : un
    /// colporteur préfère un village où il n'était pas hier, s'il en existe un au bout d'une route.
    /// </summary>
    private int NextStop(Journey done)
    {
        List<int> near = Enumerable.Range(0, Towns.Count).Where(t => t != done.To && IsServed(t) && AreNeighbours(done.To, t)).ToList();
        List<int> fresh = near.Where(t => t != done.From).ToList();
        return fresh.Count > 0 ? fresh[Draw.For(_seed, "stop" + done.Peddler, done.Trip).Next(0, fresh.Count)] : near.Count > 0 ? near[0] : done.From;
    }

    /// <summary>Prochain moment où ce voyage change : départ, embuscade ou arrivée.</summary>
    private static double NextEvent(Journey trip, IReadOnlySet<string> hands)
    {
        if (!trip.OnRoad)
        {
            // Le héros a promis de venir : on l'attend, un jour au plus.
            return trip.DepartsAt + (hands.Contains(trip.EscortId) ? DayClock.DayLengthSeconds : 0);
        }

        return trip.AmbushAt >= 0 ? trip.DepartsAt + (trip.AmbushAt * (trip.ArrivesAt - trip.DepartsAt)) : trip.ArrivesAt;
    }

    private Journey Plan(string peddler, int from, int to, int number, double now)
    {
        SeededRandom random = Draw.For(_seed, "trip" + peddler, number);
        bool afraid = RoadDanger >= 0.2 && Towns[from].HasBoard;
        // Le temps que quelqu'un lise son annonce.
        double rest = (Rules.RestDays * (0.7 + (random.Next(0, 61) / 100.0))) + (afraid ? 0.8 : 0);
        return new Journey { Peddler = peddler, From = from, To = to, Trip = number, DepartsAt = now + (rest * DayClock.DayLengthSeconds), WantsEscort = afraid };
    }

    /// <summary>La carriole part, chargée. Le héros est du voyage si on le dit.</summary>
    private Journey Depart(Journey trip, double now, bool withHero = false)
    {
        SeededRandom random = Draw.For(_seed, "road" + trip.Peddler, trip.Trip);
        bool ambushed = random.Next(0, 100) < RoadDanger * 100;
        double at = 0.3 + (random.Next(0, 41) / 100.0);
        return trip with
        {
            OnRoad = true,
            WithHero = withHero,
            DepartsAt = now,
            ArrivesAt = now + (RoadLength(trip.From, trip.To) / Rules.CartSpeed),
            Cargo = Freight.Load(Towns[trip.From], Towns[trip.To], _goods.Values),
            AmbushAt = ambushed && Camp is not null ? at : -1,
        };
    }

    private Journey Rewind(Journey trip)
    {
        foreach ((string id, int count) in trip.Cargo)
        {
            Towns[trip.From].Market.Flow(id, count);
        }

        return trip with { OnRoad = false, WithHero = false, AmbushAt = -1, Cargo = new Dictionary<string, int>() };
    }

    private Journey Unload(Journey trip, double now)
    {
        foreach ((string id, int count) in trip.Cargo)
        {
            Towns[trip.To].Market.Flow(id, count);
        }

        return Plan(trip.Peddler, trip.To, NextStop(trip), trip.Trip + 1, now);
    }

    private Journey Ambush(Journey trip, List<WorldNews> news)
    {
        string name = PeddlerOf(trip)?.Name ?? "Un marchand";
        bool saved = Draw.For(_seed, "ambush" + trip.Peddler, trip.Trip).Next(0, 100) < (trip.Guarded ? 75 : 20);
        if (saved)
        {
            BanditFell();
            news.Add(new WorldNews($"{name} s'est fait attaquer sur la route. Les bandits sont repartis plus vite qu'ils n'étaient venus."));
            return trip with { AmbushAt = -1 };
        }

        news.Add(new WorldNews($"{name} est arrivé les mains vides. Des bandits, sur la route. Attends-toi à voir les prix monter."));
        return Stolen(trip);
    }

    private Journey Stolen(Journey trip)
    {
        if (Camp is { } camp)
        {
            int value = trip.Cargo.Sum(c => c.Value * (_goods.GetValueOrDefault(c.Key)?.Price ?? 1));
            Camp = camp with { Hoard = camp.Hoard + (value / 2), Strength = Math.Min(Rules.BanditMax, camp.Strength + 1) };
        }

        return trip with { AmbushAt = -1, Cargo = new Dictionary<string, int>() };
    }

    public Peddler? PeddlerOf(Journey trip) => _peddlers.FirstOrDefault(p => p.Id == trip.Peddler);

    public Journey? JourneyFor(string escortId) => _journeys.FirstOrDefault(j => j.EscortId == escortId);

    private void Replace(Journey old, Journey now) => _journeys[_journeys.IndexOf(old)] = now;

    /// <summary>Le héros se présente : la carriole part avec lui.</summary>
    public Journey? DepartWithHero(string escortId, double now)
    {
        if (JourneyFor(escortId) is not { OnRoad: false } trip)
        {
            return null;
        }

        Journey gone = Depart(trip, now, withHero: true);
        if (gone.AmbushAt < 0 && Camp is not null)
        {
            // On n'engage pas une escorte pour une route tranquille : tant qu'il y a des bandits, ils tentent leur chance.
            gone = gone with { AmbushAt = 0.5 };
        }

        Replace(trip, gone);
        return gone;
    }

    /// <summary>L'escorte du héros est finie : la carriole est arrivée, ou elle a tout perdu.</summary>
    public void EndEscort(string escortId, bool arrived, double now)
    {
        if (JourneyFor(escortId) is not { } trip)
        {
            return;
        }

        Replace(trip, Unload(arrived ? trip : Stolen(trip), now));
    }

    /// <summary>Des bandits barrent la route d'une carriole sous les yeux du héros : l'issue l'attend.</summary>
    public void HoldAmbush(string escortId)
    {
        if (JourneyFor(escortId) is { OnRoad: true, AmbushAt: >= 0, WithHero: false } trip)
        {
            Replace(trip, trip with { WithHero = true });
        }
    }

    /// <summary>L'embuscade est finie : la carriole repart d'où elle était, avec ou sans ses ballots.</summary>
    public void ReleaseAmbush(string escortId, bool saved, double now)
    {
        if (JourneyFor(escortId) is not { WithHero: true, AmbushAt: >= 0 } trip)
        {
            return;
        }

        double length = trip.ArrivesAt - trip.DepartsAt;
        double left = now - (trip.AmbushAt * length);
        Replace(trip, (saved ? trip with { AmbushAt = -1 } : Stolen(trip)) with { WithHero = false, DepartsAt = left, ArrivesAt = left + length });
    }

    /// <summary>Une carriole seule échappe à ses bandits, ou pas : cela s'est joué devant le héros.</summary>
    public void SettleAmbush(string escortId, bool saved)
    {
        if (JourneyFor(escortId) is { } trip)
        {
            Replace(trip, saved ? trip with { AmbushAt = -1 } : Stolen(trip));
        }
    }

    /// <summary>Vend ou achète à une carriole en route.</summary>
    public bool Trade(string escortId, string item, int count)
    {
        if (JourneyFor(escortId) is not { } trip || trip.Cargo.GetValueOrDefault(item) + count < 0)
        {
            return false;
        }

        var cargo = new Dictionary<string, int>(trip.Cargo) { [item] = trip.Cargo.GetValueOrDefault(item) + count };
        if (cargo[item] == 0)
        {
            cargo.Remove(item);
        }

        Replace(trip, trip with { Cargo = cargo });
        return true;
    }

    // ───────────────────────────── Ennuis et annonces ─────────────────────────────

    /// <summary>Le village que regarde une dalle, si elle est à portée de ses aventuriers.</summary>
    public int? TownNear(HexCoord cell)
    {
        int best = -1;
        int distance = Rules.Reach + 1;
        for (int i = 0; i < Towns.Count; i++)
        {
            int away = Towns[i].Plan.Cell.DistanceTo(cell);
            if (away < distance && Towns[i] is { IsOpen: true, HasBoard: true })
            {
                (best, distance) = (i, away);
            }
        }

        return best < 0 ? null : best;
    }

    /// <summary>Tout ce qui ne va pas en ce moment, du plus grave au moins grave.</summary>
    public IReadOnlyList<Trouble> Troubles()
    {
        var found = new List<Trouble>();
        foreach (Herd herd in Wilds.Herds)
        {
            if (TownNear(herd.Land.Cell) is not { } town)
            {
                continue;
            }

            int excess = Wilds.Excess(herd);
            if (excess >= 2)
            {
                found.Add(new Trouble(TroubleKind.Crowding, town, herd.Land.Id, 2 + (6.0 * excess / Wilds.Capacity(herd.Land)), Notices.Cull(herd, Wilds)));
            }

            if (Wilds.Veterans.Of(herd.Land.LairKey) is { } alpha && herd.Population > 0 && (alpha.Spoil is not null || alpha.Levels > 1))
            {
                found.Add(new Trouble(TroubleKind.Alpha, town, herd.Land.Id, 4 + (alpha.Levels * 0.8) + (alpha.Spoil is null ? 0 : 2), Notices.Alpha(herd, alpha, Wilds)));
            }
        }

        // Une espèce qui déborde en plusieurs endroits ne fait qu'une annonce : la pire.
        found = found.GroupBy(t => t.Quest.Id).Select(g => g.MaxBy(t => t.Gravity)!).ToList();

        for (int i = 0; i < Towns.Count; i++)
        {
            if (!Towns[i].IsOpen || !Towns[i].HasBoard)
            {
                continue;
            }

            foreach ((string id, double normal) in Towns[i].Market.Normal)
            {
                double scarcity = Towns[i].Market.Scarcity(id);
                if (scarcity >= Rules.ShortageFactor && _goods.TryGetValue(id, out Good? good) && !good.Gear)
                {
                    found.Add(new Trouble(TroubleKind.Shortage, i, id, 1 + (4 * (scarcity - 1)) + (Towns[i].UserOf(id) is null ? 0 : 1), Notices.Need(Towns[i], good, normal, scarcity)));
                }
            }
        }

        foreach (Delve land in Depths.Lands.Where(Depths.IsWorrying))
        {
            // Même lointain, un donjon qui déborde regarde quelqu'un : le village le plus proche.
            int town = Enumerable.Range(0, Towns.Count).Where(i => Towns[i] is { IsOpen: true, HasBoard: true }).MinBy(i => Towns[i].Plan.Cell.DistanceTo(land.Cell));
            found.Add(new Trouble(TroubleKind.Depths, town, land.Id, 3 + (4 * Math.Max(0, Depths.Crowding(land) - 1)) + (0.6 * Depths.Outside(land)), Notices.Delve(land, Depths)));
        }

        if (Camp is { } camp && TownNear(camp.Cell) is { } near)
        {
            found.Add(new Trouble(TroubleKind.Bandits, near, camp.QuestId, 4 + (camp.Strength * 0.6), Notices.Lair(camp)));
        }

        foreach (Journey trip in _journeys.Where(j => j is { OnRoad: false, WantsEscort: true }))
        {
            found.Add(new Trouble(TroubleKind.Escort, trip.From, trip.EscortId, 7, Notices.Escort(trip, PeddlerOf(trip)?.Name ?? "Un marchand", Towns[trip.To].Plan.Name, RoadDanger)));
        }

        return found.OrderByDescending(t => t.Gravity).ThenBy(t => t.Quest.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Ce qui mérite un papier au tableau : les plus graves d'abord, avec un avantage à ce qui est déjà
    /// affiché, pour que le tableau ne clignote pas. Une seule annonce est rouge : si tout presse, rien ne presse.
    /// </summary>
    public IReadOnlyList<Trouble> Notable(IReadOnlySet<string> posted, IReadOnlySet<string> away)
    {
        var perTown = new int[Towns.Count];
        var chosen = new List<Trouble>();
        foreach (Trouble t in Troubles().Where(t => !away.Contains(t.Quest.Id)).OrderByDescending(t => t.Gravity * (posted.Contains(t.Quest.Id) ? 1.3 : 1)))
        {
            if (chosen.Count < Rules.MaxPosted && perTown[t.Town] < Rules.MaxPerTown && chosen.Count(c => c.Kind == t.Kind) < Rules.MaxPerKind)
            {
                perTown[t.Town]++;
                QuestDefinition quest = t.Quest with { Village = Towns[t.Town].Plan.Id, Urgent = chosen.Count == 0 && t.Gravity >= 6 };
                chosen.Add(t with { Quest = quest });
            }
        }

        return chosen;
    }

    // ───────────────────────────── Les autres aventuriers ─────────────────────────────

    /// <summary>
    /// Sorties d'aventuriers par jour. Elles montent avec la part de bêtes en trop autour des villages et le
    /// nombre d'ennuis qui traînent : plus le monde penche, plus il se redresse fort.
    /// </summary>
    public double CrewsPerDay
    {
        get
        {
            List<Herd> near = Wilds.Herds.Where(h => TownNear(h.Land.Cell) is not null).ToList();
            double pressure = near.Sum(h => Wilds.Excess(h)) / Math.Max(1.0, near.Sum(h => Wilds.Capacity(h.Land)));
            return Math.Min(Rules.PanicCrews, Rules.CalmCrews + (6.0 * pressure) + (0.15 * Troubles().Count));
        }
    }

    private void SendCrews(IReadOnlySet<string> hands, List<WorldNews> news)
    {
        double day = LastStep / 4.0;
        IReadOnlyList<Trouble> troubles = Troubles();
        HashSet<string> alive = troubles.Select(t => t.Quest.Id).ToHashSet();
        foreach (string gone in _since.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            _since.Remove(gone);
        }

        troubles.Select(t => t.Quest.Id).ToList().ForEach(id => _since.TryAdd(id, day));
        _crewsReady = Math.Min(3, _crewsReady + (CrewsPerDay / 4.0));
        _companies.Rest(Draw.For(_seed, "companies", LastStep + 1));
        foreach (Trouble trouble in troubles.Where(t => !hands.Contains(t.Quest.Id)))
        {
            if (_crewsReady < 1)
            {
                break;
            }

            // Une escorte n'attend pas ; le reste laisse au héros le temps de lire le tableau.
            double patience = trouble.Kind switch { TroubleKind.Escort => 0.7, TroubleKind.Bandits => Rules.HeroFirstDays * 3, TroubleKind.Depths => Rules.HeroFirstDays * 2.5, _ => Rules.HeroFirstDays };
            if (day - _since[trouble.Quest.Id] < patience)
            {
                continue;
            }

            SeededRandom random = Draw.For(_seed, "crew" + trouble.Quest.Id, LastStep);
            if (_companies.Pick(trouble.Quest.MinRank, OnMap, random) is not { } company)
            {
                continue;
            }

            _crewsReady -= 1;
            (int heads, int extra) = Opposition(trouble.Kind);
            IReadOnlyList<CrewBattle.Fighter> foes = CrewBattle.FoesOf(trouble.Quest.MinRank, heads, extra, random);
            Engagement engagement = _companies.Engage(company, foes, random, DayClock.Day(LastStep * StepSeconds));
            if (engagement.Declined)
            {
                continue;
            }

            Resolve(trouble, engagement.Won, lost: engagement.Died, company.Name, random, news, CrewBattle.Reward(engagement.Odds));
            if (engagement.PromotedTo is { } rank)
            {
                news.Add(new WorldNews($"{company.Name} ont gagné le rang {rank}. Le tableau de la guilde les a remarqués."));
            }
        }
    }

    /// <summary>
    /// Qui se dresse en face, et de combien de niveaux au-dessus. Le nombre écrit sur l'annonce n'est pas celui des
    /// ennemis (huit sacs de farine ne mordent pas), et une chasse se fait par petits groupes.
    /// </summary>
    private static (int Heads, int Extra) Opposition(TroubleKind kind) => kind switch
    {
        TroubleKind.Shortage => (1, 0),
        TroubleKind.Escort => (2, 0),
        TroubleKind.Alpha => (2, 1),
        TroubleKind.Bandits or TroubleKind.Depths => (3, 1),
        _ => (2, 1),
    };

    /// <summary>D'autres que le héros se sont chargés d'une annonce : le monde en porte la trace.</summary>
    /// <param name="questId">L'annonce.</param>
    /// <param name="won">Ils ont réussi.</param>
    /// <param name="lost">Personne n'est revenu.</param>
    /// <param name="party">Leur nom.</param>
    /// <param name="salt">Distingue ce tirage des autres.</param>
    public IReadOnlyList<WorldNews> ResolveByOthers(string questId, bool won, bool lost, string party, int salt)
    {
        var news = new List<WorldNews>();
        if (Troubles().FirstOrDefault(t => t.Quest.Id == questId) is { } trouble)
        {
            Resolve(trouble, won, lost, party, Draw.For(_seed, "others" + questId, salt), news);
        }

        return news;
    }

    private void Resolve(Trouble trouble, bool won, bool lost, string party, SeededRandom random, List<WorldNews> news, double reward = 1.0)
    {
        Township town = Towns[trouble.Town];
        double day = LastStep / 4.0;
        // La prime du risque : une annonce tentée contre de mauvaises chances rapporte davantage de butin.
        int Scaled(int count) => Math.Max(1, (int)Math.Round(count * reward));
        if (trouble.Kind is TroubleKind.Crowding or TroubleKind.Alpha && Wilds.Of(trouble.Subject) is { } herd)
        {
            if (won)
            {
                bool alpha = trouble.Kind == TroubleKind.Alpha;
                int slain = Wilds.Hunt(herd, alpha ? 1 : trouble.Quest.Count, day);
                if (alpha)
                {
                    Wilds.Veterans.Slain(herd.Land.LairKey);
                    news.Add(new WorldNews($"{party} ont eu l'alpha des {Lower(herd.Land.Plural)}. Ils n'ont pas payé un verre de la soirée."));
                }

                SellLoot(party, town, herd.Land.Species, Scaled(slain), random);
                BuyGear(party, town, random);
            }
            else if (lost)
            {
                Wilds.Crown(herd, party, rival: false, NewSpoil(party, random));
                news.Add(new WorldNews($"{party} sont partis chez les {Lower(herd.Land.Plural)}. Il y en a un, là-bas, qui se promène avec une de leurs armes."));
            }

            return;
        }

        switch (trouble.Kind)
        {
            case TroubleKind.Shortage when won:
                town.Market.Flow(trouble.Subject, trouble.Quest.Count);
                break;
            case TroubleKind.Depths when Depths.Lands.FirstOrDefault(l => l.Id == trouble.Subject) is { } land && (won || lost):
                if (won)
                {
                    SellLoot(party, town, land.Species, Scaled(Math.Max(1, Depths.Thin(land, day) / 2)), random);
                    BuyGear(party, town, random);
                }

                news.Add(new WorldNews(won
                    ? $"{party} sont remontés de {land.Name}. Ils ont fait de la place. Au fond, il y a une porte. Ils n'ont pas osé l'ouvrir."
                    : $"{party} sont descendus dans {land.Name}. On attend toujours."));
                break;
            case TroubleKind.Bandits when won:
                DestroyCamp();
                news.Add(new WorldNews($"{party} ont vidé le repaire des bandits. La route est libre, pour l'instant."));
                BuyGear(party, town, random);
                break;
            case TroubleKind.Bandits when lost && Camp is { } camp:
                Camp = camp with { Strength = Math.Min(Rules.BanditMax, camp.Strength + 1), Hoard = camp.Hoard + 60 };
                news.Add(new WorldNews($"{party} sont allés déloger les bandits. Ce sont les bandits qui ont récupéré l'équipement."));
                break;
            case TroubleKind.Escort when JourneyFor(trouble.Subject) is { } trip:
                Replace(trip, trip with { Guarded = true, WantsEscort = false });
                break;
        }
    }

    /// <summary>
    /// Un groupe parti avec un papier du tableau est rentré, ou pas. Une annonce née du monde le change ; une
    /// chasse ordinaire aussi : du gibier en moins, ou un alpha en plus.
    /// </summary>
    public IReadOnlyList<WorldNews> Returned(QuestDefinition quest, bool won, bool lost, string party, int town, int salt)
    {
        IReadOnlyList<WorldNews> news = ResolveByOthers(quest.Id, won, lost, party, salt);
        if (quest.Kind != QuestKind.Hunt || quest.Village.Length > 0)
        {
            return news;
        }

        if (lost)
        {
            LostHunting(quest.TargetId, party, town, salt);
        }
        else if (won && Nearest(quest.TargetId, town) is { } herd)
        {
            int slain = Wilds.Hunt(herd, quest.Count, LastStep / 4.0);
            SellLoot(party, Towns[town], quest.TargetId, slain, Draw.For(_seed, "back" + quest.Id, salt));
        }

        return news;
    }

    private Herd? Nearest(string species, int town)
        => Wilds.Herds.Where(h => h.Population > 0 && h.Land.Species == species).MinBy(h => h.Land.Cell.DistanceTo(Towns[town].Plan.Cell));

    /// <summary>Un groupe parti chasser cette espèce n'est pas revenu : quelque part, un monstre en a tiré des leçons.</summary>
    public void LostHunting(string species, string party, int town, int salt)
    {
        if (Nearest(species, town) is { } herd)
        {
            Wilds.Crown(herd, party, rival: false, NewSpoil(party, Draw.For(_seed, "lost" + species, salt)));
        }
    }

    /// <summary>L'arme que laissent des aventuriers vaincus.</summary>
    public Spoil? NewSpoil(string party, IRandom random) => Weapons.Count > 0 ? new Spoil(Weapons[random.Next(0, Weapons.Count)], party) : null;

    private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    private readonly Dictionary<string, PartyPack> _packs = new(StringComparer.Ordinal);

    /// <summary>Les sacs des groupes encore debout : ce que portait un groupe tombé est resté là-bas.</summary>
    public IEnumerable<PartyPack> Packs => _packs.Values.Where(p => !_companies.All.Any(c => c.Name == p.Party) || _companies.All.Any(c => c.Alive && c.Name == p.Party)).OrderBy(p => p.Party, StringComparer.Ordinal);

    /// <summary>Le sac et la bourse de ce groupe.</summary>
    public PartyPack PackOf(string party) => _packs.TryGetValue(party, out PartyPack? pack) ? pack : _packs[party] = new PartyPack { Party = party };

    /// <summary>Un groupe se sert dans un butin que le héros a laissé.</summary>
    public void Pocket(string party, LootHeap heap)
    {
        PartyPack pack = PackOf(party);
        pack.Copper += heap.Copper;
        foreach ((string id, int count) in heap.Items)
        {
            pack.Add(id, count);
        }

        heap.Weapons.ForEach(w => pack.Add("w:" + w, 1));
    }

    private int PriceOf(string id) => _goods.GetValueOrDefault(id)?.Price ?? 0;

    /// <summary>Un groupe rentre de la chasse : il vend ce qui se vend bien, et garde le reste pour une autre ville.</summary>
    /// <param name="party">Le groupe.</param>
    /// <param name="town">Où il vend.</param>
    /// <param name="species">Ce qu'il a chassé.</param>
    /// <param name="count">Combien il en a eu.</param>
    /// <param name="random">Ce que les bêtes portaient.</param>
    public void SellLoot(string party, Township town, string species, int count, IRandom random)
    {
        PartyPack pack = PackOf(party);
        for (int i = 0; i < count; i++)
        {
            foreach ((string item, int pieces) in LootOf(species, random))
            {
                pack.Add(item, pieces);
            }
        }

        pack.SellAt(town.Market, PriceOf);
    }

    /// <summary>Et s'équipe avec l'argent : l'étal se vide de ce qui lui sert, s'il peut le payer.</summary>
    public void BuyGear(string party, Township town, IRandom random)
    {
        PartyPack pack = PackOf(party);
        pack.BuyAt(town.Market, _goods.Values.Where(g => g.Gear), random);
        pack.ShedAt(town.Market, PriceOf);
        pack.LiveWell(_companies.All.FirstOrDefault(c => c.Alive && c.Name == party)?.Size ?? 3);
    }

    /// <summary>Groupes visibles sur la carte (par leur nom) : leurs combats y sont joués, pas calculés.</summary>
    public Func<string, bool> OnMap { get; set; } = _ => false;

    /// <summary>Les compagnies d'aventuriers du monde.</summary>
    public Companies Companies => _companies;

    public LivingSave Capture() => new()
    {
        Step = LastStep,
        Herds = Wilds.Capture(),
        Journeys = _journeys.ToList(),
        Camp = Camp,
        Camps = _camps,
        CampGoneOn = _campGoneOn,
        CrewsReady = Math.Round(_crewsReady, 3),
        Companies = _companies.All.ToList(),
        Packs = Packs.ToList(),
        Since = _since.OrderBy(s => s.Key, StringComparer.Ordinal).ToDictionary(s => s.Key, s => s.Value),
    };
}

/// <summary>Le monde vivant dans une sauvegarde. Les stocks sont avec les villages.</summary>
public sealed record LivingSave
{
    public int Step { get; init; } = -1;

    public List<HerdSave> Herds { get; init; } = new();

    public List<Journey> Journeys { get; init; } = new();

    public BanditCamp? Camp { get; init; }

    public int Camps { get; init; }

    public double CampGoneOn { get; init; }

    public double CrewsReady { get; init; }

    /// <summary>Les compagnies du monde, vivantes ou tombées.</summary>
    public List<CompanyState> Companies { get; init; } = new();

    /// <summary>Sacs et bourses des groupes d'aventuriers.</summary>
    public List<PartyPack> Packs { get; init; } = new();

    /// <summary>Jour où chaque ennui a commencé.</summary>
    public Dictionary<string, double> Since { get; init; } = new();
}
