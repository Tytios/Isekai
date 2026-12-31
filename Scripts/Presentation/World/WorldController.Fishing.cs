using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La pêche (notes de conception §11.13) : un bon coin se voit à ses ronds dans l'eau. Il faut une canne et un appât ; on
/// lance, on attend que le bouchon plonge, on ferre, puis on ramène par des gestes au bon moment. Tout se passe dans le monde, sans fenêtre ; marcher, c'est renoncer.
/// </summary>
/// <remarks>Ce qui mord et comment il tire : <see cref="Fishing"/>, <see cref="FishingLine"/> et <see cref="FishingRod"/>.</remarks>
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
    private FishingGauge _gauge = null!;
    private int _shownStroke;
    private float _jerk;

    /// <summary>La canne de cette partie.</summary>
    private FishingRod _rodUsed = new(string.Empty, 1);

    /// <summary>Qui appuie à la place du joueur (option « gestes automatiques », sondes, captures).</summary>
    private System.Func<FishingLine, bool>? _angler;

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
            spot.IsRare = Fishing.RareOf(cell, FishKinds(), Seed) is not null;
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

    // ───────────────────────────── La canne et l'appât ─────────────────────────────

    /// <summary>La canne qui pêche le mieux, dans son état du moment.</summary>
    private FishingRod? BestRod()
    {
        foreach (ItemResource item in Catalog.Items.Where(i => i.RodReach > 0f && _inventory.Count(i.Id) == 0))
        {
            // Vendue ou donnée : la prochaine sera neuve.
            _upkeep.Forget(item.Id);
        }

        return Catalog.Items.Where(i => i.RodReach > 0f && _inventory.Count(i.Id) > 0).Select(i => new FishingRod(i.Id, i.RodReach))
            .OrderByDescending(ReachOf).FirstOrDefault();
    }

    private double ReachOf(FishingRod rod) => rod.ReachWhen(_upkeep.ConditionOf(rod.Id, SolidityOf(rod.Id)));

    private ItemResource? Bait() => Catalog.Items.FirstOrDefault(i => i.IsBait && _inventory.Count(i.Id) > 0);

    private void WearRod(int points)
    {
        if (_upkeep.Use(_rodUsed.Id, SolidityOf(_rodUsed.Id), points))
        {
            _toasts.Show(_itemsById[_rodUsed.Id].Icon, _upkeep.ConditionOf(_rodUsed.Id, SolidityOf(_rodUsed.Id)) == Condition.Spent
                ? $"{ItemName(_rodUsed.Id)} : au bout du rouleau. Elle ne pardonne plus rien." : $"{ItemName(_rodUsed.Id)} : usée. Un forgeron ou une trousse d'entretien lui ferait du bien.", Inks.Faded);
        }
    }

    // ───────────────────────────── La partie ─────────────────────────────

    private List<FishKind> FishKinds() => Catalog.Fish.Select(f => f.ToKind()).ToList();

    private async void Cast(HexCoord cell, FishingSpot spot)
    {
        if (IsFishing || Fishing.Pick(Fishing.KindsAt(cell, FishKinds(), Seed), Sky.Season, WorldHour, Raining, Seed, _fishLog.Casts) is not { } fish)
        {
            return;
        }

        if (BestRod() is not { } best)
        {
            _toasts.Show(null, "Il te faut une canne. Deux bûches et une botte de vacoa suffisent à en fabriquer une.", Inks.Faded);
            return;
        }

        if (Bait() is not { } bait)
        {
            _toasts.Show(null, "Il te faut un appât. Les vers aiment la terre grasse, sous les feuilles mortes.", Inks.Faded);
            return;
        }

        _rodUsed = best;
        StopWalking();
        _gathering = true;
        (_fishedCell, _fishedSpot) = (cell, spot);
        spot.Calm = true;
        _heroView.FaceTowards(spot.GlobalPosition);
        var rig = new FishingRig { Name = "FishingRig", Bearer = _heroView, Water = spot.GlobalPosition, Lift = 1.25f, Wood = RodTint(best.Id) };
        _rig = rig;
        Teach(LessonBook.Fishing);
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
        _inventory.TryRemove(bait.Id, 1);
        WearRod(FishingRod.CastWear);
        bool blessed = _blessings.Has(Boon.Fish, PlaySeconds);
        _line = new FishingLine(fish, Seed, _fishLog.Casts, ReachOf(best) * (blessed ? Blessings.FishReach : 1), blessed);
        _shownStroke = 0;
        _fishLog = _fishLog with { Casts = _fishLog.Casts + 1 };
        _fishShown = _angler is null && _lessons.Open($"show_{LessonBook.Fishing}");
        if (_fishShown)
        {
            // Un petit poisson facile, pour de faux : il ne rapporte rien et ne coûte rien.
            _lineAfter = _line;
            _line = new FishingLine(fish with { Kind = fish.Kind with { Strength = 0.2, Length = ShownStrokes + 3 } }, 5, 0, eager: true);
        }
    }

    /// <summary>Gestes montrés la première fois, avant de rendre la canne.</summary>
    private const int ShownStrokes = 2;

    // La première fois, le héros montre comment on fait : la vraie ligne attend derrière.
    private bool _fishShown;
    private FishingLine? _lineAfter;

    /// <summary>Ce que fait quelqu'un qui sait : ferrer quand ça plonge, ramener quand l'anneau touche le cercle.</summary>
    private static bool? ShowsHow(FishingLine line) => line.Stage switch
    {
        FishingStage.Waiting => false,
        FishingStage.Bite => true,
        _ => line.Elapsed >= line.Stroke.Lead,
    };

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

        if (_fishShown && (line.Stage is FishingStage.Landed or FishingStage.Lost || line.Stroke.Number > ShownStrokes || Input.IsActionJustPressed(InputActions.Interact)))
        {
            // Assez vu : le vrai lancer commence, dans la même eau.
            _fishShown = false;
            _heroView.Posture = "Fish_Hold";
            rig.Water = _fishedSpot!.GlobalPosition;
            _gauge.Visible = false;
            _shownStroke = 0;
            _line = _lineAfter;
            _toasts.Show(null, "À toi.", Inks.Gold);
            return;
        }

        FishingStage before = line.Stage;
        bool pressed = (_fishShown ? ShowsHow(line) : _angler?.Invoke(line)) ?? (Input.IsActionJustPressed(InputActions.Interact) || Input.IsActionJustPressed(InputActions.React)
            || (Game.Instance.Settings.AutoReactions && line.Stage == FishingStage.Fight && line.Elapsed >= line.Stroke.Lead + (line.Stroke.Window * 0.5)));
        line.Tick(delta, pressed);
        ShowLine(rig, line, before, delta);
        ShowStroke(rig, line);
        if (line.IsOver)
        {
            EndCast(line);
        }
    }

    private static Color RodTint(string id) => id switch
    {
        "rod_tamarin" => new Color(0.46f, 0.21f, 0.08f),
        "rod_master" => new Color(0.17f, 0.15f, 0.27f),
        _ => new Color(0.52f, 0.42f, 0.20f),
    };

    private void ShowLine(FishingRig rig, FishingLine line, FishingStage before, float delta)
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

        if (before != FishingStage.Fight)
        {
            (rig.Lift, rig.Bend, rig.Dip) = (0.5f, line.Stage == FishingStage.Bite ? 0.28f : 0.04f, line.Stage == FishingStage.Bite ? 0.34f : _bob);
            return;
        }

        // Il se rapproche en zigzag : on voit le fil couper l'eau. Un bon geste donne un coup de rein, un raté le laisse filer.
        _jerk = Mathf.MoveToward(_jerk, 0f, delta * 1.8f);
        Vector3 spot = _fishedSpot!.GlobalPosition, foot = _heroView.GlobalPosition;
        Vector3 away = (spot - foot) with { Y = 0f }, side = away.Normalized().Cross(Vector3.Up);
        float strength = (float)line.Fish.Kind.Strength, weave = Mathf.Sin(Time.GetTicksMsec() * 0.0024f) * (0.35f + (0.45f * strength));
        Vector3 goal = (foot + (away * Mathf.Lerp(1f, 0.42f, (float)line.Progress)) + (side * weave)) with { Y = TerrainRelief.WaterLevel };
        rig.Water = rig.Water.Lerp(goal, 1f - Mathf.Exp(-5f * delta));
        (rig.Lift, rig.Bend, rig.Dip) = (0.72f + (0.3f * _jerk), 0.22f + (0.35f * strength) + (0.3f * Mathf.Abs(_jerk)), 0.14f);
        if (GD.Randf() < delta * (1.5f + (3f * strength)))
        {
            FishingSpot.Ring(_fishedSpot, _fishedSpot.ToLocal(rig.Water), 0.45f + (0.3f * strength), 0.9f);
        }
    }

    /// <summary>L'anneau de chaque geste, et ce qu'il a donné.</summary>
    private void ShowStroke(FishingRig rig, FishingLine line)
    {
        if (line.Verdict != DefenseOutcome.None)
        {
            bool missed = line.Verdict == DefenseOutcome.Missed, perfect = line.Verdict == DefenseOutcome.Perfect;
            _jerk = missed ? -1f : 1f;
            _gauge.Ring.ShowResult(missed ? line.Offset is null ? "Raté" : line.Offset < 0 ? "Trop tôt" : "Trop tard" : perfect ? "Parfait !" : "Bien !", missed ? Inks.Ember : Inks.Gold, missed ? 0 : perfect ? 2 : 1);
            Game.Instance.Audio.PlayAt(missed ? Sfx.FishPull : Sfx.Reel, rig.Water, missed ? 1f : -2f, perfect ? 1.2f : 1f);
            if (missed && !_fishShown)
            {
                WearRod(FishingRod.MissWear);
            }
        }

        if (line.Stage != FishingStage.Fight)
        {
            return;
        }

        (_gauge.Length, _gauge.Progress, _gauge.StrandsLeft, _gauge.Strands) = (line.Length, (float)line.Progress, FishingLine.MaxMisses - line.Misses, FishingLine.MaxMisses);
        if (line.Elapsed >= 0 && _shownStroke != line.Stroke.Number)
        {
            _shownStroke = line.Stroke.Number;
            // La consigne une fois suffit.
            _gauge.Ring.Begin(line.Stroke.Number == 1 ? "Ramène" : string.Empty, line.Stroke.Lead, line.Stroke.Window, line.Stroke.Perfect, key: InputActions.KeyOf(InputActions.Interact));
        }

        if (_shownStroke == line.Stroke.Number)
        {
            _gauge.Ring.Elapsed = line.Elapsed;
        }
    }

    /// <summary>Ce que dit l'invite pendant la pêche, et la place de l'anneau. Après RefreshOffer, qui efface tout.</summary>
    private void ShowFishingPrompt()
    {
        _gauge.Visible = _rig is not null && _line is { Stage: FishingStage.Fight or FishingStage.Lost } && !MenuOpen;
        if (_rig is not { } rig || _line is not { } line || MenuOpen)
        {
            return;
        }

        if (line.Stage is FishingStage.Waiting or FishingStage.Bite)
        {
            bool bite = line.Stage == FishingStage.Bite;
            _keyBadge.PlaceOn(Camera, rig.FloatAt + (Vector3.Up * 0.8f), _heroView.GlobalPosition, new BadgeLook(
                bite ? InputActions.KeyOf(InputActions.Interact) : string.Empty, bite ? "Ferre !" : _fishShown ? "Regarde" : "Attends", string.Empty, bite ? UI.Inks.Gold : UI.Inks.Faded, UI.Inks.Faded));
        }

        if (_gauge.Visible)
        {
            Rect2 screen = GetViewport().GetVisibleRect().GrowIndividual(-170f, -180f, -170f, -260f);
            Vector3 at = rig.FloatAt + (Vector3.Up * 1.3f);
            // À côté du bouchon : on doit voir le poisson se débattre.
            _gauge.Position = Camera.IsPositionBehind(at) ? screen.GetCenter() : (Camera.UnprojectPosition(at) + new Vector2(165f, -70f)).Clamp(screen.Position, screen.End);
        }
    }

    private void EndCast(FishingLine line)
    {
        _gauge.Visible = false;
        FishingSpot spot = _fishedSpot!;
        if (line.Stage == FishingStage.Lost)
        {
            if (line.End == FishingEnd.Snapped)
            {
                WearRod(FishingRod.SnapWear);
            }

            Game.Instance.Audio.PlayAt(line.End == FishingEnd.Snapped ? Sfx.Reel : Sfx.Plop, _rig!.Water, line.End == FishingEnd.Snapped ? 6f : -2f);
            _toasts.Show(null, line.End switch
            {
                FishingEnd.TooSoon => "Trop tôt. Il goûtait.",
                FishingEnd.TooLate => "Trop tard. Il a mangé, il dit merci.",
                _ => "Le fil a cassé. Il garde l'hameçon en souvenir.",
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
        (_rig, _line, _fishedSpot, _fishedCell, _bob, _jerk) = (null, null, null, default, 0f, 0f);
        (_fishShown, _lineAfter) = (false, null);
        _gauge.Visible = false;
        if (_heroView.Posture is "Fish_Hold" or "Fish_Reel")
        {
            _heroView.Posture = null;
        }

        _gathering = false;
    }
}
