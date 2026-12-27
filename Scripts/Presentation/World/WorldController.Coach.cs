using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// La carriole des voyageurs (notes de conception §11.15) : dès qu'un village relevé reprend vie, elle s'y arrête, et l'on va
/// d'un village connu à l'autre pour quelques pièces. Les règles sont dans <see cref="Coach"/>.
/// </summary>
/// <remarks>
/// Le même arrêt sert de repère dans chaque village. Il est toujours là, la carriole aussi : la cochère a une cousine
/// à chaque arrêt, et elles s'appellent toutes Sidonie.
/// </remarks>
public partial class WorldController
{
    private const string CoachPiece = "coach";

    /// <summary>Elle roule de jour.</summary>
    private const double CoachFrom = 6, CoachTo = 21;

    private UnitView? _coachHorse, _coachDriver;
    private Settlement? _coachOf;

    /// <summary>La ligne existe dès qu'un premier village relevé a de quoi remplir un banc.</summary>
    private bool CoachRuns => !IsGuest && _settlements.Any(s => s.Data.IsFallen && LifeOf(s) >= Coach.StopsFrom);

    private bool HasCoach(Settlement town) => town.Data.CoachScene is not null && (!town.Data.IsFallen || LifeOf(town) >= Coach.StopsFrom);

    /// <summary>Où l'on peut aller d'ici : les villages où l'on a déjà mis les pieds.</summary>
    private IEnumerable<(Settlement Town, CoachTrip Trip)> CoachStops()
        => _here is not { } here ? Enumerable.Empty<(Settlement, CoachTrip)>()
            : _settlements.Where(s => s != here && s.Visited && HasCoach(s))
                .Select(s => (Town: s, Meters: Coach.Distance(CoachRoads, here.Index, s.Index)))
                .Where(s => s.Meters is not null)
                .Select(s => (s.Town, Coach.Trip(s.Meters!.Value)))
                .OrderBy(s => s.Item2.Meters);

    private List<CoachRoad>? _coachRoads;

    private List<CoachRoad> CoachRoads => _coachRoads ??= Enumerable.Range(0, _settlements.Count)
        .SelectMany(a => Enumerable.Range(a + 1, _settlements.Count - a - 1).Where(b => AreNeighbours(a, b)).Select(b => new CoachRoad(a, b, LengthOf(RoadBetween(a, b)))))
        .ToList();

    /// <summary>La cochère et son cheval suivent le village d'ici.</summary>
    private void TickCoach(Settlement here, HamletView hamlet)
    {
        bool there = CoachRuns && HasCoach(here) && hamlet.PieceAt(CoachPiece) is not null;
        if (there && _coachOf == here)
        {
            RefreshCoach();
            return;
        }

        _coachHorse?.QueueFree();
        _coachDriver?.QueueFree();
        (_coachHorse, _coachDriver, _coachOf) = (null, null, null);
        if (!there || Catalog.Living is not { Horse: { } horse, Coach: { Visual: { } look } driver })
        {
            return;
        }

        _coachOf = here;
        _coachHorse = UnitView.Create(horse, "CoachHorse");
        _coachDriver = UnitView.Create(look, "CoachDriver");
        foreach ((UnitView view, string place) in new[] { (_coachHorse, "coach_horse"), (_coachDriver, "coach_driver") })
        {
            AddChild(view);
            view.SnapTo(hamlet.PlacePosition(place, 0));
            view.FaceNow(view.GlobalPosition + (hamlet.FacingAt(place) ?? Vector3.Back));
        }

        _coachDriver.SetLabel(driver.Name, new Color(1f, 0.86f, 0.55f));
        RefreshCoach();
    }

    private void RefreshCoach()
    {
        bool shown = _combat is null && !InDen && _coachOf == _here;
        foreach (UnitView? view in new[] { _coachHorse, _coachDriver })
        {
            if (view is not null)
            {
                view.Visible = shown && (view == _coachHorse || WorldHour is >= CoachFrom and < CoachTo);
            }
        }
    }

    private void OpenCoach()
    {
        _heroView.PlayIdle();
        PeddlerResource driver = Catalog.Living!.Coach!;
        if (WorldHour is < CoachFrom or >= CoachTo)
        {
            _choiceMenu.Open("La carriole", "Une couverture sur le banc, et un écriteau : « Je dors. Le cheval aussi. Demain, six heures. »", () => new List<MenuChoice>(), "banner_village");
            return;
        }

        _coachDriver?.FaceTowards(_heroView.GlobalPosition);
        string hello = driver.Greetings[(Today + _here!.Index) % driver.Greetings.Length];
        _choiceMenu.Open($"{driver.Name} · la carriole", hello, () =>
        {
            List<MenuChoice> stops = CoachStops().Select(s => new MenuChoice(
                $"{s.Town.Data.Name.ToUpperInvariant()}  ·  {Coins.Text(s.Trip.Price).ToUpperInvariant()}",
                () =>
                {
                    _ = RideCoach(s.Town, s.Trip);
                    return null;
                },
                _purse.Copper >= s.Trip.Price,
                $"Environ {Hours(s.Trip.Hours)} de route. Rien à surveiller : on regarde passer les arbres.")).ToList();
            stops.Add(new MenuChoice("DISCUTER", () => driver.Chatter[_talkRandom.Next(0, driver.Chatter.Length)]));
            return stops;
        }, "banner_trade");
    }

    private static string Hours(double hours) => hours < 1 ? "une demi-heure" : hours < 1.75 ? "une heure" : $"{System.Math.Round(hours):0} heures";

    /// <summary>Le noir, des sabots, et l'on descend à l'arrêt d'en face.</summary>
    private async Task RideCoach(Settlement town, CoachTrip trip)
    {
        if (_changingRoom || !_purse.TrySpend(trip.Price))
        {
            return;
        }

        _changingRoom = true;
        _choiceMenu.Close();
        Game.Instance.Audio.Play(Sfx.Coins);
        await Curtain(1f, 0.45);
        for (int i = 0; i < 4; i++)
        {
            Game.Instance.Audio.Play(Sfx.StepWood, -5f, 0.8f + (0.1f * (i % 2)));
            await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        }

        PassTime(trip.Hours);
        StepOffAt(town);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveNow();
        await Curtain(0f, 0.7);
        _changingRoom = false;
        Log.Info(LogCategory, $"Carriole : {town.Data.Name}, {trip.Meters:0} m, {trip.Hours} h, {trip.Price} pièces.");
    }

    /// <summary>Le héros se retrouve à l'arrêt de ce village.</summary>
    private void StepOffAt(Settlement town)
    {
        StopWalking();
        LeaveHorse();
        _wasRiding = false;
        if (InHamlet)
        {
            InHamlet = false;
            Hamlet?.Walker.Leave();
        }

        _heroCell = town.Cell;
        RefreshChunks();
        GoLiveIn(town);
        Vector3 stop = (town.Hamlet!.PieceAt(CoachPiece)?.GetNodeOrNull("Interactions")?.GetChild(0) as Node3D)?.GlobalPosition ?? town.Hamlet.GatePosition;
        _heroView.SnapTo(stop);
        _heroView.FaceTowards(town.Hamlet.GlobalPosition);
        WatchTheCity();
        RefreshFog(force: true);
        town.Welcomed = true;
        EnterHamlet();
        CameraRig.RestoreYaw(town.Hamlet.Rotation.Y);
        CameraRig.SnapTo(stop);
        RefreshExplorationHud();
    }
}
