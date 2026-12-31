using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// La route entre les villages (demande de l'auteur du 24/12/2026) : les carrioles des marchands itinérants,
/// les bandits qui les attendent, et les escortes du héros, assis à côté du cocher ou en suivant.
/// </summary>
/// <remarks>Qui part, quand, avec quoi et s'il y a une embuscade : <see cref="LivingWorld"/>. Ici, on le montre.</remarks>
public partial class WorldController
{
    /// <summary>D'aussi loin, une carriole se met à exister.</summary>
    private const float CaravanSight = 85f;

    /// <summary>Une escorte va d'un bon pas : le voyage dure une petite minute.</summary>
    private const float EscortPace = 2.8f;

    /// <summary>Au-delà, on n'escorte plus personne.</summary>
    private const float EscortReach = 25f;

    /// <summary>Temps laissé pour revenir près de la carriole (s).</summary>
    private const double EscortGrace = 20;

    /// <summary>Temps laissé au héros pour se mêler d'une attaque qu'il voit (s).</summary>
    private const double RescueTime = 16;

    private sealed class Caravan
    {
        public required string Id { get; init; }

        public required PeddlerResource Who { get; init; }

        public required CartView View { get; init; }

        public required List<Vector3> Road { get; init; }

        public required float Length { get; init; }

        /// <summary>Chemin parcouru, en mètres.</summary>
        public float At { get; set; }

        /// <summary>Le héros l'accompagne.</summary>
        public bool Escorted { get; set; }

        /// <summary>Depuis quand le héros est trop loin.</summary>
        public double? AloneSince { get; set; }

        public double NextWordAt { get; set; }

        public int Words { get; set; }

        /// <summary>Bandits qui lui barrent la route.</summary>
        public List<WorldMonster> Attackers { get; } = new();

        public double RescueUntil { get; set; }

        /// <summary>Arrivée : elle s'attarde un peu devant le portail.</summary>
        public double? LeavesAt { get; set; }
    }

    private readonly List<Caravan> _caravans = new();
    private readonly Dictionary<(int From, int To), List<Vector3>> _roads = new();
    private readonly List<WorldMonster> _sentinels = new();

    /// <summary>Ceux qui guettent les passants au bord du chemin, loin du trou.</summary>
    private readonly List<WorldMonster> _lookouts = new();

    /// <summary>Jusqu'où (en dalles) les bandits vont chercher un chemin à guetter.</summary>
    private const int LookoutReach = 12;
    private Caravan? _aboard;
    private Caravan? _roadFight;
    private double _nextRoadAt;
    private int _sentinelStep = -1;
    private int _lookoutStep = -4;

    /// <summary>Assis à côté du cocher.</summary>
    private bool InCart => _aboard is not null;

    private float Distance(Caravan caravan) => Flat2(caravan.View.GlobalPosition - _heroView.GlobalPosition).Length();

    // ───────────────────────────── La route ─────────────────────────────

    /// <summary>De portail à portail : on contourne le village de départ, puis on suit le chemin de terre.</summary>
    private List<Vector3> RoadBetween(int from, int to)
    {
        if (_roads.TryGetValue((from, to), out List<Vector3>? known))
        {
            return known;
        }

        if (_roads.TryGetValue((to, from), out List<Vector3>? back))
        {
            return _roads[(from, to)] = Enumerable.Reverse(back).ToList();
        }

        Vec2 a = Grid.Layout.HexToWorld(_settlements[from].Cell), b = Grid.Layout.HexToWorld(_settlements[to].Cell);
        // Les villages n'ont pas tous la même taille : on contourne chacun à la sienne.
        float ringA = VillagePlan.Of(_settlements[from].Data.Layout).Radius + Bypass, ringB = VillagePlan.Of(_settlements[to].Data.Layout).Radius + Bypass;
        // Le chemin remplace le tour du village une fois assez loin ; s'il le frôle encore ensuite, on ne le coupe pas.
        List<Vec2> track = Track(from, to).SkipWhile(p => Vec2.Distance(p, a) <= ringA + Merge).Reverse().SkipWhile(p => Vec2.Distance(p, b) <= ringB + Merge).Reverse().ToList();
        var points = new List<Vec2>();
        points.AddRange(AroundVillage(from, track.Count > 0 ? track[0] : b, ringA));
        points.AddRange(track);
        points.AddRange(Enumerable.Reverse(AroundVillage(to, track.Count > 0 ? track[^1] : a, ringB).ToList()));

        // Un point par mètre environ, coins arrondis : une carriole ne tourne pas sur place.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 1; i < points.Count - 1; i++)
            {
                points[i] = (points[i - 1] + (points[i] * 2f) + points[i + 1]) / 4f;
            }
        }

        return _roads[(from, to)] = points.Select(p => new Vector3(p.X, 0f, p.Y)).ToList();
    }

    /// <summary>Les dalles où les chemins se rejoignent, d'un village jusqu'au point de départ (voir <c>Roads()</c>).</summary>
    private List<HexCoord> WayHome(int index)
    {
        var way = new List<HexCoord> { _settlements[index].Cell };
        while (_settlements.FirstOrDefault(s => s.Cell == way[^1]) is { } town)
        {
            way.Add(town.Data.IsFallen ? RoadOrigin(town) : town.Index == 0 ? HexCoord.Zero : _settlements[town.Index - 1].Cell);
        }

        return way;
    }

    /// <summary>Les dalles où l'on passe de l'un à l'autre, sans jamais quitter les chemins.</summary>
    private List<HexCoord> Junctions(int from, int to)
    {
        List<HexCoord> away = WayHome(from), back = WayHome(to);
        HexCoord fork = away.First(back.Contains);
        return away.TakeWhile(c => c != fork).Append(fork).Concat(Enumerable.Reverse(back.TakeWhile(c => c != fork).ToList())).ToList();
    }

    /// <summary>Peut-on aller de l'un à l'autre sans traverser un troisième village ?</summary>
    private bool AreNeighbours(int from, int to) => from != to && Junctions(from, to).Skip(1).SkipLast(1).All(c => _settlements.All(s => s.Cell != c));

    /// <summary>Le chemin de terre, méandres compris, un point par mètre ou deux.</summary>
    private IEnumerable<Vec2> Track(int from, int to)
    {
        List<HexCoord> stops = Junctions(from, to);
        for (int i = 1; i < stops.Count; i++)
        {
            // Chaque tronçon est tracé en s'éloignant du départ : ses méandres dépendent du sens.
            bool outward = WayHome(to).Contains(stops[i]) && !WayHome(from).Contains(stops[i]);
            (HexCoord near, HexCoord far) = outward ? (stops[i - 1], stops[i]) : (stops[i], stops[i - 1]);
            Vec2 a = Grid.Layout.HexToWorld(near), b = Grid.Layout.HexToWorld(far);
            int steps = Mathf.Max(10, Mathf.CeilToInt(Vec2.Distance(a, b) / 1.5f));
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                yield return Grid.Terrain!.Relief.RoadPoint(a, b, outward ? t : 1f - t);
            }
        }
    }

    /// <summary>Du portail au chemin, en suivant le mur du village par le plus court côté.</summary>
    private IEnumerable<Vec2> AroundVillage(int index, Vec2 toward, float ring)
    {
        Vec2 center = Grid.Layout.HexToWorld(_settlements[index].Cell);
        float gate = YawOf(_settlements[index]);
        Vec2 way = toward - center;
        float turn = Mathf.Wrap(Mathf.Atan2(way.X, way.Y) - gate, -Mathf.Pi, Mathf.Pi);
        int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(turn) * ring / 1.5f));
        for (int i = 0; i <= steps; i++)
        {
            Vec2 at = center + AroundWall(gate, turn, (float)i / steps, ring);
            if (i == 0)
            {
                // Du portail jusqu'au chemin qui fait le tour.
                int strides = Mathf.CeilToInt((Merge + 3f) / 1.5f);
                for (int k = 0; k < strides; k++)
                {
                    Vec2 street = center + (Vec2.Normalize(at - center) * (ring - 3f + ((Merge + 3f) * k / strides)));
                    yield return Grid.Terrain!.Relief.RoadPoint(street, street, 0f);
                }
            }

            yield return Grid.Terrain!.Relief.RoadPoint(at, at, 0f);
        }
    }

    private static float LengthOf(List<Vector3> road) => road.Skip(1).Zip(road, (next, before) => next.DistanceTo(before)).Sum();

    private static Vector3 PointAt(List<Vector3> road, float at)
    {
        for (int i = 1; i < road.Count; i++)
        {
            float step = road[i].DistanceTo(road[i - 1]);
            if (at <= step)
            {
                return road[i - 1].Lerp(road[i], step < 1e-4f ? 0f : Mathf.Max(0f, at / step));
            }

            at -= step;
        }

        return road[^1];
    }

    // ───────────────────────────── Carrioles ─────────────────────────────

    private void TickRoad(float delta)
    {
        if (_living is not { } living || IsGuest)
        {
            return;
        }

        if (_time >= _nextRoadAt)
        {
            _nextRoadAt = _time + 0.5;
            RefreshCaravans(living);
            RefreshLair();
            RefreshGates();
            TickEncounters();
            TickTrails(0.5);
            TickStories();
            PostSentinels(living);
        }

        foreach (Caravan caravan in _caravans.ToList())
        {
            if (caravan.Escorted)
            {
                TickEscort(caravan, living, delta);
                if (_combat is not null)
                {
                    return;
                }
            }
            else
            {
                TickCaravan(caravan, living, delta);
            }
        }
    }

    private void RefreshCaravans(LivingWorld living)
    {
        foreach (Journey trip in living.Journeys.Where(j => (j.OnRoad || j.WantsEscort) && !j.WithHero && _caravans.All(c => c.Id != j.EscortId)))
        {
            List<Vector3> road = RoadBetween(trip.From, trip.To);
            float length = LengthOf(road);
            float at = (float)trip.Progress(PlaySeconds) * length;
            Vector3 spot = PointAt(road, at);
            if (Flat2(spot - _heroView.GlobalPosition).Length() > CaravanSight || !_map.Contains(Grid.WorldToCell(spot))
                || Catalog.Living?.Peddlers.FirstOrDefault(p => p.Id == trip.Peddler) is not { Visual: { } look } who || Catalog.Living.Horse is not { } horse)
            {
                continue;
            }

            CartView view = CartView.Create(look, horse, who.Name);
            AddChild(view);
            var caravan = new Caravan { Id = trip.EscortId, Who = who, View = view, Road = road, Length = length, At = at };
            _caravans.Add(caravan);
            Place(caravan, 0f);
        }

        foreach (Caravan gone in _caravans.Where(c => !c.Escorted && c.Attackers.Count == 0
            && (c.LeavesAt is { } leaves ? _time > leaves : living.JourneyFor(c.Id) is null || Distance(c) > CaravanSight + 15f)).ToList())
        {
            gone.View.QueueFree();
            _caravans.Remove(gone);
        }

        foreach (Caravan caravan in _caravans)
        {
            caravan.View.Show(caravan.Escorted || _fog.IsVisible(Grid.WorldToCell(caravan.View.GlobalPosition)));
        }
    }

    private void Place(Caravan caravan, float moved)
        => caravan.View.Drive(PointAt(caravan.Road, caravan.At), PointAt(caravan.Road, Mathf.Min(caravan.Length, caravan.At + 1.5f)) is var ahead && caravan.At < caravan.Length - 0.1f ? ahead : caravan.Road[^1] + (caravan.Road[^1] - caravan.Road[^3]), moved, Grid.OnGround);

    private void TickCaravan(Caravan caravan, LivingWorld living, float delta)
    {
        if (living.JourneyFor(caravan.Id) is not { } trip)
        {
            caravan.LeavesAt ??= _time + 5;
            return;
        }

        if (caravan.Attackers.Count > 0)
        {
            if (_time > caravan.RescueUntil)
            {
                // Personne n'est venu. Cela s'est joué sans le héros, mais sous ses yeux.
                bool lucky = Draw.For(Seed, "witness" + trip.Peddler, trip.Trip).Next(0, 100) < (trip.Guarded ? 75 : 20);
                caravan.View.Driver.Say(lucky ? "« Et ne revenez pas ! »" : "« Prenez tout ! Prenez, et partez ! »");
                EndAttack(caravan, lucky);
            }

            Place(caravan, 0f);
            return;
        }

        // Sous les yeux du héros, l'embuscade devient vraie : il peut s'en mêler.
        double progress = trip.Progress(PlaySeconds);
        if (trip is { OnRoad: true, AmbushAt: >= 0, WithHero: false } && progress >= trip.AmbushAt - 0.04 && caravan.View.Visible && Distance(caravan) < 55f && living.Camp is { } camp)
        {
            living.HoldAmbush(caravan.Id);
            Surround(caravan, camp, 2);
            caravan.RescueUntil = _time + RescueTime;
            caravan.View.Driver.Say("« À l'aide ! Des bandits ! »");
            Log.Info(LogCategory, $"{caravan.Who.Name} est attaqué(e) sur la route, à {Distance(caravan):0} m du héros.");
            return;
        }

        // Une fenêtre ouverte n'arrête pas le monde : la carriole rattrape son retard en trottant.
        float wanted = (float)progress * caravan.Length;
        float before = caravan.At;
        caravan.At = Mathf.MoveToward(caravan.At, wanted, (float)living.Rules.CartSpeed * 2f * delta);
        Place(caravan, caravan.At - before);
    }

    /// <summary>Des bandits sortent des fourrés, de part et d'autre de la carriole.</summary>
    private void Surround(Caravan caravan, BanditCamp camp, int count)
    {
        for (int i = 0; i < count && Catalog.Living is { Thug: { } thug } data; i++)
        {
            WorldMonster man = Outlaw(i == 1 && data.Archer is { } archer ? archer : i == 0 && _progress.Level < 4 ? data.Rookie ?? thug : thug, camp, alone: false);
            Vector3 side = caravan.View.Forward.Cross(Vector3.Up) * (i % 2 == 0 ? 2.6f : -2.6f);
            Vector3 at = SettleOnGround(caravan.View.GlobalPosition + side + (caravan.View.Forward * (4.4f - (1.6f * (i / 2)))));
            man.View.SnapTo(at);
            man.View.FaceNow(caravan.View.GlobalPosition);
            man.View.Armed = true;
            caravan.Attackers.Add(man);
        }
    }

    private void EndAttack(Caravan caravan, bool saved)
    {
        foreach (WorldMonster man in caravan.Attackers.Where(m => IsInstanceValid(m.View)))
        {
            BuryView(man.View);
        }

        caravan.Attackers.Clear();
        _living?.ReleaseAmbush(caravan.Id, saved, PlaySeconds);
    }

    /// <summary>Deux bandits montent la garde autour du repaire : on les croise avant de trouver le trou.</summary>
    private void PostSentinels(LivingWorld living)
    {
        _sentinels.RemoveAll(s => !_monsters.Contains(s));
        _lookouts.RemoveAll(s => !_monsters.Contains(s));
        if (living.Camp is not { } camp)
        {
            foreach (WorldMonster idle in _sentinels.Concat(_lookouts).Where(s => !s.Busy && !s.Hunting && !_fog.IsVisible(s.Cell)))
            {
                _monsters.Remove(idle);
                idle.View.QueueFree();
            }

            return;
        }

        PostLookouts(camp);
        if (_sentinels.Count > 0 || _sentinelStep == LivingStep || Catalog.Living?.Thug is not { } thug || !_map.Contains(camp.Cell) || _fog.IsVisible(camp.Cell))
        {
            return;
        }

        _sentinelStep = LivingStep;
        foreach (HexCoord cell in HexCoord.Ring(camp.Cell, 2).Where(c => _map.IsWalkable(c) && !_fog.IsVisible(c) && _monsters.All(m => m.Cell != c) && PartyAt(c) is null).Take(9).Where((_, i) => i % 4 == 0).Take(2))
        {
            // Un premier repaire recrute ce qu'il trouve : des débutants montent la garde.
            bool rookie = camp.Number == 1 || _sentinels.Count == 0;
            _sentinels.Add(Outlaw(rookie ? Catalog.Living.Rookie ?? thug : thug, camp, alone: true, cell));
        }
    }

    /// <summary>
    /// Deux bandits guettent le chemin le plus proche de leur repaire (demande de l'auteur, 31/12/2026) : les bêtes laissent
    /// les routes tranquilles, pas eux. Chassés, ils ne reviennent pas avant le lendemain.
    /// </summary>
    private void PostLookouts(BanditCamp camp)
    {
        if (_lookouts.Count > 0 || LivingStep < _lookoutStep + 4 || Catalog.Living?.Thug is not { } thug || !_map.Contains(camp.Cell))
        {
            return;
        }

        bool Free(HexCoord c) => _map.IsWalkable(c) && !_fog.IsVisible(c) && !InVillage(c) && !InCampZone(c) && _monsters.All(m => m.Cell != c) && PartyAt(c) is null;
        List<HexCoord> edge = HexCoord.Range(camp.Cell, LookoutReach).Where(c => Free(c) && NearRoad(c) && !NearRoad(c, reach: 0))
            .OrderBy(c => c.DistanceTo(camp.Cell)).ThenBy(c => c.Q).ThenBy(c => c.R).ToList();
        if (edge.Count == 0)
        {
            return;
        }

        _lookoutStep = LivingStep;
        foreach (HexCoord cell in edge.Where(c => c.DistanceTo(edge[0]) is 0 or 2).Take(2))
        {
            MonsterResource who = _lookouts.Count == 0 ? (camp.Number == 1 ? Catalog.Living.Rookie ?? thug : thug) : Catalog.Living.Rookie ?? thug;
            _lookouts.Add(Outlaw(who, camp, alone: true, cell));
        }

        Log.Info(LogCategory, $"Des bandits guettent le chemin en {edge[0]}.");
    }

    // ───────────────────────────── Parler, acheter, partir ─────────────────────────────

    private Offer? CaravanOffer(Vector3 hero)
    {
        if (_aboard is { } mine)
        {
            return new Offer("descendre et marcher à côté", () => StepDown(mine), ContourKind.Use);
        }

        if (_caravans.Where(c => c.View.Visible && c.LeavesAt is null && Distance(c) < (c.Attackers.Count > 0 ? 14f : 5f)).OrderBy(Distance).FirstOrDefault() is not { } caravan)
        {
            return null;
        }

        return caravan.Attackers.Count > 0
            ? new Offer($"défendre {caravan.Who.Name}", () => Defend(caravan), ContourKind.Attack, caravan.Attackers.Select(m => m.View).ToArray<Node3D>())
            : caravan.Escorted
                ? new Offer("remonter à côté du cocher", () => ClimbUp(caravan), ContourKind.Use, caravan.View)
                : new Offer($"parler à {caravan.Who.Name}", () => OpenCaravan(caravan), ContourKind.Use, caravan.View);
    }

    private void Defend(Caravan caravan)
    {
        _roadFight = caravan;
        if (!TryEngage(heroHasInitiative: true, caravan.Attackers[0], foes: caravan.Attackers.ToList()))
        {
            _roadFight = null;
        }
    }

    private void OpenCaravan(Caravan caravan)
    {
        if (_living is not { } living || living.JourneyFor(caravan.Id) is not { } trip)
        {
            return;
        }

        StopWalking();
        _heroView.FaceTowards(caravan.View.GlobalPosition);
        string to = living.Towns[trip.To].Plan.Name;
        QuestDefinition? job = _guild.ActiveQuests.FirstOrDefault(q => q.Id == caravan.Id);
        string hello = trip.OnRoad
            ? caravan.Who.Greetings.Length == 0 ? "« Bonjour. »" : caravan.Who.Greetings[trip.Trip % caravan.Who.Greetings.Length]
            : job is not null ? $"« C'est toi, l'escorte ? J'attendais des épaules plus larges. Bon. {to}, sans s'arrêter. »"
            : $"« Je vais à {to}, mais pas sans quelqu'un. J'ai laissé un papier à la guilde. »";
        _choiceMenu.Open(caravan.Who.Name, hello, () =>
        {
            var choices = new List<MenuChoice>();
            if (living.JourneyFor(caravan.Id) is not { } now)
            {
                return choices;
            }

            if (!now.OnRoad && job is not null)
            {
                choices.Add(new MenuChoice("MONTER", () => SetOff(caravan, ride: true), true, "À côté du cocher. La carriole fait la route. Reste sur tes gardes."));
                choices.Add(new MenuChoice(_ownsHorse ? "À CHEVAL" : "À PIED", () => SetOff(caravan, ride: false), true, $"Suivre la carriole. Ne t'éloigne pas à plus de {EscortReach:0} pas : sans toi, la carriole est seule."));
            }

            foreach ((string id, int count) in now.Cargo.OrderBy(c => c.Key, System.StringComparer.Ordinal).Take(5))
            {
                int price = RoadPrice(living, now, id);
                choices.Add(new MenuChoice($"{ItemName(id).ToUpperInvariant()} ×{count}  ·  {Coins.Text(price).ToUpperInvariant()}", () => BuyOnRoad(caravan, id), _purse.Copper >= price, "Sans l'étal ni le toit : un peu moins cher qu'au village où il va.") { Glyph = "buy" });
            }

            choices.Add(new MenuChoice("NOUVELLES", () => MarketTalk(living), true, "Ce qui manque dans les villages, et où."));
            return choices;
        });
    }

    /// <summary>Entre le prix d'où il vient et celui d'où il va : on y gagne tous les deux.</summary>
    private int RoadPrice(LivingWorld living, Journey trip, string id)
        => System.Math.Max(1, Mathf.CeilToInt((float)(_itemsById[id].Price * 1.2 * (living.Towns[trip.From].Market.Factor(id) + living.Towns[trip.To].Market.Factor(id)) / 2)));

    private string? BuyOnRoad(Caravan caravan, string id)
    {
        if (_living is not { } living || living.JourneyFor(caravan.Id) is not { } trip || !_purse.TrySpend(RoadPrice(living, trip, id)))
        {
            return null;
        }

        living.Trade(caravan.Id, id, -1);
        _inventory.Add(id, 1);
        Game.Instance.Audio.Play(Sfx.Coins);
        RefreshExplorationHud();
        return $"« Affaire conclue. » {ItemName(id)} dans le sac. {BurdenText}";
    }

    /// <summary>Un marchand sait où cela se vend : de quoi faire de l'achat-revente.</summary>
    private string MarketTalk(LivingWorld living)
    {
        (string Item, int Low, int High, double Gap)? best = null;
        foreach (string id in living.Towns.Where(t => t.IsOpen && !t.Plan.IsRemote).SelectMany(t => t.Market.Normal.Keys).Distinct().Order(System.StringComparer.Ordinal).Where(id => _itemsById.TryGetValue(id, out ItemResource? item) && item.Price > 0))
        {
            for (int low = 0; low < living.Towns.Count; low++)
            {
                for (int high = 0; high < living.Towns.Count; high++)
                {
                    if (!living.Towns[low].IsOpen || !living.Towns[high].IsOpen)
                    {
                        continue;
                    }

                    double gap = living.Towns[high].Market.Factor(id) / System.Math.Max(0.1, living.Towns[low].Market.Factor(id));
                    if (gap > (best?.Gap ?? 1.25) && living.Towns[low].Market.Stock(id) > 0)
                    {
                        best = (id, low, high, gap);
                    }
                }
            }
        }

        return best is { } deal
            ? $"« {ItemName(deal.Item)}. À {living.Towns[deal.Low].Plan.Name} ils ne savent plus où les mettre, à {living.Towns[deal.High].Plan.Name} ils se les arrachent. Je te le dis parce que ma carriole est pleine. »"
            : "« En ce moment, tout se vaut partout. C'est affreux. Je vais devoir vivre de ma conversation. »";
    }

    // ───────────────────────────── Escorte ─────────────────────────────

    private string? SetOff(Caravan caravan, bool ride)
    {
        if (_living?.DepartWithHero(caravan.Id, PlaySeconds) is null)
        {
            return "« Trop tard pour aujourd'hui. »";
        }

        caravan.Escorted = true;
        caravan.At = 0f;
        caravan.NextWordAt = _time + 5;
        if (ride)
        {
            ClimbUp(caravan);
        }
        else if (CanRide)
        {
            MountUp();
        }

        _choiceMenu.Close();
        Log.Info(LogCategory, $"Escorte de {caravan.Who.Name} : départ ({(ride ? "dans la carriole" : "en suivant")}).");
        return null;
    }

    private void ClimbUp(Caravan caravan)
    {
        StopWalking();
        LeaveHorse();
        _wasRiding = false;
        _aboard = caravan;
        CartView.SitDown(_heroView);
        caravan.View.Seated(_heroView);
    }

    private void StepDown(Caravan caravan)
    {
        _aboard = null;
        _heroView.Ride(null);
        _heroView.SnapTo(SettleOnGround(caravan.View.GlobalPosition + (caravan.View.GlobalTransform.Basis.X * 2.2f)));
    }

    private void TickEscort(Caravan caravan, LivingWorld living, float delta)
    {
        if (living.JourneyFor(caravan.Id) is not { } trip)
        {
            caravan.Escorted = false;
            return;
        }

        float before = caravan.At;
        caravan.At = Mathf.Min(caravan.Length, caravan.At + (EscortPace * delta));
        Place(caravan, caravan.At - before);
        if (_aboard == caravan)
        {
            caravan.View.Seated(_heroView);
            HexCoord cell = Grid.WorldToCell(_heroView.GlobalPosition);
            if (cell != _heroCell)
            {
                // Assis, on voyage sans se fatiguer.
                _heroCell = cell;
                LookAround();
                RefreshFog();
            }
        }

        if (_time >= caravan.NextWordAt && caravan.Who.Chatter.Length > 0)
        {
            caravan.View.Driver.Say(caravan.Who.Chatter[(trip.Trip + caravan.Words++) % caravan.Who.Chatter.Length]);
            caravan.NextWordAt = _time + 11;
        }

        if (trip.AmbushAt >= 0 && caravan.At >= trip.AmbushAt * caravan.Length && living.Camp is { } camp)
        {
            if (Distance(caravan) > EscortReach)
            {
                FailEscort(caravan, $"{caravan.Who.Name} était seul(e) quand les bandits sont sortis du bois.");
                return;
            }

            if (_aboard == caravan)
            {
                StepDown(caravan);
            }

            Surround(caravan, camp, System.Math.Clamp(camp.Strength / 2, 2, 4));
            caravan.View.Driver.Say("« Là ! Dans les fourrés ! »");
            _roadFight = caravan;
            if (!TryEngage(heroHasInitiative: false, caravan.Attackers[0], foes: caravan.Attackers.ToList()))
            {
                _roadFight = null;
                caravan.Attackers.ForEach(m => m.View.QueueFree());
                caravan.Attackers.Clear();
                living.SettleAmbush(caravan.Id, saved: true);
            }

            return;
        }

        if (caravan.At >= caravan.Length - 0.05f)
        {
            Arrived(caravan, living);
            return;
        }

        if (Distance(caravan) <= EscortReach)
        {
            caravan.AloneSince = null;
        }
        else if (caravan.AloneSince is not { } since)
        {
            caravan.AloneSince = _time;
            _toasts.Show(null, $"{caravan.Who.Name} s'éloigne sans toi : {EscortGrace:0} secondes pour revenir", Inks.Ember);
        }
        else if (_time > since + EscortGrace)
        {
            FailEscort(caravan, $"{caravan.Who.Name} a continué sans escorte. La route a fait le reste.");
        }
    }

    private void Arrived(Caravan caravan, LivingWorld living)
    {
        if (_aboard == caravan)
        {
            StepDown(caravan);
        }

        caravan.Escorted = false;
        caravan.LeavesAt = _time + 9;
        living.EndEscort(caravan.Id, arrived: true, PlaySeconds);
        _guild.Record(QuestKind.Escort, caravan.Id);
        RememberDeed(DeedKind.Escorted, caravan.Who.Name);
        caravan.View.Driver.Say(caravan.Who.Farewell);
        Hud.Flash("À BON PORT", $"{caravan.Who.Name} est arrivé(e), et ses ballots aussi. La guilde te paiera au comptoir.", 2.6);
        SaveNow();
        Log.Info(LogCategory, $"Escorte de {caravan.Who.Name} : arrivée.");
    }

    private void FailEscort(Caravan caravan, string why)
    {
        if (_aboard == caravan)
        {
            StepDown(caravan);
        }

        caravan.Escorted = false;
        caravan.LeavesAt = _time;
        _living?.EndEscort(caravan.Id, arrived: false, PlaySeconds);
        if (_guild.ActiveQuests.FirstOrDefault(q => q.Id == caravan.Id) is { } quest)
        {
            _guild.Abandon(quest.Id);
            _guild.Withdraw(quest.Id);
            OwnerOf(quest.Id)?.Board.Forget(quest.Id);
            RememberDeed(DeedKind.QuestDropped, quest.Title);
        }

        Hud.Flash("ESCORTE MANQUÉE", why, 3.2);
        Log.Info(LogCategory, $"Escorte de {caravan.Who.Name} : manquée.");
    }

    /// <summary>Un combat au bord de la route est fini.</summary>
    private void SettleRoad(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        int fallen = InDen ? 0 : foes.Count(f => !f.Key.IsAlive && !f.Key.HasFled && Outlaws.Contains(f.Value.Data));
        if (fallen > 0)
        {
            _living?.BanditFell(fallen);
        }

        if (_roadFight is not { } caravan)
        {
            return;
        }

        _roadFight = null;
        bool saved = session.Outcome == CombatOutcome.Victory;
        if (!caravan.Escorted)
        {
            EndAttack(caravan, saved);
            if (saved && session.GoalState == FightGoalState.Missed)
            {
                caravan.View.Driver.Say("« Ça va… ça va. Rien de cassé, je crois. La bourse, par contre, ils l'ont eue. »");
            }
            else if (saved)
            {
                int thanks = 18 + (fallen * 6);
                _purse.Earn(thanks);
                caravan.View.Driver.Say($"« Je n'ai pas vu d'où tu sortais, mais ne change rien. Tiens. » (+{Coins.Text(thanks)})");
            }

            return;
        }

        foreach (WorldMonster man in caravan.Attackers.Where(m => IsInstanceValid(m.View)))
        {
            man.View.QueueFree();
        }

        caravan.Attackers.Clear();
        if (saved && session.GoalState == FightGoalState.Missed)
        {
            FailEscort(caravan, $"{caravan.Who.Name} est blessé(e). La carriole rentre au pas se faire soigner, et l'escorte s'arrête là.");
        }
        else if (saved)
        {
            _living?.SettleAmbush(caravan.Id, saved: true);
            caravan.View.Driver.Say("« … On repart. Vite. Et tu manges à ma table, ce soir. »");
            caravan.NextWordAt = _time + 8;
            ClimbUpUnlessRider(caravan);
        }
        else
        {
            FailEscort(caravan, $"Les bandits ont pris la carriole. {caravan.Who.Name} s'en est tiré(e) en courant.");
        }
    }

    private void ClimbUpUnlessRider(Caravan caravan)
    {
        if (!_wasRiding)
        {
            ClimbUp(caravan);
        }
    }
}
