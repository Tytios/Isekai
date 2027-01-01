using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.Hands;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// La carte du monde (notes de conception §5) : ce que le héros a vu, tenu en main. Les terres jamais
/// visitées restent sous la brume.
/// </summary>
public partial class WorldController
{
    /// <summary>Hauteur des yeux du héros.</summary>
    private const float EyeHeight = 1.52f;

    private MapInHands? _worldMap;

    /// <summary>Écriture de la carte.</summary>
    [ExportGroup("Carte")]
    [Export]
    public Font? MapFont { get; set; }

    /// <summary>Brume des terres inconnues.</summary>
    [Export]
    public Shader? MapFog { get; set; }

    private void OpenWorldMap()
    {
        if (_worldMap is null)
        {
            if (Catalog.Gestures?.Hands is not { } hands || MapFont is null || MapFog is null)
            {
                return;
            }

            _worldMap = new MapInHands(hands, MapFont, MapFog) { Name = "WorldMap" };
            AddChild(_worldMap);
            _worldMap.Closed += () =>
            {
                _heroView.Visible = true;
                Hud.Visible = true;
                RefreshObjective();
            };
        }

        StopWalking();
        _heroView.PlayIdle();
        _heroView.Visible = false;
        Hud.Visible = false;
        _objective.Visible = false;
        _keyBadge.Visible = false;
        Vector3 ahead = CameraRig.GlobalBasis * Vector3.Forward;
        _worldMap.Open(ReadWorldMap(ahead), Camera, _heroView.GlobalPosition + (Vector3.Up * EyeHeight), ahead, HeroHands);
    }

    private MapFacts ReadWorldMap(Vector3 ahead)
    {
        Vector2 Ground(HexCoord cell)
        {
            System.Numerics.Vector2 at = Grid.Layout.HexToWorld(cell);
            return new Vector2(at.X, at.Y);
        }

        var places = new List<MapPlace> { new(Ground(_camp), "Mon camp", MapSign.Camp) };
        places.AddRange(_settlements.Where(s => s.Known).Select(s => new MapPlace(Ground(s.Cell), s.Data.Name, s.Data.IsRemote ? MapSign.City : MapSign.Village)));
        places.AddRange(PerilsOnMap());

        places.AddRange(_ruins
            .Where(r => _fog.Explored.Contains(r))
            .Select(r => new MapPlace(Ground(r), string.Empty, _exploredRuins.Contains(r) ? MapSign.SearchedRuin : MapSign.Ruin)));
        places.AddRange(ShrinesOnMap().Select(s => new MapPlace(Ground(s.Cell), s.Name, s.Sign)));
        places.AddRange(BountiesOnMap().Select(b => new MapPlace(Ground(b.Cell), string.Empty, b.Sign)));
        places.AddRange(_dungeonSites.Where(d => _fog.Explored.Contains(d.Cell)).Select(d => new MapPlace(Ground(d.Cell), d.Data.Name, MapSign.Dungeon)));
        // Ce qu'on lui a raconté : marqué même sous la brume.
        places.AddRange(RumorsOnMap().Where(r => r.Sign != MapSign.Ruin || !_fog.Explored.Contains(r.Cell)).Select(r => new MapPlace(Ground(r.Cell), r.Name, r.Sign)));
        // La croix de la réceptionniste, pour chaque quête validée dont on connaît l'endroit.
        places.AddRange(_guild.ActiveQuests
            .Select(q => (Quest: q, Place: PlaceOf(q)))
            .Where(q => q.Place is not null)
            .Select(q => (q.Quest, Cell: q.Place!.Value, Site: _dungeonSites.FirstOrDefault(d => d.Cell == q.Place)))
            .Where(q => q.Site is null || !_fog.Explored.Contains(q.Cell))
            .Select(q => q.Site is { } site
                ? new MapPlace(Ground(q.Cell), site.Data.Name, MapSign.Dungeon)
                : q.Quest.Kind == Simulation.Town.QuestKind.Raid
                    ? new MapPlace(Ground(q.Cell), "Repaire", MapSign.Bandits)
                    : new MapPlace(Ground(q.Cell), q.Quest.Title, MapSign.Beast)));
        places.AddRange(StoriesOnMap().Select(s => new MapPlace(Ground(s.Cell), s.Name, MapSign.Friend)));
        places.AddRange(TrailsOnMap().Select(t => new MapPlace(Ground(t.Cell), t.Name, MapSign.Beast)));
        if (ExamPlace is { } exam)
        {
            places.Add(new MapPlace(Ground(exam), "Ton épreuve", MapSign.Beast));
        }

        // Dans le hall, le héros est loin sous le hameau : même endroit sur la carte.
        Vector3 hero = _heroView.GlobalPosition;
        return new MapFacts(
            _fog.Explored.Select(c => (Ground(c), _world.CellAt(c))).ToList(),
            places,
            Roads().Where(r => !r.IsDetail).Select(r => (new Vector2(r.From.X, r.From.Y), new Vector2(r.To.X, r.To.Y))).ToList(),
            new Vector2(hero.X, hero.Z),
            new Vector2(ahead.X, ahead.Z),
            Grid.Layout.TileWidth);
    }
}
