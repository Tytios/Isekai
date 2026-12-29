using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// La fluidité, lieu par lieu (« --show=tour:walk », « run », « places », « den », « fight », « menus », avec
/// « --disable-vsync ») : le héros marche pour de vrai, et chaque image trop longue est notée avec sa cause probable. Une
/// moyenne ne montre pas les à-coups.
/// </summary>
public partial class WorldController
{
    private async Task MeasureTour(string which)
    {
        await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _engageAllowedAt = which == "fight" ? 0 : double.MaxValue;
        switch (which)
        {
            case "walk":
                // Du départ au porche, à pied, puis dans la rue et le hall.
                Vector3 gate = Hamlet!.ToGlobal(new Vector3(0f, 0f, Hamlet.Plan.Radius + 1f));
                WalkTo(gate);
                await Leg("en marchant vers le village", 40, () => InHamlet || _heroRoute.Count == 0);
                WalkTo(Hamlet.GlobalPosition);
                await Leg("par le porche", 5);
                await Leg("dans la rue", 10, spin: 36f);
                for (int round = 1; round <= 2; round++)
                {
                    await ThroughTheDoor(() => EnterRoom(Hall));
                    await Leg($"hall, entrée {round}", 6, spin: 30f);
                    await ThroughTheDoor(LeaveRoom);
                    await Leg($"sortie du hall {round}", 3);
                }

                break;
            case "tavern":
                await ThroughTheDoor(() => EnterRoom(Tavern));
                await Leg("taverne", 8, spin: 45f);
                await ThroughTheDoor(LeaveRoom);
                await Leg("sortie de la taverne", 3);
                await ThroughTheDoor(() => EnterRoom(_here!.Houses[0]));
                await Leg("maison", 6, spin: 45f);
                await ThroughTheDoor(LeaveRoom);
                await Leg("sortie de la maison", 3);
                break;
            case "run":
                // Un grand tour en courant : le monde se construit devant.
                foreach (int direction in new[] { 0, 2, 4 })
                {
                    HexCoord goal = HexCoord.Range(_camp, 24).Where(c => c.DistanceTo(_camp) >= 20 && _map.IsWalkable(c)).OrderBy(c => c.DistanceTo(_camp + (HexCoord.Ring(HexCoord.Zero, 22).ElementAt(direction * 22)))).First();
                    WalkTo(Grid.CellToWorld(goal));
                    Input.ActionPress(InputActions.Sprint);
                    await Leg($"course {direction / 2 + 1}", 18, () => _heroRoute.Count == 0);
                }

                Input.ActionRelease(InputActions.Sprint);
                break;
            case "places":
                foreach (Settlement place in _settlements)
                {
                    StandOn(HexCoord.Range(place.Cell, 14).Where(c => _map.IsWalkable(c) && c.DistanceTo(place.Cell) >= 7).OrderBy(c => c.DistanceTo(place.Cell)).ThenBy(c => c.Q).DefaultIfEmpty(place.Cell).First());
                    CameraRig.SnapTo(_heroView.GlobalPosition);
                    RefreshFog(force: true);
                    await ToSignal(GetTree().CreateTimer(2.0), SceneTreeTimer.SignalName.Timeout);
                    await Leg($"autour de {place.Data.Name}", 6, spin: 60f);
                }

                break;
            case "den":
                StageBandits(6);
                StandOn(_living!.Camp!.Cell);
                await Leg("devant le repaire", 3);
                await ThroughTheDoor(EnterDen);
                await Leg("repaire, entrée", 4);
                foreach (var room in _den!.Plan.Rooms)
                {
                    _heroView.SnapTo(_den.At(room.Center));
                    CameraRig.SnapTo(_heroView.GlobalPosition);
                    await Leg("salle du repaire", 4, spin: 90f);
                }

                break;
            case "fight":
                // Deux combats de suite : ce qui n'accroche que la première fois se voit tout de suite.
                for (int i = 1; i <= 2; i++)
                {
                    await Leg($"avant le combat {i}", 2);
                    _heroHp = MaxHeroHp;
                    WorldMonster foe = _monsters.Where(m => _map.IsWalkable(m.Cell) && HexCoord.Ring(m.Cell, 1).Any(Free)).OrderBy(m => m.Cell.DistanceTo(_heroCell)).ThenBy(m => m.Level).First();
                    StandOn(HexCoord.Ring(foe.Cell, 1).First(Free));
                    await Leg($"approche {i}", 1.5);
                    bool engaged = false;
                    await Leg($"combat {i}, début", 3, () => { if (!engaged) { engaged = true; Clash(foe, first: true, null); } return false; });
                    await Leg($"combat {i}, suite", 22, () => _combat is null);
                    await Leg($"combat {i}, retour", 4);
                }

                break;
            case "save":
                for (int i = 0; i < 6; i++)
                {
                    SaveNow();
                    await Leg("sauvegarde", 1);
                }

                break;
            case "menus":
                foreach ((string name, Action open) in new (string, Action)[] { ("sac", OpenBag), ("quêtes", OpenJournal), ("deck", OpenDeck), ("carte", OpenWorldMap), ("bestiaire", OpenBestiary), ("compétences", OpenSkills) })
                {
                    for (int round = 1; round <= 2; round++)
                    {
                        open();
                        await Leg($"{name}, ouverture {round}", 2.5);
                        Press(InputActions.Cancel);
                        await Leg($"{name}, fermeture {round}", 1);
                    }
                }

                break;
        }

        // Dans un village, personne ne se bat : la mesure n'y vaudrait rien.
        bool Free(HexCoord cell) => _map.IsWalkable(cell) && !InCampZone(cell);

        static void Press(StringName action)
        {
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        }
    }

    /// <summary>Un bout de trajet : sa durée au plus, et la caméra qui tourne de tant de degrés par seconde.</summary>
    private async Task Leg(string what, double seconds, Func<bool>? done = null, float spin = 0f)
    {
        Rid window = GetViewport().GetViewportRid();
        ulong begun = Time.GetTicksUsec(), last = begun;
        int garbage = GC.CollectionCount(0), full = GC.CollectionCount(2);
        double paused = GC.GetTotalPauseDuration().TotalMilliseconds, pipes = Pipes(), process = 0, card = 0, draw = 0;
        var times = new List<double>();
        long eaten = GC.GetTotalAllocatedBytes();
        int sweeps = garbage;
        double stopped = paused;
        while (Time.GetTicksUsec() - begun < seconds * 1_000_000 && (done is null || !done()))
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            ulong now = Time.GetTicksUsec();
            double took = (now - last) / 1000.0, pause = GC.GetTotalPauseDuration().TotalMilliseconds, made = Pipes();
            last = now;
            times.Add(took);
            process += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
            draw += RenderingServer.ViewportGetMeasuredRenderTimeCpu(window) + RenderingServer.GetFrameSetupTimeCpu();
            card += RenderingServer.ViewportGetMeasuredRenderTimeGpu(window);
            if (spin != 0f)
            {
                CameraRig.RestoreYaw(CameraRig.Yaw + Mathf.DegToRad(spin * (float)(took / 1000.0)));
            }

            if (took > 16.7 && times.Count(t => t > 16.7) <= 12)
            {
                Log.Info(LogCategory, $"  à-coup {what} +{(now - begun) / 1_000_000.0:0.00} s : {took:0} ms (mémoire {pause - paused:0.0} ms, gén. {GC.CollectionCount(0) - garbage}/{GC.CollectionCount(2) - full}, matières préparées {made - pipes:0}, tracé {RenderingServer.ViewportGetMeasuredRenderTimeCpu(window):0.0}, carte {RenderingServer.ViewportGetMeasuredRenderTimeGpu(window):0.0})");
            }

            (paused, pipes, garbage, full) = (pause, made, GC.CollectionCount(0), GC.CollectionCount(2));
        }

        if (times.Count == 0)
        {
            Log.Info(LogCategory, $"Trajet {what} : rien à mesurer.");
            return;
        }

        int slow = times.Count(t => t > 16.7), seen = times.Count;
        double average = times.Average();
        times.Sort();
        Log.Info(LogCategory, $"Trajet {what} : {1000 / average:0} images par seconde, 1 % au-dessus de {times[(int)(seen * 0.99)]:0.0} ms, {slow} à-coups, pire {times[^1]:0} ms (jeu {process / seen:0.0}, préparation {draw / seen:0.0}, carte {card / seen:0.0}, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} tracés, {(GC.GetTotalAllocatedBytes() - eaten) / 1024.0 / seen:0} Ko par image, {GC.CollectionCount(0) - sweeps} ménages de {(GC.GetTotalPauseDuration().TotalMilliseconds - stopped) / Math.Max(1, GC.CollectionCount(0) - sweeps):0.0} ms).");

        static double Pipes() => new[] { Performance.Monitor.PipelineCompilationsMesh, Performance.Monitor.PipelineCompilationsSurface, Performance.Monitor.PipelineCompilationsDraw, Performance.Monitor.PipelineCompilationsSpecialization, Performance.Monitor.PipelineCompilationsCanvas }.Sum(m => Performance.GetMonitor(m));
    }
}
