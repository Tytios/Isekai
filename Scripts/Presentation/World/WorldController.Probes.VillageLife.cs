using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Sondes et captures du village qui change et de ses fêtes.</summary>
public partial class WorldController
{
    /// <summary>« --show=works_open », « works_building », « works_done » (une vue par chantier : …_dyke), « feast… » avec « --festival= ».</summary>
    private async Task ShowVillageLife(string scene)
    {
        string[] parts = scene.Split('_');
        if (parts[0] == "works" && parts.Length > 1 && _here is { } here)
        {
            int? start = parts[1] switch { "done" => Today - 20, "building" => Today, _ => null };
            here.Works = new VillageWorks(here.Data.Works.Select(w => w.ToPlan()), new VillageWorksSave { Works = here.Data.Works.ToDictionary(w => w.Id, _ => new WorkSave { StartedDay = start, Announced = true }) });
        }

        TickVillageLife();
        Villagers.ForEach(PutInPlace);
        Vector3 at = parts.Last() switch
        {
            "square" => new Vector3(-3.4f, 0f, -9.5f),
            "stall" => new Vector3(-12.6f, 0f, -3f),
            "dyke" => new Vector3(19.8f, 0f, 14f),
            "house" => new Vector3(-17f, 0f, 11.5f),
            "stage" => new Vector3(1.6f, 0f, -7.6f),
            "fair" => new Vector3(-7f, 0f, -9f),
            _ => new Vector3(-0.6f, 0f, -2.8f),
        };
        _heroCell = VillageCell;
        RefreshChunks();
        RefreshFog(force: true);
        EnterHamlet();
        _heroView.SnapTo(Hamlet!.ToGlobal(at));
        CameraRig.RestoreYaw(Hamlet.Rotation.Y + (parts.Last() is "dyke" or "house" or "stall" ? Mathf.Pi * 0.92f : 0f));
        CameraRig.SnapTo(Hamlet.ToGlobal(at));
        CameraRig.ZoomTo(parts[0] == "feast" && parts.Length == 1 ? 21f : 14f);
        await Frames(4);
        if (parts.Last() == "game" && FeastNow is { } feast)
        {
            PlayFair(feast, FairGame.ScoreToBeat(Seed, Today));
            _fairMenu!.Press();
        }
        else if (parts.Last() == "ledger")
        {
            OpenWork(WorkData("dyke"), $"« {WorkData("dyke").Pitch} »");
        }
    }

    /// <summary>Un village entier se bâtit : dons, quêtes, décors, nouvelle venue, service du jour, sauvegarde.</summary>
    private async Task ProbeVillageWorks()
    {
        LeaveRoom();
        StepOut();
        if (_settlements.FirstOrDefault(s => s.Data.Works.Count > 0) is not { } town)
        {
            Probe(false, "aucun village n'a de chantier");
            return;
        }

        StandOn(town.Cell);
        HamletView hamlet = town.Hamlet!;
        VillageWorks before = town.Works;
        int standing = town.Standing;
        Probe(town.Data.Villagers.Any(v => v.Id == town.Data.WorksKeeper), "personne ne tient les comptes des travaux");
        foreach (VillageWorkResource work in town.Data.Works)
        {
            Probe(work.Materials.Keys.Concat(work.DailyItems.Keys).All(_itemsById.ContainsKey), $"{work.Name} : objet inconnu");
            Probe(new[] { work.Pitch, work.Before, work.During, work.Thanks }.All(t => t.Length > 20) && work.OpenScene is not null && work.BuildingScene is not null && work.DoneScene is not null, $"{work.Name} : il manque un texte ou un décor");
        }

        foreach (WorkStage stage in new[] { WorkStage.Open, WorkStage.Building, WorkStage.Done })
        {
            int? start = stage switch { WorkStage.Open => null, WorkStage.Building => Today, _ => Today - 20 };
            town.Works = new VillageWorks(town.Data.Works.Select(w => w.ToPlan()), new VillageWorksSave { Works = town.Data.Works.ToDictionary(w => w.Id, _ => new WorkSave { StartedDay = start }) });
            StandAway(hamlet);
            TickVillageLife();
            await Frames(2);
            foreach (VillageWorkResource work in town.Data.Works)
            {
                Node3D? piece = hamlet.PieceAt(work.Id);
                Probe(piece is not null, $"{work.Name} : rien sur place ({stage})");
                ProbeMarkers(hamlet, piece, $"{work.Name} ({stage})");
            }

            ProbeWays(hamlet, $"travaux {stage}");
        }

        Probe(town.Villagers.Any(v => v.Data.Id == "aubree") && _chronicle.Deeds.Any(d => d.Kind == DeedKind.WorkDone), "le troisième étal est fini, et la fermière ne vient pas");
        VillageWorkResource dyke = town.Data.Works.First(w => w.Id == "dyke");
        int herbs = _inventory.Count("vital_herb");
        VisitWork("dyke");
        _choiceMenu.Close();
        VisitWork("dyke");
        _choiceMenu.Close();
        Probe(_inventory.Count("vital_herb") == herbs + dyke.DailyItems["vital_herb"], "le potager ne donne pas une fois par jour, et une seule");

        // Payer pour de vrai, du premier cuivre au début du chantier.
        town.Works = new VillageWorks(town.Data.Works.Select(w => w.ToPlan()));
        _purse.Earn(dyke.Copper);
        foreach ((string item, int count) in dyke.Materials)
        {
            _inventory.Add(item, count);
        }

        int copper = _purse.Copper;
        GiveCopper(dyke, dyke.Copper);
        foreach ((string item, int count) in dyke.Materials)
        {
            GiveMaterial(dyke, item, count);
        }

        Probe(_purse.Copper == copper - dyke.Copper && town.Works.StageOf("dyke", Today) == WorkStage.Building, "la digue payée, le chantier ne commence pas");
        Probe(CaptureVillages()[town.Data.Id].Works!.Works["dyke"].StartedDay == Today, "la sauvegarde oublie le chantier");
        Probe(HelpTheVillage(town.Data.Quests[0].Id) is not null, "une quête rendue n'aide personne");
        Log.Info(LogCategory, $"Village : {town.Data.Works.Count} chantiers, vus à chaque étape.");
        (town.Works, town.Standing) = (before, standing);
        StandAway(hamlet);
        foreach (Villager newcomer in town.Villagers.Where(v => v.Data.NeedsWork.Length > 0).ToList())
        {
            town.Villagers.Remove(newcomer);
            newcomer.View.QueueFree();
        }

        TickVillageLife();
    }

    /// <summary>Loin du hameau : les décors peuvent changer.</summary>
    private void StandAway(HamletView hamlet) => _heroView.SnapTo(hamlet.ToGlobal(new Vector3(0f, 0f, 60f)));

    /// <summary>On atteint tout ce qu'un décor propose.</summary>
    private void ProbeMarkers(HamletView hamlet, Node3D? piece, string when)
    {
        foreach (Node3D marker in piece?.GetNodeOrNull("Interactions")?.GetChildren().OfType<Node3D>() ?? Enumerable.Empty<Node3D>())
        {
            Probe(hamlet.CanReach(hamlet.PlacePosition("gate", 0), marker.GlobalPosition) && hamlet.IsClear(marker.GlobalPosition), $"{when} : on n'atteint pas {marker.Name}");
        }
    }

    /// <summary>Tous les lieux et toutes les portes du village restent accessibles.</summary>
    private void ProbeWays(HamletView hamlet, string when)
    {
        Vector3 gate = hamlet.PlacePosition("gate", 0);
        foreach (Node3D place in hamlet.GetNode("Places").GetChildren().Concat(hamlet.GetNode("Interactions").GetChildren()).OfType<Node3D>())
        {
            Probe(hamlet.CanReach(gate, place.GlobalPosition), $"{when} : {place.Name} n'est plus accessible");
        }
    }

    /// <summary>Chaque fête : décor, gens, plats, marchandises, jeu et prix.</summary>
    private async Task ProbeFestivals()
    {
        LeaveRoom();
        StepOut();
        if (_settlements.FirstOrDefault(s => s.Data.Festivals.Count > 0) is not { } town)
        {
            Probe(false, "aucun village n'a de fête");
            return;
        }

        StandOn(town.Cell);
        HamletView hamlet = town.Hamlet!;
        _ = FeastToday;
        Season? asked = _feastOverride;
        double? hour = _hourOverride;
        FestivalSave page = town.Festival;
        Probe(Enum.GetValues<Season>().All(s => town.Data.Festivals.Count(f => f.Season == s) == 1), "il n'y a pas une fête par saison");
        foreach (FestivalResource feast in town.Data.Festivals)
        {
            _feastOverride = feast.Season;
            _hourOverride = 18.5;
            town.Festival = new FestivalSave();
            StandAway(hamlet);
            TickVillageLife();
            await Frames(2);
            town.Villagers.ForEach(PutInPlace);
            Node3D? piece = hamlet.PieceAt(FeastPiece);
            Probe(piece is not null && FeastNow == feast, $"{feast.Name} : pas de décor");
            Probe(town.Villagers.Any(v => v.Data.Id == feast.Merchant!.Id) && town.Villagers.Any(v => v.Data.Id == feast.Musician!.Id), $"{feast.Name} : ni marchande, ni musique");
            List<Vector3> spots = town.Villagers.Where(v => v.Current?.Place == FestivalClock.Place).Select(v => v.View.GlobalPosition).ToList();
            spots.AddRange(_feastCrowd.Select(c => c.GlobalPosition));
            Probe(spots.Count >= 9, $"{feast.Name} : {spots.Count} personnes seulement sur la place");
            Probe(spots.All(s => spots.Count(o => Flat2(o - s).Length() < 0.4f) == 1), $"{feast.Name} : deux personnes au même endroit");
            Probe(spots.All(s => hamlet.IsClear(s)), $"{feast.Name} : quelqu'un se tient dans une table");
            ProbeWays(hamlet, feast.Name);
            ProbeMarkers(hamlet, piece, feast.Name);
            Probe(feast.Goods.Keys.Append(feast.Prize).All(_itemsById.ContainsKey) && feast.Dishes.Count > 0 && feast.Dishes.All(d => d.Fatigue < 1f || d.ToMeal().Stats != default), $"{feast.Name} : objet inconnu ou plat sans effet");
            Probe(feast.Coming.Length > 1 && feast.Hello.Length > 2 && feast.Tunes.Count > 0, $"{feast.Name} : trop peu à dire ou à jouer");

            _purse.Earn(5000);
            string good = feast.Goods.Keys.First();
            int owned = _inventory.Count(good);
            BuyAtFeast(good, 1);
            Probe(_inventory.Count(good) == owned + 1 && FeastPage.Bought[good] == 1, $"{feast.Name} : l'achat ne se fait pas");
            Probe(Eat(feast.Dishes[0], feast.Dishes[0].Price).Length > 0 && ActiveMeal?.Id == feast.Dishes[0].Id, $"{feast.Name} : le plat ne tient pas au corps");

            // Une partie parfaite : on vise juste cinq fois, et le prix est à nous.
            int prizes = _inventory.Count(feast.Prize);
            PlayFair(feast, FairGame.ScoreToBeat(Seed, Today));
            Probe(_fairMenu is { IsOpen: true, Game: not null } && MenuOpen, $"{feast.Name} : le jeu ne s'ouvre pas");
            while (_fairMenu is { Game: { IsOver: false } game })
            {
                _fairMenu.Seek(Enumerable.Range(0, 900).Select(i => i / 100.0).MinBy(t => game.Aim(t).Length()));
                _fairMenu.Press();
            }

            Probe(_inventory.Count(feast.Prize) == prizes + 1 && FeastPage is { Won: true, Best: > 40, Tries: 1 }, $"{feast.Name} : le jeu gagné ne donne pas le prix");
            _fairMenu?.Press();
            Probe(!MenuOpen, $"{feast.Name} : le jeu ne se referme pas");
        }

        Log.Info(LogCategory, $"Fêtes : {town.Data.Festivals.Count}, décors, gens et jeux contrôlés.");
        (_feastOverride, _hourOverride, town.Festival) = (asked, hour, page);
        _meal = null;
        ApplyTraining();
        StandAway(hamlet);
        HideVillagers();
        TickVillageLife();
        Probe(FeastToday is not null || (hamlet.PieceAt(FeastPiece) is null && town.Villagers.All(v => v.Data.Id != "feast_merchant")), "la fête est finie, mais le décor ou la marchande reste");
        town.Villagers.ForEach(PutInPlace);
        RefreshVillagersVisibility();
        StandOn(town.Cell);
    }
}
