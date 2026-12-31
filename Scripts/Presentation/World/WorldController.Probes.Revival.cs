using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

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

        await ProbeCoach();
        ProbeVillageTrade();
        StandOn(_settlements[0].Cell);
    }

    /// <summary>La carriole : d'un village à l'autre, partout où l'on est déjà allé.</summary>
    private async Task ProbeCoach()
    {
        double? hour = _hourOverride;
        (List<VillageWorks> works, List<bool> visited) = (_settlements.Select(s => s.Works).ToList(), _settlements.Select(s => s.Visited).ToList());
        Probe(!CoachRuns, "la carriole roule avant qu'un village soit relevé");
        foreach (Settlement town in _settlements)
        {
            town.Visited = true;
            if (town.Data.IsFallen)
            {
                town.Works = Raised(town, town.Data.Works.Select(w => w.Id));
            }
        }

        _hourOverride = 11;
        _purse.Earn(5000);
        StandOn(_settlements[0].Cell);
        _rebuilding = true;
        TickVillageLife();
        _rebuilding = false;
        Probe(CoachStops().Count() == _settlements.Count - 1, $"depuis {_here!.Data.Name}, la carriole ne va que dans {CoachStops().Count()} villages");
        foreach (Settlement town in _settlements.Skip(1).Append(_settlements[0]).ToList())
        {
            HamletView hamlet = town.Hamlet!;
            CoachTrip trip = CoachStops().First(s => s.Town == town).Trip;
            Probe(trip.Price is > 4 and < 60 && trip.Hours is >= 0.5 and < 14, $"carriole vers {town.Data.Name} : {trip.Price} pièces, {trip.Hours} h");
            int purse = _purse.Copper;
            _rebuilding = true;
            OpenCoach();
            Probe(_choiceMenu.IsOpen, "la cochère ne répond pas");
            await RideCoach(town, trip);
            _rebuilding = false;
            Probe(_here == town && InHamlet && _purse.Copper == purse - trip.Price, $"la carriole n'arrive pas à {town.Data.Name}");
            Node3D? piece = hamlet.PieceAt(CoachPiece);
            Probe(piece is not null && _coachDriver is { Visible: true } && _coachHorse is not null, $"{town.Data.Name} : l'arrêt est vide");
            ProbeMarkers(hamlet, piece, $"{town.Data.Name}, carriole");
            // Le cheval est entre les brancards : c'est lui que la carriole « touche », et rien d'autre.
            Probe(hamlet.IsClear(_coachDriver!.GlobalPosition, 0.1f) && hamlet.Navigator.Obstacles.Count(o => o.Distance(hamlet.GroundOf(_coachHorse!)) < 0.3f) <= 1, $"{town.Data.Name} : la cochère ou le cheval est dans un mur");
            ProbeWays(hamlet, $"{town.Data.Name}, carriole");
        }

        LeaveRoom();
        StepOut();
        _hourOverride = hour;
        for (int i = 0; i < _settlements.Count; i++)
        {
            (_settlements[i].Works, _settlements[i].Visited) = (works[i], visited[i]);
        }
    }

    /// <summary>Les chemins de terre se suivent d'un village à l'autre, et ce que font les villages relevés arrive ailleurs.</summary>
    private void ProbeVillageTrade()
    {
        for (int a = 0; a < _settlements.Count; a++)
        {
            for (int b = a + 1; b < _settlements.Count; b++)
            {
                List<Vector3> road = RoadBetween(a, b);
                float jump = road.Zip(road.Skip(1), (p, q) => p.DistanceTo(q)).Max();
                Probe(jump < 9f && road.Count > 20, $"route {_settlements[a].Data.Name}–{_settlements[b].Data.Name} : un trou de {jump:0} m près de {road.Zip(road.Skip(1)).MaxBy(p => p.First.DistanceTo(p.Second))}, villages {Grid.CellToWorld(_settlements[a].Cell)} et {Grid.CellToWorld(_settlements[b].Cell)}");
            }
        }

        if (_living is null)
        {
            return;
        }

        List<Township> towns = _settlements.Select(ToTownship).Select(t => new Township(t.Plan, new Market(null, _settlements.First(s => s.Data.Id == t.Plan.Id).Data.LocalPrices.ToDictionary(p => p.Key, p => (double)p.Value), t.Market.Normal))).ToList();
        var world = new LivingWorld(Seed, Catalog.Living!.ToRules(), new Veterans(), towns, _itemsById.Values.Where(i => i.Price > 0).Select(i => ToGood(i, Catalog.Living!)), Catalog.Living!.Peddlers.Select(p => p.ToPeddler()).ToList())
        {
            RoadLength = (from, to) => LengthOf(RoadBetween(from, to)),
            AreNeighbours = AreNeighbours,
        };
        var seen = new HashSet<string>();
        for (int quarter = 0; quarter < 200; quarter++)
        {
            world.Advance(quarter * LivingWorld.StepSeconds);
            seen.UnionWith(world.Journeys.Where(j => j.To == 0).SelectMany(j => j.Cargo.Keys));
        }

        foreach (string made in new[] { "vanilla_pod", "letchi" })
        {
            Probe(seen.Contains(made) || towns[0].Market.Exact(made) > 0.9, $"en cinquante jours, aucun marchand n'apporte à La Croisée : {made}");
        }

        foreach (Township town in towns)
        {
            List<string> wild = town.Market.Normal.Keys.Where(k => town.Market.Factor(k) is > 3 or < 0.2).ToList();
            Probe(wild.Count == 0, $"{town.Plan.Name} : prix emballés ({string.Join(", ", wild)})");
        }

        Log.Info(LogCategory, $"Commerce, cinquante jours : La Croisée a reçu {string.Join(", ", seen.Order())}.");
    }

    /// <summary>Les gens revenus se souviennent, et leurs services vont jusqu'au bout.</summary>
    private void ProbeFolkBack(Settlement town)
    {
        foreach (Villager villager in town.Villagers.Where(v => v.Data.Memories.Count > 0))
        {
            Probe(MemoriesOf(villager).Any(), $"{villager.Data.Name} ne se souvient de rien");
            Probe(villager.Data.Memories.All(m => town.Data.Works.Any(w => w.Id == m.AfterWork)), $"{villager.Data.Name} : souvenir d'un lieu inconnu");
        }

        Probe(town.Villagers.Count(v => v.Data.Memories.Count > 0) >= 7, $"{town.Data.Name} : trop peu de gens se souviennent");
        foreach (FavourResource favour in town.Data.Favours)
        {
            Villager who = town.Villagers.First(v => v.Data.Id == favour.Who);
            town.Favours = new Favours(town.Data.Favours.Select(f => f.ToPlan()), town.Favours.Capture());
            foreach (FavourStepResource step in favour.Steps)
            {
                Probe(step.Materials.Keys.Concat(step.Gifts.Keys).All(_itemsById.ContainsKey), $"{favour.Title} : objet inconnu");
                Probe(FavourChoices(who).Count() == 1, $"{favour.Title} : rien à demander");
                FavourChoices(who).Single().Action();
                Probe(FavourEntries().Any(e => e.Id == favour.Id), $"{favour.Title} : absent du carnet");
                if (step.Prey is { } prey)
                {
                    Probe(FavourHunts().Any(h => h.Name == favour.Title), $"{favour.Title} : aucun repaire de {prey.Name} aux environs");
                    Probe(AdvanceFavours(Enumerable.Repeat(prey.Id, step.Kills)).Any(), $"{favour.Title} : la chasse ne compte pas");
                }

                foreach ((string item, int count) in step.Materials)
                {
                    _inventory.Add(item, count);
                }

                Probe(FavourChoices(who).Single().Action()?.Contains(step.Thanks) == true, $"{favour.Title} : le service rendu ne compte pas");
                Probe(!FavourChoices(who).Any(), $"{favour.Title} : la suite n'attend pas demain");
                town.Favours = new Favours(town.Data.Favours.Select(f => f.ToPlan()), town.Favours.Capture().ToDictionary(f => f.Key, f => f.Value with { From = 0 }));
            }

            Probe(town.Favours.IsOver(favour.Id) && CaptureVillages()[town.Data.Id].Favours![favour.Id].Step == favour.Steps.Count, $"{favour.Title} : n'en finit pas");
        }

        Probe(!town.Data.Favours.Any(f => f.GivesBed) || InnPrice == 0, $"{town.Data.Name} : la chambre offerte se paie encore");
        town.Favours = new Favours(town.Data.Favours.Select(f => f.ToPlan()));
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
        var before = new VillageWorks(town.Works.Plans, town.Works.Capture());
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
                Probe(town.Works.KillsLeft(work.Id) == 0 || CompassMarks().Any(m => m.Name == work.Name), $"{work.Name} : la boussole ne montre pas la chasse");
                int lines = AdvanceRuins(Enumerable.Repeat(prey.Id, work.Kills)).Count();
                Probe(lines <= RuinRequests().Count() && town.Works.KillsLeft(work.Id) == 0, $"{work.Name} : la chasse ne compte pas");
            }

            foreach ((string item, int count) in work.Materials)
            {
                _inventory.Add(item, count);
            }

            int xp = _progress.Xp;
            Probe(DepositChoices(new[] { work }).Count() == (work.Materials.Count > 0 ? 1 : 0), $"{work.Name} : on ne peut pas y déposer ce qu'on a");
            Deposit(new[] { work });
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
        ProbeFolkBack(town);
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
