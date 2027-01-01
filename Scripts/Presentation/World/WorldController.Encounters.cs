using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Rencontres de voyage sans combat : une carriole embourbée, un feu éteint, quelqu'un qui n'est pas perdu du tout. La
/// scène est posée dans le monde, on la voit de loin, et rien n'oblige à s'arrêter. Les règles sont dans
/// <see cref="Encounters"/>, les textes dans <c>Data/Encounters/</c>.
/// </summary>
public partial class WorldController
{
    private const float EncounterReach = 5f;
    private const float EncounterFootprint = 2.6f;

    private EncounterState _encounters = new();
    private Node3D? _encounterView;
    private EncounterResource? _encounter;
    private HexCoord _encounterCell;

    /// <summary>On s'est arrêté : la scène reste là, muette, jusqu'à ce qu'on s'éloigne.</summary>
    private bool _encounterOver;

    private void TickEncounters()
    {
        if (IsGuest || !_tutorial.IsDone || _combat is not null || InDen || InHamlet || MenuOpen)
        {
            return;
        }

        // Une scène ne disparaît jamais sous les yeux du joueur.
        if (_encounterView is not null)
        {
            if (_encounterCell.DistanceTo(_heroCell) > Encounters.Farthest + 1 && _trailLog.Open is null && (_encounterOver || Encounters.SlotOf(Today, WorldHour) != _encounters.Slot))
            {
                ClearEncounter();
            }
            else
            {
                _encounterView.Visible = _map.Contains(_encounterCell) && (_fog.IsVisible(_encounterCell) || _fog.Explored.Contains(_encounterCell));
                return;
            }
        }

        if (_trailLog.Open is not null)
        {
            return;
        }

        _encounters = Encounters.Step(_encounters, Seed, Today, WorldHour, Catalog.Encounters.Where(e => !e.OnTrail).Select(e => e.ToPlan()), _heroCell, EncounterGround);
        if (_encounters.Id is { } id && Catalog.Encounters.FirstOrDefault(e => e.Id == id) is { } encounter && !AgainstSign(new HexCoord(_encounters.CellQ, _encounters.CellR)))
        {
            StageEncounter(encounter, new HexCoord(_encounters.CellQ, _encounters.CellR));
        }
    }

    /// <summary>Une dalle libre, plate et sèche ; <c>true</c> au bord d'une route, <c>null</c> si rien ne peut s'y poser.</summary>
    private bool? EncounterGround(HexCoord cell)
    {
        if (!_map.IsWalkable(cell) || InVillage(cell) || InCampZone(cell) || _ruins.Contains(cell) || _shrines.Any(s => s.Cell.DistanceTo(cell) <= 1) || _dungeonSites.Any(d => d.Cell.DistanceTo(cell) <= 1)
            || _gatherSpots.ContainsKey(cell) || _monsters.Any(m => m.Home.DistanceTo(cell) <= 1) || OnAnyRoad(cell) || AgainstSign(cell)
            || !Grid.FootingAt(Grid.CellToWorld(cell), EncounterFootprint, 2f).IsSound)
        {
            return null;
        }

        if (cell.Neighbors().Any(OnAnyRoad))
        {
            return true;
        }

        // Loin des routes, il faut une clairière : sous les arbres, on ne verrait ni la scène ni les étoiles.
        return cell.Neighbors().Count(c => _world.CellAt(c).Feature == HexFeature.Trees) <= 1 ? false : null;
    }

    private void StageEncounter(EncounterResource encounter, HexCoord cell)
    {
        if (!_map.Contains(cell))
        {
            return;
        }

        (_encounter, _encounterCell, _encounterOver) = (encounter, cell, false);
        _encounterView = BuildScene(encounter, cell);
        Log.Info(LogCategory, $"Rencontre : {encounter.Id} en {cell}.");
    }

    /// <summary>Pose un décor et ses gens sur une dalle (rencontre de voyage, étape d'histoire).</summary>
    private Node3D BuildScene(EncounterResource encounter, HexCoord cell)
    {
        Vector3 at = Grid.SetDown(Grid.CellToWorld(cell), EncounterFootprint, 2f);
        var scene = new Node3D { Name = "Encounter_" + encounter.Id };
        AddChild(scene);
        scene.GlobalPosition = at;
        float turn = Draw.For(Seed, "encounter-turn", cell.Q, cell.R).Next(0, 360);
        Vector3 Spot(Vector3 spot) => at + new Vector3(spot.X, 0f, spot.Y).Rotated(Vector3.Up, Mathf.DegToRad(turn));

        for (int i = 0; i < encounter.Props.Count && i < encounter.PropSpots.Count; i++)
        {
            Node3D prop = encounter.Props[i].Instantiate<Node3D>();
            scene.AddChild(prop);
            prop.GlobalPosition = Grid.OnGround(Spot(encounter.PropSpots[i]));
            prop.RotationDegrees = new Vector3(0f, turn + encounter.PropSpots[i].Z, i == 0 ? encounter.Lean : 0f);
        }

        for (int i = 0; i < encounter.People.Count && i < encounter.PeopleSpots.Count; i++)
        {
            UnitView who = UnitView.Create(encounter.People[i], $"Passant{i}");
            scene.AddChild(who);
            who.SnapTo(Grid.OnGround(Spot(encounter.PeopleSpots[i])));
            who.GlobalPosition += Vector3.Down * encounter.Sunk;
            who.FaceNow(who.GlobalPosition + new Vector3(0f, 0f, 1f).Rotated(Vector3.Up, Mathf.DegToRad(turn + encounter.PeopleSpots[i].Z)));
            who.PlayIdle();
        }

        scene.Visible = _fog.IsVisible(cell) || _fog.Explored.Contains(cell);
        _obstacles.Add(EncounterObstacle(at));
        UprootNear(at, EncounterFootprint);
        // Aucun arbre au travers de la scène.
        RebuildChunkOf(cell);
        return scene;
    }

    private static (Vector2 Center, float Radius) EncounterObstacle(Vector3 at) => (new Vector2(at.X, at.Z), 1.5f);

    private void ClearEncounter()
    {
        if (_encounterView is { } view)
        {
            _obstacles.Remove(EncounterObstacle(view.GlobalPosition));
            view.QueueFree();
        }

        (_encounterView, _encounter) = (null, null);
    }

    private Offer? EncounterOffer(Vector3 hero)
        => _encounter is { } encounter && !_encounterOver && _encounterView is { Visible: true } view && Flat2(view.GlobalPosition - hero).Length() <= EncounterReach
            ? new Offer(encounter.Prompt, () => OpenEncounter(encounter), ContourKind.Use, view)
            : null;

    private void OpenEncounter(EncounterResource encounter)
    {
        StopWalking();
        if (_encounterView is { } view)
        {
            FaceScene(view);
        }

        // « Partir » reste toujours possible : la scène attend, tant que l'heure n'a pas tourné.
        _choiceMenu.Open(encounter.Title, encounter.Text, () => _encounterOver
            ? new List<MenuChoice>()
            : encounter.Choices.Select(c => new MenuChoice(c.Label, () => Answer(c), CanAnswer(c), c.Hint)).ToList());
    }

    private void FaceScene(Node3D view)
    {
        _heroView.FaceTowards(view.GlobalPosition);
        foreach (UnitView who in view.GetChildren().OfType<UnitView>())
        {
            who.FaceTowards(_heroView.GlobalPosition);
        }
    }

    private bool CanAnswer(EncounterChoiceResource choice)
        => (choice.Gives is not { } gift || _inventory.Count(gift.Id) > 0) && (choice.Copper >= 0 || _purse.Copper >= -choice.Copper) && (choice.Stamina >= 0 || _stamina.Current > -choice.Stamina);

    private string? Answer(EncounterChoiceResource choice)
    {
        if (_encounterOver || !CanAnswer(choice) || (choice.Copper < 0 && !_purse.TrySpend(-choice.Copper)))
        {
            return null;
        }

        _encounterOver = true;
        _quiet = 0;
        if (_encounter?.OnTrail == true)
        {
            CloseTrail();
        }
        else
        {
            _encounters = Encounters.Close(_encounters, Today);
        }

        var gains = new List<string>();
        if (choice.Gives is { } gift)
        {
            _inventory.TryRemove(gift.Id, 1);
        }

        if (choice.Gets is { } item)
        {
            _inventory.Add(item.Id, choice.GetsCount);
            gains.Add($"+{choice.GetsCount} {item.Name.ToLowerInvariant()}");
        }

        if (choice.Copper > 0)
        {
            _purse.Earn(choice.Copper);
            Game.Instance.Audio.Play(Sfx.Coins);
            gains.Add($"+{Coins.Text(choice.Copper)}");
        }

        if (choice.Stamina < 0)
        {
            _stamina.Spend(-choice.Stamina);
            gains.Add($"{choice.Stamina} endurance");
        }
        else if (choice.Stamina > 0)
        {
            _stamina.Recover(choice.Stamina);
            gains.Add($"+{choice.Stamina} endurance");
        }

        string rumor = choice.Rumor && Overhear() is { } heard ? $"\n{heard}" : string.Empty;
        RefreshExplorationHud();
        SaveNow();
        return $"{choice.Reply}{rumor}{(gains.Count > 0 ? $"\n({string.Join(", ", gains)})" : string.Empty)}";
    }

    /// <summary>Ce qu'un passant sait du pays : la même chose qu'à la taverne, sans la tournée.</summary>
    private string? Overhear()
    {
        List<Rumor> facts = Facts().ToList();
        if (!_rumors.HasMore(facts) || _rumors.Hear(facts, Today, Draw.For(Seed, "roadside", Today)) is not { } heard)
        {
            return null;
        }

        if (heard.Kind == RumorKind.Village && _settlements.FirstOrDefault(s => s.Data.Id == heard.Subject) is { } village)
        {
            Discover(village);
        }

        return heard.Text + (heard.Cell is null ? string.Empty : $" (Noté sur ta carte : {InputActions.KeyOf(InputActions.WorldMap)}.)");
    }
}
