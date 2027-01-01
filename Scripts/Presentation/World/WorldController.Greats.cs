using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les grandes bêtes rares (§9.4) : des traces dans la nature, des rumeurs à la taverne, puis elle. Rien ne s'affiche tout
/// seul : c'est en s'arrêtant sur une trace qu'on apprend où chercher la suite. Les règles sont dans <see cref="GreatBeasts"/>,
/// les textes dans <c>Data/Greats/</c>.
/// </summary>
public partial class WorldController
{
    private const float TraceReach = 5.5f;
    private const float TraceFootprint = 2.2f;
    private const string GreatRumor = "great-";

    private readonly Dictionary<string, GreatBeastState> _greats = new();
    private readonly Dictionary<(string Id, int Slain), IReadOnlyList<HexCoord>> _trails = new();
    private readonly Dictionary<HexCoord, Node3D> _traces = new();

    /// <summary>Le ciel d'un combat où une bête a fait venir la pluie.</summary>
    private Weather? _calledSky;

    private GreatBeastState GreatState(GreatBeastResource great) => _greats.GetValueOrDefault(great.Beast!.Id) ?? new GreatBeastState();

    private GreatBeastResource? GreatOf(MonsterResource species) => Catalog.Greats.Append(Catalog.Rival).FirstOrDefault(g => g?.Beast == species);

    /// <summary>Celles qui sont dans le pays en ce moment.</summary>
    private IEnumerable<GreatBeastResource> GreatsAbout => Catalog.Greats.Where(g => g.Beast is not null && GreatBeasts.IsAbout(GreatState(g), Today) && TrailOf(g).Count > 0);

    private IReadOnlyList<HexCoord> TrailOf(GreatBeastResource great)
    {
        (string, int) key = (great.Beast!.Id, GreatState(great).Slain);
        if (!_trails.TryGetValue(key, out IReadOnlyList<HexCoord>? trail))
        {
            _trails[key] = trail = _settlements.FirstOrDefault(s => s.Data.Id == great.Beast.Region) is { } town
                ? GreatBeasts.Trail(town.Cell, great.Beast.Id, key.Item2, IsTraceGround, Seed)
                : System.Array.Empty<HexCoord>();
        }

        return trail;
    }

    /// <summary>Rien qui change avec le temps ici : la piste doit rester la même d'un jour à l'autre.</summary>
    private bool IsTraceGround(HexCoord cell)
        => IsLand(cell) && _world.CellAt(cell).Feature == HexFeature.None && !OnAnyRoad(cell) && !InVillage(cell) && !_ruins.Contains(cell)
            && _dungeonSites.All(d => d.Cell.DistanceTo(cell) > 1) && _preyLairs.Values.All(l => l != cell);

    /// <summary>Où mène la piste pour l'instant : la prochaine trace, ou la bête.</summary>
    private HexCoord GreatSpot(GreatBeastResource great) => TrailOf(great)[GreatState(great).Step];

    private void TickGreats()
    {
        if (IsGuest || InDen)
        {
            return;
        }

        TickRival();
        foreach (GreatBeastResource great in GreatsAbout)
        {
            HexCoord spot = GreatSpot(great);
            if (!_map.Contains(spot))
            {
                continue;
            }

            if (GreatState(great).Step >= GreatBeasts.Traces)
            {
                AwakenGreat(great, spot);
            }
            else if (!_traces.ContainsKey(spot))
            {
                LayTrace(great, spot);
            }
        }

        // Une trace lue reste sous les yeux du joueur : elle ne s'en va qu'une fois qu'il est loin.
        foreach ((HexCoord cell, Node3D view) in _traces.ToList())
        {
            if (!_map.Contains(cell) || (cell.DistanceTo(_heroCell) > 5 && GreatsAbout.All(g => !IsFreshTrace(g, cell))))
            {
                _obstacles.Remove(EncounterObstacle(view.GlobalPosition));
                view.QueueFree();
                _traces.Remove(cell);
                continue;
            }

            view.Visible = _fog.IsVisible(cell) || _fog.Explored.Contains(cell);
        }
    }

    private void LayTrace(GreatBeastResource great, HexCoord cell)
    {
        if (great.Trace is null)
        {
            return;
        }

        var view = great.Trace.Instantiate<Node3D>();
        AddChild(view);
        view.GlobalPosition = Grid.SetDown(Grid.CellToWorld(cell), TraceFootprint, 2f);
        view.Scale = Vector3.One * 1.35f;
        view.RotationDegrees = new Vector3(0f, Draw.For(Seed, "trace-turn", cell.Q, cell.R).Next(0, 360), 0f);
        _obstacles.Add(EncounterObstacle(view.GlobalPosition));
        _traces[cell] = view;
        UprootNear(view.GlobalPosition, TraceFootprint);
        RebuildChunkOf(cell);
        Log.Info(LogCategory, $"Trace de {great.Beast!.Id} en {cell}.");
    }

    /// <summary>Elle est chez elle, une fois qu'on sait où c'est. Jamais sous les yeux du joueur.</summary>
    private void AwakenGreat(GreatBeastResource great, HexCoord den)
    {
        if (great.Beast!.Visual is not null && _combat is null && den != _heroCell && !_fog.IsVisible(den) && _monsters.All(m => m.Data != great.Beast) && _monsters.All(m => m.Cell != den))
        {
            SpawnMonster(great.Beast, den);
            _monsters[^1].IsMaster = true;
            Log.Info(LogCategory, $"{great.Beast.Name} attend en {den}.");
        }
    }

    private Offer? TraceOffer(Vector3 hero)
    {
        foreach (GreatBeastResource great in GreatsAbout)
        {
            if (GreatState(great).Step < GreatBeasts.Traces && _traces.TryGetValue(GreatSpot(great), out Node3D? view) && view.Visible && Flat2(view.GlobalPosition - hero).Length() <= TraceReach)
            {
                return new Offer(great.Prompt, () => ReadTrace(great, view), ContourKind.Use, view);
            }
        }

        return null;
    }

    private bool IsFreshTrace(GreatBeastResource great, HexCoord cell) => GreatState(great).Step < GreatBeasts.Traces && GreatSpot(great) == cell;

    private void ReadTrace(GreatBeastResource great, Node3D view)
    {
        StopWalking();
        _heroView.FaceTowards(view.GlobalPosition);
        GreatBeastState state = GreatState(great);
        string sign = great.Signs.ElementAtOrDefault(state.Step) ?? string.Empty;
        _greats[great.Beast!.Id] = GreatBeasts.Read(state);
        string text = sign.Replace("{lieu}", Heading(GreatSpot(great), view.GlobalPosition));
        _choiceMenu.Open(great.Title, text, () => System.Array.Empty<MenuChoice>(), "banner_choice");
        Note(NoteKind.Deed, great.Title);
        SaveNow();
    }

    /// <summary>Ce qu'on suit déjà, pour la boussole et la carte.</summary>
    private IEnumerable<(HexCoord Cell, string Name)> TrailsOnMap()
        => IsGuest ? System.Array.Empty<(HexCoord, string)>() : GreatsAbout.Where(g => GreatState(g).Step > 0).Select(g => (GreatSpot(g), GreatState(g).Step >= GreatBeasts.Traces ? "Au bout de la piste" : "La piste continue"));

    /// <summary>Tant qu'on n'a rien vu soi-même, d'autres en parlent.</summary>
    private IEnumerable<Rumor> GreatFacts()
        => GreatsAbout.Where(g => GreatState(g).Step == 0).Select(g => new Rumor(RumorKind.Monster, GreatRumor + g.Beast!.Id,
            g.Hearsay.Replace("{lieu}", Heading(GreatSpot(g), Grid.CellToWorld(VillageCell))), GreatSpot(g).Q, GreatSpot(g).R));

    private bool IsStaleGreatRumor(Rumor rumor)
        => rumor.Subject.StartsWith(GreatRumor, System.StringComparison.Ordinal) && GreatsAbout.All(g => GreatRumor + g.Beast!.Id != rumor.Subject || GreatState(g).Step > 0);

    /// <summary>Ceux qui attendent son appel (la Reine et ses frelons).</summary>
    private FightPlan? KinPlan(List<WorldMonster> fighters)
        => fighters.Select(m => (Monster: m, Great: GreatOf(m.Data))).FirstOrDefault(p => p.Great is { Kin: not null, KinCount: > 0 }) is { Great: { } great } caller
            ? new FightPlan { Waves = { Enumerable.Range(0, great.KinCount).Select(_ => Extra(great.Kin!, caller.Monster.Cell)).ToList() } }
            : null;

    /// <summary>Le ciel se couvre quand une bête l'appelle, et s'éclaircit avec la fin du combat.</summary>
    private void WatchTheSky(CombatSession session) => session.Events.Subscribe<MasterEnragedEvent>(_ =>
    {
        if (session.Master is { CallsRain: true })
        {
            _calledSky = new Weather(WeatherKind.Storm, 1f, Sky.Season);
        }
    });

    /// <summary>Ce que nul autre ne donne : son geste et sa pièce. Chacun des vainqueurs les reçoit ; l'hôte tient la piste.</summary>
    private void SettleGreat(CombatSession session, Dictionary<Combatant, WorldMonster> byCombatant)
    {
        _calledSky = null;
        if (session.Outcome == CombatOutcome.Defeat || byCombatant.Where(p => !p.Key.IsAlive && !p.Key.HasFled).Select(p => GreatOf(p.Value.Data)).FirstOrDefault(g => g is not null) is not { } great)
        {
            return;
        }

        if (!IsGuest)
        {
            _greats[great.Beast!.Id] = GreatBeasts.Fall(GreatState(great), Today);
        }

        string gains = string.Empty;
        if (great.RarePiece is { } piece && !OwnsItem(piece.Id))
        {
            _inventory.Add(piece.Id, 1);
            NoteRares(new[] { piece.Id });
            gains += RareText(new[] { piece.Id });
        }

        if (great.MasterCard is { } card && _progress.TryAddToCollection(card.Id))
        {
            gains += $"\n[ SYSTÈME ]  Compétence acquise : {card.Name.ToUpperInvariant()}. À placer dans le deck au feu de camp.";
        }

        _rumors.Spread($"{great.Beast!.Name}, c’est fini. On ne sait pas qui a fait ça, mais on sait que ce n’était pas une petite journée.");
        _choiceMenu.Open(great.Beast.Name, great.Story + (gains.Length > 0 ? "\n" + gains : string.Empty), () => System.Array.Empty<MenuChoice>(), "banner_choice");
        RefreshExplorationHud();
        SaveNow();
    }
}
