using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Ce que le héros entend de la nature et du village (notes de conception §5.5). Les règles sont dans
/// <see cref="Soundscape"/> ; ici, on regarde ce qui l'entoure.
/// </summary>
public partial class WorldController
{
    /// <summary>En dessous de cette distance (m), une bête qui chasse fait taire les oiseaux ; elle commence à les gêner plus loin.</summary>
    private const float HushNear = 9f;

    private const float HushFar = 24f;

    private NatureSounds _nature = null!;
    private HexCoord? _heardFrom;
    private float _treesAround;
    private float _waterAround;

    private void SetUpNature()
    {
        _nature = new NatureSounds { Name = "Nature" };
        AddChild(_nature);
    }

    private void TickNature(float delta)
    {
        // Les bois et l'eau alentour ne changent que quand le héros change de dalle.
        if (_heardFrom != _heroCell)
        {
            _heardFrom = _heroCell;
            _treesAround = HexCoord.Range(_heroCell, 2).Count(c => _world.CellAt(c).Feature == HexFeature.Trees) / 9f;
            int shore = HexCoord.Range(_heroCell, 2).Where(c => _world.CellAt(c).Terrain == HexTerrain.Water).Select(c => c.DistanceTo(_heroCell)).DefaultIfEmpty(3).Min();
            _waterAround = Mathf.Clamp((3 - shore) / 2f, 0f, 1f);
        }

        Vector3 hero = _heroView.GlobalPosition;
        // Sous un toit, le héros est loin sous le village : la forge et la cloche se cherchent depuis la place.
        Vector3 ear = Indoors && Hamlet is not null ? Hamlet.GlobalPosition : hero;
        var around = new Surroundings(WorldHour, Sky)
        {
            Trees = Mathf.Min(1f, _treesAround),
            Water = _waterAround,
            Snow = Sky.Season == Season.Winter ? WeatherClock.SnowOnGround(Seed, PlaySeconds) : 0f,
            Danger = _combat is null && !Indoors && !InHamlet ? HushAround(hero) : 0f,
            Village = InHamlet,
            Indoors = Indoors,
            Underground = InDen,
            Fighting = _combat is not null,
        };
        Villager? smith = Villagers.FirstOrDefault(v => v.Data.Teaches.Contains(Profession.Blacksmith) && AtWork(v) && !RoomView.Holds(v.View.GlobalPosition));
        _nature.Listen(around, ear, smith?.View.GlobalPosition, Hamlet?.BelfryPosition, delta);
        Hamlet?.ShowHour(WorldHour);
        Hamlet?.LiftCanopies(hero, delta);
        Game.Instance.Audio.Echo = InDen ? 1f : 0f;
    }

    /// <summary>Une bête qui en a après quelqu'un approche : les oiseaux l'ont vue avant le héros.</summary>
    private float HushAround(Vector3 hero)
        => _monsters
            .Where(m => m.Data.Temperament == Temperament.Aggressive || m.Hunting)
            .Select(m => Mathf.Clamp((HushFar - Flat2(m.View.GlobalPosition - hero).Length()) / (HushFar - HushNear), 0f, 1f))
            .DefaultIfEmpty(0f)
            .Max();
}
