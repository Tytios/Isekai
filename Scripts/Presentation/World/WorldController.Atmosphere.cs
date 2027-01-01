using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>Heure du jour et lumières du monde : lampadaires des chemins, torches du camp, feux follets.</summary>
public partial class WorldController
{
    private const float LampSpacing = 24f;
    private const float LampRoadLength = 130f;

    private Atmosphere _atmosphere = null!;
    private double? _hourOverride;
    private readonly List<LampView> _worldLamps = new();

    [ExportGroup("Monde")]
    [Export]
    public AtmosphereResource AtmosphereData { get; set; } = null!;

    [Export]
    public WorldEnvironment WorldEnvironment { get; set; } = null!;

    [Export]
    public DirectionalLight3D Sun { get; set; } = null!;

    /// <summary>Heure du monde (0 à 24) ; « --hour=22 » la fige (captures d'écran).</summary>
    private double WorldHour => _hourOverride ?? DayClock.Hour(PlaySeconds);

    private void SetUpAtmosphere()
    {
        _atmosphere = Atmosphere.Create(AtmosphereData, WorldEnvironment, Sun);
        AddChild(_atmosphere);
        _atmosphere.Focus = _heroView;
        SetUpWeather();
        SetUpNature();
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--hour=", System.StringComparison.Ordinal)) is { } arg
            && double.TryParse(arg["--hour=".Length..], System.Globalization.CultureInfo.InvariantCulture, out double hour))
        {
            _hourOverride = hour;
        }

        // Des lampadaires jalonnent les chemins près des lieux habités ; au-delà, c'est la nuit noire.
        int seed = 0;
        foreach ((Vec2 from, Vec2 to) in Roads().Where(r => !r.IsDetail))
        {
            float length = Mathf.Min(Vec2.Distance(from, to), LampRoadLength);
            for (float at = LampSpacing * 0.5f; at < length; at += LampSpacing)
            {
                float t = at / Vec2.Distance(from, to);
                Vec2 road = Grid.Terrain!.Relief.RoadPoint(from, to, t);
                Vec2 ahead = Vec2.Normalize(to - from);
                float side = seed % 2 == 0 ? 1f : -1f;
                Vec2 spot = road + new Vec2(-ahead.Y, ahead.X) * side * 2.3f;
                if (Grid.Terrain.IsUnderWater(spot) || !ClearOfBuildings(new Vector3(spot.X, 0f, spot.Y)) || InAnyHamlet(new Vector3(spot.X, 0f, spot.Y)) || _worldLamps.Any(l => new Vector2(l.Position.X - spot.X, l.Position.Z - spot.Y).Length() < LampSpacing * 0.6f))
                {
                    continue;
                }

                // La lanterne pend au-dessus du chemin.
                PlaceLamp(LampKind.Post, spot, Mathf.Atan2(ahead.X * side, ahead.Y * side) + Mathf.Pi, seed++);
            }
        }

        foreach (HexCoord ruin in _ruins)
        {
            Vec2 center = Grid.Layout.HexToWorld(ruin);
            PlaceLamp(LampKind.Wisp, center + new Vec2(2.6f, 2.2f), 0f, seed++);
            PlaceLamp(LampKind.Wisp, center + new Vec2(-3.1f, -1.4f), 0f, seed++);
        }

        // Feux follets au bord des eaux et dans les bois.
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, WorldRadius).Where(c => _world.CellAt(c).Feature == HexFeature.Trees && Mathf.PosMod(c.Q * 5 + c.R * 11, 13) == 0))
        {
            PlaceLamp(LampKind.Wisp, Grid.Layout.HexToWorld(cell), 0f, seed++);
        }

        LightSpires();
        _settlements.ForEach(s => s.Hamlet?.SetUpLamps(_atmosphere));
        _atmosphere.AdoptWindows(Grid);
        TickAtmosphere(1f);
    }

    private void PlaceLamp(LampKind kind, Vec2 at, float yaw, int seed)
    {
        LampView lamp = LampView.Create(kind, seed);
        lamp.Position = new Vector3(at.X, Grid.Terrain!.HeightAt(at), at.Y);
        lamp.Rotation = new Vector3(0f, yaw, 0f);
        Grid.AddChild(lamp);
        _worldLamps.Add(lamp);
        _atmosphere.AddLamp(lamp);
        if (kind != LampKind.Wisp)
        {
            _obstacles.Add((new Vector2(at.X, at.Y), 0.3f));
        }
    }

    /// <summary>L'ambiance du lieu où est le héros, du plus précis au plus large.</summary>
    private string LookOfPlace()
    {
        if (InDen)
        {
            return _dungeon?.Data.Look is { Length: > 0 } below ? below : "den";
        }

        if (Indoors)
        {
            return "room";
        }

        if (InHamlet)
        {
            return _here is { } here ? LookOfVillage(here) : string.Empty;
        }

        return Perils.FirstOrDefault(p => new HexCoord(p.Cell.X, p.Cell.Y).DistanceTo(_heroCell) <= p.Radius)?.Look
            ?? (_map.TryGet(_heroCell, out HexCell cell) && cell.Feature == HexFeature.Trees ? "woods" : string.Empty);
    }

    private void TickAtmosphere(float delta)
    {
        TickWeather(delta);
        _atmosphere.InCombat = _combat is not null;
        _atmosphere.Focus = _heroView;
        _atmosphere.Place = LookOfPlace();
        CameraRig.Backdrop = MenuOpen && _combat is null;
        Grid.Terrain?.Reflect(Game.Instance.Settings.Quality, _atmosphere.Mood.SkyHorizon.Lerp(_atmosphere.Mist, 0.45f), Game.Instance.Settings.RichWater);
        Grid.Terrain?.SetFoliage(Game.Instance.Settings.Foliage);
        _atmosphere.SetHour(WorldHour, delta);
        TickGlows();
        Grid.SetMistColor(_atmosphere.Mist);
        _arenaGrid?.SetMistColor(InDen ? new Color(0.012f, 0.014f, 0.024f) : _atmosphere.Mist);
        // Une lampe sur une terre inconnue ne trahit pas ce qui s'y trouve.
        foreach (LampView lamp in _worldLamps)
        {
            lamp.Known = _fog.Explored.Contains(Grid.WorldToCell(lamp.GlobalPosition));
        }
    }
}
