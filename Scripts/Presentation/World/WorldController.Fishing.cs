using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La pêche (notes de conception §11) : un bon coin se voit à ses ronds dans l'eau. On coupe une branche, on lance, on
/// attend que le bouchon plonge, on ferre, on ramène. Tout se passe dans le monde, sans fenêtre ; marcher, c'est renoncer.
/// </summary>
/// <remarks>Ce qui mord et comment il tire : <see cref="Fishing"/> et <see cref="FishingLine"/>.</remarks>
public partial class WorldController
{
    /// <summary>D'aussi loin sur la berge, on peut lancer.</summary>
    private const float CastReach = 7.2f;

    /// <summary>Un coin vidé se repeuple en autant de secondes de jeu.</summary>
    private const double SpotRestSeconds = 900;

    private readonly Dictionary<HexCoord, FishingSpot> _fishSpots = new();
    private FishingSave _fishLog = new();
    private FishingLine? _line;
    private FishingRig? _rig;
    private FishingSpot? _fishedSpot;
    private HexCoord _fishedCell;
    private float _bob;

    /// <summary>Qui tient la touche à la place du joueur (sondes, captures).</summary>
    private System.Func<FishingLine, (bool Pressed, bool Held)>? _angler;

    /// <summary>Une ligne est à l'eau, ou en train d'y aller.</summary>
    private bool IsFishing => _rig is not null;

    private bool Raining => Weather.IsFelt && Weather.Kind is WeatherKind.Rain or WeatherKind.Storm;

    // ───────────────────────────── Les bons coins ─────────────────────────────

    private void StockChunk(ChunkCoord chunk)
    {
        foreach (HexCoord cell in chunk.Cells(ChunkSize))
        {
            if (!_fishSpots.ContainsKey(cell) && Fishing.BankOf(cell, _world.CellAt, Seed) is { } bank && !InVillage(cell))
            {
                PlaceSpot(cell, bank);
            }
        }
    }

    private void PlaceSpot(HexCoord cell, HexCoord bank)
    {
        // De la berge vers le large : le premier endroit où l'eau est franche.
        Vector3 shore = Grid.CellToWorld(bank), deep = Grid.CellToWorld(cell);
        for (float t = 0.45f; t <= 1f; t += 0.08f)
        {
            Vector3 at = shore.Lerp(deep, t);
            if (Grid.Terrain is not { } terrain || terrain.HeightAt(new System.Numerics.Vector2(at.X, at.Z)) > TerrainRelief.WaterLevel - 0.35f)
            {
                continue;
            }

            var spot = new FishingSpot { Name = $"fish_{cell.Q}_{cell.R}", Visible = false, Splashed = where => Game.Instance.Audio.PlayAt(Sfx.Plop, where, -6f, 0.9f + (GD.Randf() * 0.2f)) };
            AddChild(spot);
            spot.GlobalPosition = at with { Y = TerrainRelief.WaterLevel };
            _fishSpots[cell] = spot;
            return;
        }
    }

    private void DrainChunk(ChunkCoord chunk)
    {
        foreach (HexCoord cell in _fishSpots.Keys.Where(c => ChunkCoord.Of(c, ChunkSize) == chunk && c != _fishedCell).ToList())
        {
            _fishSpots[cell].QueueFree();
            _fishSpots.Remove(cell);
        }
    }

    private void RefreshFishSpots()
    {
        foreach ((HexCoord cell, FishingSpot spot) in _fishSpots)
        {
            bool shown = _combat is null && !InDen && _fog.IsVisible(cell) && !_gathered.ContainsKey(cell);
            if (shown && !spot.Visible && spot.Left <= 0)
            {
                spot.Left = Fishing.CatchesPerSpot;
            }

            spot.Visible = shown;
        }
    }

    private Offer? FishOffer(Vector3 hero)
    {
        float Gap(FishingSpot spot) => Flat2(spot.GlobalPosition - hero).Length();
        KeyValuePair<HexCoord, FishingSpot> near = _fishSpots.Where(s => s.Value.Visible && Gap(s.Value) <= CastReach).OrderBy(s => Gap(s.Value)).FirstOrDefault();
        return near.Value is null || _riding ? null : new Offer("pêcher ici", () => Cast(near.Key, near.Value), ContourKind.Use, near.Value);
    }

    // ───────────────────────────── La partie ─────────────────────────────

    private List<FishKind> FishKinds() => Catalog.Fish.Select(f => f.ToKind()).ToList();

    private async void Cast(HexCoord cell, FishingSpot spot)
    {
        if (IsFishing || Fishing.Pick(FishKinds(), Sky.Season, WorldHour, Raining, Seed, _fishLog.Casts) is not { } fish)
        {
            return;
        }

        StopWalking();
        _gathering = true;
        (_fishedCell, _fishedSpot) = (cell, spot);
        spot.Calm = true;
        _heroView.FaceTowards(spot.GlobalPosition);
        var rig = new FishingRig { Name = "FishingRig", Bearer = _heroView, Water = spot.GlobalPosition, Lift = 1.25f };
        _rig = rig;
        AddChild(rig);
        rig.FloatShown = false;
        _heroView.Posture = "Fish_Hold";
        _ = _heroView.PlayAction("Fish_Cast");
        await Pause(0.55f);
        if (_rig != rig)
        {
            return;
        }

        Game.Instance.Audio.Play(Sfx.Swing, -9f, 1.2f);
        rig.Lift = 0.5f;
        await Pause(0.35f);
        if (_rig != rig)
        {
            return;
        }

        rig.FloatShown = true;
        Game.Instance.Audio.PlayAt(Sfx.Plop, rig.Water, 0f);
        FishingSpot.Ring(spot, Vector3.Zero, 0.8f, 1.2f);
        _line = new FishingLine(fish, Seed, _fishLog.Casts);
        _fishLog = _fishLog with { Casts = _fishLog.Casts + 1 };
    }

    /// <summary>Le temps passe au bout du fil. En pause ou devant une fenêtre, il attend.</summary>
    private void TickFishing(float delta)
    {
        if (_rig is not { } rig || _line is not { } line)
        {
            return;
        }

        if (Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack).Length() > 0.5f)
        {
            StopFishing();
            return;
        }

        FishingStage before = line.Stage;
        bool wasPulling = line.Pulling;
        (bool pressed, bool held) = _angler?.Invoke(line) ?? (Input.IsActionJustPressed(InputActions.Interact), Input.IsActionPressed(InputActions.Interact));
        line.Tick(delta, pressed, held);
        ShowLine(rig, line, before, wasPulling, held, delta);
        if (line.IsOver)
        {
            EndCast(line);
        }
    }

    private void ShowLine(FishingRig rig, FishingLine line, FishingStage before, bool wasPulling, bool reeling, float delta)
    {
        _bob = Mathf.MoveToward(_bob, 0f, delta * 0.45f);
        if (line.Nibbled)
        {
            _bob = 0.09f;
            Game.Instance.Audio.PlayAt(Sfx.Plop, rig.Water, -9f, 1.35f);
            FishingSpot.Ring(_fishedSpot!, Vector3.Zero, 0.45f, 0.9f);
        }

        if (line.Stage != before && line.Stage == FishingStage.Bite)
        {
            Game.Instance.Audio.PlayAt(Sfx.FishPull, rig.Water, 2f);
            FishingSpot.Ring(_fishedSpot!, Vector3.Zero, 1.1f, 1f);
        }

        if (line.Stage != before && line.Stage == FishingStage.Fight)
        {
            _heroView.Posture = "Fish_Reel";
            Game.Instance.Audio.PlayAt(Sfx.Splash, rig.Water, -5f);
        }

        if (line.Stage != FishingStage.Fight)
        {
            (rig.Lift, rig.Bend, rig.Dip) = (0.5f, line.Stage == FishingStage.Bite ? 0.28f : 0.04f, line.Stage == FishingStage.Bite ? 0.34f : _bob);
            return;
        }

        if (line.Pulling && !wasPulling)
        {
            Game.Instance.Audio.PlayAt(Sfx.FishPull, rig.Water, 0f, 0.95f + (GD.Randf() * 0.15f));
        }

        if (reeling && !line.Pulling && GD.Randf() < delta * 5f)
        {
            Game.Instance.Audio.Play(Sfx.Reel, -4f);
        }

        // Il se rapproche en zigzag : on voit le fil couper l'eau.
        Vector3 spot = _fishedSpot!.GlobalPosition, foot = _heroView.GlobalPosition;
        Vector3 away = (spot - foot) with { Y = 0f }, side = away.Normalized().Cross(Vector3.Up);
        float weave = Mathf.Sin(Time.GetTicksMsec() * 0.0024f) * (line.Pulling ? 0.9f : 0.35f);
        rig.Water = (foot + (away * Mathf.Lerp(0.42f, 1f, (float)line.Distance)) + (side * weave)) with { Y = TerrainRelief.WaterLevel };
        (rig.Lift, rig.Bend, rig.Dip) = (reeling ? 0.95f : 0.62f, 0.12f + (0.75f * (float)line.Tension), 0.10f + (line.Pulling ? 0.18f : 0f));
        if (GD.Randf() < delta * (line.Pulling ? 5f : 1.5f))
        {
            FishingSpot.Ring(_fishedSpot, _fishedSpot.ToLocal(rig.Water), line.Pulling ? 0.8f : 0.45f, 0.9f);
        }
    }

    /// <summary>Ce que dit l'invite pendant la pêche, et le cercle de tension. Après RefreshOffer, qui efface tout.</summary>
    private void ShowFishingPrompt()
    {
        if (_rig is not { } rig || _line is not { } line || MenuOpen)
        {
            return;
        }

        string key = InputActions.KeyOf(InputActions.Interact);
        _worldPrompt.Visible = true;
        _worldPrompt.Text = line.Stage switch
        {
            FishingStage.Waiting => "ATTENDS QUE LE BOUCHON PLONGE",
            FishingStage.Bite => $"{key} : FERRER",
            _ => line.Pulling ? "IL TIRE : RELÂCHE" : $"MAINTENIR {key} : RAMENER",
        };
        if (line.Stage is FishingStage.Bite or FishingStage.Fight && !Camera.IsPositionBehind(rig.FloatAt))
        {
            float tension = line.Stage == FishingStage.Bite ? 0f : (float)line.Tension;
            _holdRing.Place(Camera.UnprojectPosition(rig.FloatAt + (Vector3.Up * 0.9f)), tension, tension < 0.55f ? Inks.Awakening.Lerp(Inks.Gold, tension / 0.55f) : Inks.Gold.Lerp(Inks.Ember, (tension - 0.55f) / 0.35f));
        }
    }

    private void EndCast(FishingLine line)
    {
        FishingSpot spot = _fishedSpot!;
        if (line.Stage == FishingStage.Lost)
        {
            Game.Instance.Audio.PlayAt(line.End == FishingEnd.Snapped ? Sfx.Reel : Sfx.Plop, _rig!.Water, line.End == FishingEnd.Snapped ? 6f : -2f);
            _toasts.Show(null, line.End switch
            {
                FishingEnd.TooSoon => "Trop tôt. Il goûtait.",
                FishingEnd.TooLate => "Trop tard. Il a mangé, il dit merci.",
                FishingEnd.Snapped => "Le fil a cassé. Quand il tire, laisse-lui du fil.",
                _ => "Il s'est décroché.",
            }, Inks.Faded);
            StopFishing();
            return;
        }

        Land(line.Fish, spot);
    }

    /// <summary>Il sort de l'eau, vole jusqu'aux mains, et finit dans le sac.</summary>
    private async void Land(Catch caught, FishingSpot spot)
    {
        FishResource data = Catalog.Fish.First(f => f.Item.Id == caught.Kind.Id);
        Vector3 from = _rig!.Water;
        _line = null;
        bool first = !_fishLog.Best.ContainsKey(caught.Kind.Id);
        (_fishLog, bool record) = Fishing.Note(_fishLog, caught);
        _inventory.Add(data.Item.Id, 1);
        if (--spot.Left <= 0)
        {
            _gathered[_fishedCell] = PlaySeconds + SpotRestSeconds;
        }

        Game.Instance.Audio.PlayAt(Sfx.Splash, from, 0f);
        FishingSpot.Ring(spot, spot.ToLocal(from), 1.2f, 1.1f);
        _rig.FloatShown = false;
        (_rig.Lift, _rig.Bend) = (1.2f, 0f);
        Node3D fish = FishingSpot.NewFish(Mathf.Clamp(caught.Size / 100f, 0.2f, 1.4f));
        AddChild(fish);
        Vector3 to = _heroView.GlobalPosition + (_heroView.Forward * 0.55f) + (Vector3.Up * 1.25f);
        Tween tween = fish.CreateTween();
        tween.TweenMethod(Callable.From<float>(t =>
        {
            fish.GlobalPosition = from.Lerp(to, t) + (Vector3.Up * (3.2f * t * (1f - t)));
            fish.Rotation = new Vector3(0f, _heroView.Rotation.Y, Mathf.Sin(t * 26f) * 0.5f);
        }), 0f, 1f, 0.6);
        await Pause(0.62f);
        Game.Instance.Audio.Play(Sfx.Hit, -14f, 1.5f);
        _toasts.Show(data.Item.Icon, $"{data.Item.Name}, {caught.Size} cm{(record ? "  ·  ta plus belle prise" : string.Empty)}{(first && data.FirstWords.Length > 0 ? $"\n{data.FirstWords}" : string.Empty)}", record ? Inks.Gold : null);
        Note(NoteKind.Craft, $"Pêche : {data.Item.Name}, {caught.Size} cm");
        Log.Info(LogCategory, $"Pêche : {caught.Kind.Id}, {caught.Size} cm.");
        await Pause(1.1f);
        fish.QueueFree();
        Game.Instance.Audio.Play(Sfx.Stow);
        StopFishing();
        RefreshExplorationHud();
        SaveIfDue();
    }

    /// <summary>On range la canne : prise, ratée, ou parce qu'on a mieux à faire.</summary>
    private void StopFishing()
    {
        if (!IsFishing)
        {
            return;
        }

        if (IsInstanceValid(_fishedSpot))
        {
            _fishedSpot!.Calm = false;
        }

        _rig!.QueueFree();
        (_rig, _line, _fishedSpot, _fishedCell, _bob) = (null, null, null, default, 0f);
        if (_heroView.Posture is "Fish_Hold" or "Fish_Reel")
        {
            _heroView.Posture = null;
        }

        _gathering = false;
    }
}
