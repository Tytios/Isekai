using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>Sondes et captures des villages qu'on relève.</summary>
public partial class WorldController
{
    /// <summary>« --show=ruins_3 --town=essarts » : trois lieux relevés ; « ruins_3_well » : devant le puits.</summary>
    private async Task ShowRuins(string[] parts)
    {
        Settlement town = _here!;
        int done = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        string? focus = parts.Length > 2 && parts[2] is not ("menu" or "notice" or "square") ? $"{town.Data.Id}_{parts[2]}" : null;
        // Le lieu qu'on regarde est du bon côté : relevé si l'on demande au moins un lieu, en ruine sinon.
        IEnumerable<VillageWorkResource> order = town.Data.Works.OrderBy(w => w.Id == focus ? 0 : 1);
        town.Works = Raised(town, order.Take(done).Select(w => w.Id));
        _rebuilding = true;
        TickVillageLife();
        _rebuilding = false;
        RaiseGuild(town);
        ServeRooms();
        Villagers.ForEach(PutInPlace);
        HamletView hamlet = town.Hamlet!;
        Node3D? front = focus is null ? null : hamlet.PieceAt(focus)?.GetNodeOrNull("Interactions")?.GetChild(0) as Node3D;
        Vector3 at = front?.Position ?? (parts.Length > 2 ? new Vector3(-1f, 0f, 6f) : new Vector3(0f, 0f, 17f));
        _heroCell = VillageCell;
        RefreshChunks();
        RefreshFog(force: true);
        EnterHamlet();
        _heroView.SnapTo(hamlet.ToGlobal(at));
        float yaw = hamlet.Rotation.Y;
        if (focus is not null && hamlet.PieceAt(focus)!.GetNodeOrNull<Node3D>("M0") is { } model)
        {
            Vector3 to = model.GlobalPosition - hamlet.ToGlobal(at);
            yaw = Mathf.Atan2(-to.X, -to.Z) - 0.5f;
        }

        CameraRig.RestoreYaw(yaw);
        CameraRig.SnapTo(hamlet.ToGlobal(at));
        CameraRig.ZoomTo(focus is null ? 24f : 13f);
        await Frames(4);
        RefreshVillagersVisibility();
        if (parts.Last() == "notice")
        {
            OpenNotice();
        }
        else if (parts.Last() == "menu")
        {
            ReadRequest(town.Data.Works.First(w => town.Works.StageOf(w.Id, Today) == WorkStage.Open));
        }
    }

    private VillageWorks Raised(Settlement town, IEnumerable<string> done)
        => new(town.Data.Works.Select(w => w.ToPlan()), new VillageWorksSave { Works = done.ToDictionary(id => id, _ => new WorkSave { StartedDay = Today - 1, Announced = true, Noted = true }) });

    /// <summary>Chaque village mort se relève pour de vrai, lieu après lieu, par ses quêtes seulement.</summary>
    private async Task ProbeRevival()
    {
        LeaveRoom();
        StepOut();
        List<Settlement> fallen = _settlements.Where(s => s.Data.IsFallen).ToList();
        Probe(fallen.Count >= 3, "il manque des villages à relever");
        foreach (Settlement town in fallen)
        {
            ProbeRuinData(town);
            await ProbeRaising(town);
        }

        StandOn(_settlements[0].Cell);
    }

    private void ProbeRuinData(Settlement town)
    {
        VillageResource data = town.Data;
        Probe(data.Hearsay.Contains("{lieu}") && data.WorksHello.Length > 20 && data.Hearsay.Length > 60, $"{data.Name} : on n'en parle nulle part");
        Probe(data.LifeScenes.Count == 5 && data.Folk.Count >= FolkByLife[^1], $"{data.Name} : il manque une étape de sa vie");
        Probe(data.Works.Count(w => w.OpensGuild) == 1 && data.Works.Last().OpensGuild && data.Works.Last().NeedsDone == data.Works.Count - 1, $"{data.Name} : la guilde ne vient pas en dernier");
        Probe(data.Works.Any(w => w.Prey is not null) && data.Works.Any(w => w.Prey is null), $"{data.Name} : il faut des chasses et des matériaux");
        Probe(_settlements.Where(s => s != town).All(s => s.Cell.DistanceTo(town.Cell) > 14), $"{data.Name} est trop près d'un autre village");
        Probe(CellsOf(town).Count() == HexCoord.Range(town.Cell, data.SafeRadius).Count(), $"{data.Name} est au bord de l'eau");
        foreach (VillageWorkResource work in data.Works)
        {
            Probe(work.Materials.Keys.Concat(work.DailyItems.Keys).Concat(work.Gifts.Keys).All(_itemsById.ContainsKey), $"{work.Name} : objet inconnu");
            Probe(new[] { work.Pitch, work.Before, work.During, work.Thanks }.All(t => t.Length > 20) && work.Author.Length > 0 && work.RewardXp > 0 && work.OpenScene is not null && work.DoneScene is not null, $"{work.Name} : il manque un texte ou un décor");
            Probe((work.Prey is null) == (work.Kills == 0), $"{work.Name} : chasse sans proie, ou proie sans nombre");
            if (work.Prey is { } prey)
            {
                Probe(_preyLairs.TryGetValue((data.Id, prey.Id), out HexCoord lair) && lair.DistanceTo(town.Cell) is >= 5 and <= 9 && IsLand(lair), $"{work.Name} : aucun repaire de {prey.Name} aux environs");
            }
        }
    }

    private async Task ProbeRaising(Settlement town)
    {
        string name = town.Data.Name;
        VillageWorks before = town.Works;
        StandOn(town.Cell);
        Probe(_here == town && town.Hall is null && town.Tavern is null, $"{name} : le village mort a déjà une salle");
        HamletView hamlet = town.Hamlet!;
        Vector3 gate = hamlet.ToGlobal(new Vector3(0f, 0f, hamlet.Plan.Edge - 0.5f));
        _heroView.SnapTo(gate);
        EnterHamlet();
        Probe(IsHushed && LookOfVillage(town) == "fallen" && town.Villagers.Count == 2, $"{name} : le village mort est déjà vivant");
        OpenNotice();
        Probe(_choiceMenu.IsOpen, $"{name} : la porte aux papiers ne se lit pas");
        _choiceMenu.Close();
        var seen = new HashSet<VillageLife> { LifeOf(town) };
        while (town.Data.Works.FirstOrDefault(w => town.Works.StageOf(w.Id, Today) == WorkStage.Open) is { } work)
        {
            ProbeMarkers(hamlet, hamlet.PieceAt(work.Id), $"{work.Name} (ruine)");
            VisitWork(work.Id);
            _choiceMenu.Close();
            Probe(town.Works.IsNoted(work.Id) && RuinRequests().Any(r => r.Work == work), $"{work.Name} : lue, la demande n'est pas au carnet");
            if (work.Prey is { } prey)
            {
                Probe(CompassMarks().Any(m => m.Name == work.Name), $"{work.Name} : la boussole ne montre pas la chasse");
                Probe(AdvanceRuins(Enumerable.Repeat(prey.Id, work.Kills)).Any() && town.Works.KillsLeft(work.Id) == 0, $"{work.Name} : la chasse ne compte pas");
            }

            foreach ((string item, int count) in work.Materials)
            {
                _inventory.Add(item, count);
            }

            int xp = _progress.Xp;
            Deposit(work);
            if (town.Works.StageOf(work.Id, Today) != WorkStage.Done)
            {
                PutToWork(work);
            }

            await Until(() => !_changingRoom && _choiceMenu.IsOpen, $"{work.Name} : le lieu ne se relève pas", 12);
            _choiceMenu.Close();
            seen.Add(LifeOf(town));
            Probe(town.Works.StageOf(work.Id, Today) == WorkStage.Done && _progress.Xp > xp, $"{work.Name} : relevé, mais rien n'en sort");
            Probe(town.Data.Villagers.Where(v => v.NeedsWork == work.Id).All(v => town.Villagers.Any(t => t.Data.Id == v.Id)), $"{work.Name} : personne ne revient");
            Probe(hamlet.CanReach(gate, _heroView.GlobalPosition) && hamlet.IsClear(_heroView.GlobalPosition, 0.3f), $"{work.Name} : le héros est coincé devant");
            ProbeMarkers(hamlet, hamlet.PieceAt(work.Id), $"{work.Name} (relevé)");
            if (work.DailyItems.Count + work.DailyStamina > 0)
            {
                VisitWork(work.Id);
                _choiceMenu.Close();
            }
        }

        Probe(seen.Count == 5 && LifeOf(town) == VillageLife.Town && _folk.Count == FolkByLife[^1], $"{name} : le village ne passe pas par ses cinq étapes ({string.Join(", ", seen)})");
        Probe(town.Hall is not null && !IsHushed && LookOfVillage(town) != "fallen", $"{name} : relevé, il n'a pas sa guilde");
        foreach (string place in town.Data.Villagers.SelectMany(v => v.Schedule).Select(e => e.Place).Where(p => RoomOf(p) is null).Concat(Enumerable.Range(1, _folk.Count).Select(i => $"folk_{i}")).Append("hall_door").Distinct().Where(p => !Routine.IsHome(p)))
        {
            Vector3 goal = hamlet.PlacePosition(place, 0);
            Probe(hamlet.CanReach(gate, goal), $"{name} : lieu inaccessible, {place}");
            Probe(hamlet.IsClear(goal, 0.25f), $"{name} : lieu dans un mur, {place}");
        }

        ProbeWays(hamlet, $"{name} relevé");
        if (town.Hall is { } hall)
        {
            ArriveIn(hall);
            await Frames(4);
            OpenBoard();
            Probe(InGuild && hall.Board.Papers.Count > 0, $"{name} : le tableau de la nouvelle guilde est vide");
            hall.Board.Close();
            LeaveRoom();
            StepOut();
        }

        Probe(CaptureVillages()[town.Data.Id].Works!.Works.Values.Count(w => w.StartedDay is not null) == town.Data.Works.Count, $"{name} : la sauvegarde oublie ce qui est relevé");
        Log.Info(LogCategory, $"{name} : relevé de bout en bout, {town.Villagers.Count} habitants.");
        town.Works = before;
    }
}
