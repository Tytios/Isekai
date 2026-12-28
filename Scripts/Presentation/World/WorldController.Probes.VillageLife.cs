using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Hex;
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
        // « --town=combegrise » : ailleurs qu'à la Croisée.
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--town=", StringComparison.Ordinal)) is { } asked && _settlements.FirstOrDefault(s => s.Data.Id == asked["--town=".Length..]) is { } town)
        {
            LeaveRoom();
            StepOut();
            StandOn(town.Cell);
        }

        if (parts[0] is "coach" or "feast")
        {
            // Tout est relevé : la carriole passe, et chaque village a sa fête.
            _settlements.Where(s => s.Data.IsFallen).ToList().ForEach(s => s.Works = Raised(s, s.Data.Works.Select(w => w.Id)));
            _rebuilding = true;
            TickVillageLife();
            _rebuilding = false;
            if (parts[0] == "coach")
            {
                _settlements.ForEach(s => s.Visited = true);
                StepOffAt(_here!);
                if (parts.Last() == "menu")
                {
                    OpenCoach();
                }

                return;
            }
        }

        if (parts[0] == "ruins")
        {
            await ShowRuins(parts);
            return;
        }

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
            _ => Hamlet!.PieceAt(parts.Last())?.GetNodeOrNull("Interactions")?.GetChild(0) is Node3D seen ? seen.Position : new Vector3(-0.6f, 0f, -2.8f),
        };
        _heroCell = VillageCell;
        RefreshChunks();
        RefreshFog(force: true);
        EnterHamlet();
        _heroView.SnapTo(Hamlet!.ToGlobal(at));
        CameraRig.RestoreYaw(Hamlet.Rotation.Y + (parts.Last() is "dyke" or "house" or "stall" ? Mathf.Pi * 0.92f : 0f));
        if (_here!.Data.Works.Any(w => w.Id == parts.Last()) && Hamlet.PieceAt(parts.Last()) is { } piece && piece.GetChild(0) is Node3D built && parts.Last() is not ("square" or "stall" or "dyke" or "house"))
        {
            // On regarde le chantier en face, un peu de biais.
            Vector3 to = Hamlet.ToGlobal(built.Position) - Hamlet.ToGlobal(at);
            CameraRig.RestoreYaw(Mathf.Atan2(-to.X, -to.Z) - 0.5f);
        }

        CameraRig.SnapTo(Hamlet.ToGlobal(at));
        CameraRig.ZoomTo(parts[0] == "feast" && parts.Length == 1 ? 21f : _here!.Data.Id == "combegrise" && parts[0] == "works" ? 8f : 14f);
        await Frames(4);
        if (parts.Last() == "game" && FeastNow is { } feast)
        {
            PlayFair(feast, FairGame.ScoreToBeat(Seed, Today));
            _fairMenu!.Press();
        }
        else if (parts.Last() == "ledger")
        {
            OpenWork(Village!.Works[2], $"« {Village.Works[2].Pitch} »");
        }
    }

    /// <summary>Un village entier se bâtit : dons, quêtes, décors, nouvelle venue, service du jour, sauvegarde.</summary>
    private async Task ProbeVillageWorks()
    {
        LeaveRoom();
        StepOut();
        Probe(_settlements.Count(s => s.Data.Works.Count > 0 && !s.Data.IsFallen) >= 2, "un seul village a des chantiers");
        foreach (Settlement town in _settlements.Where(s => s.Data.Works.Count > 0 && !s.Data.IsFallen))
        {
            await ProbeWorksOf(town);
        }
    }

    private async Task ProbeWorksOf(Settlement town)
    {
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

        Probe(town.Data.WorksHello.Length > 20, $"{town.Data.Name} : rien à dire en ouvrant les comptes");
        Probe(town.Data.Villagers.All(v => town.Villagers.Any(t => t.Data.Id == v.Id)) && _chronicle.Deeds.Any(d => d.Kind == DeedKind.WorkDone), $"{town.Data.Name} : tout est bâti, et quelqu'un ne vient pas s'installer");
        VillageWorkResource giving = town.Data.Works.First(w => w.DailyItems.Count > 0);
        (string gift, int each) = giving.DailyItems.First();
        int had = _inventory.Count(gift);
        VisitWork(giving.Id);
        _choiceMenu.Close();
        VisitWork(giving.Id);
        _choiceMenu.Close();
        Probe(_inventory.Count(gift) == had + each, $"{giving.Name} : ne donne pas une fois par jour, et une seule");

        // Payer pour de vrai, du premier cuivre au début du chantier.
        town.Works = new VillageWorks(town.Data.Works.Select(w => w.ToPlan()));
        _purse.Earn(giving.Copper);
        foreach ((string item, int count) in giving.Materials)
        {
            _inventory.Add(item, count);
        }

        int copper = _purse.Copper;
        GiveCopper(giving, giving.Copper);
        foreach ((string item, int count) in giving.Materials)
        {
            GiveMaterial(giving, item, count);
        }

        Probe(_purse.Copper == copper - giving.Copper && town.Works.StageOf(giving.Id, Today) == WorkStage.Building, $"{giving.Name} : payé, le chantier ne commence pas");
        Probe(CaptureVillages()[town.Data.Id].Works!.Works[giving.Id].StartedDay == Today, "la sauvegarde oublie le chantier");
        Probe(HelpTheVillage(town.Data.Quests[0].Id) is not null, "une quête rendue n'aide personne");
        Log.Info(LogCategory, $"{town.Data.Name} : {town.Data.Works.Count} chantiers, vus à chaque étape.");
        (town.Works, town.Standing) = (before, standing);
        StandAway(hamlet);
        foreach (Villager newcomer in town.Villagers.Where(v => v.Data.NeedsWork.Length > 0).ToList())
        {
            town.Villagers.Remove(newcomer);
            newcomer.View.QueueFree();
        }

        TickVillageLife();
    }

    /// <summary>Amène le héros au bon coin le plus proche de la maison.</summary>
    private FishingSpot? StandByFish()
    {
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 40).OrderBy(c => c.DistanceTo(HexCoord.Zero)))
        {
            if (Simulation.World.Fishing.BankOf(cell, _world.CellAt, Seed) is not { } bank || InVillage(cell) || InCampZone(bank))
            {
                continue;
            }

            StandOn(bank);
            _gathered.Remove(cell);
            RefreshFog(force: true);
            RefreshFishSpots();
            if (_fishSpots.GetValueOrDefault(cell) is not { } spot)
            {
                continue;
            }

            // Au bord : le dernier endroit sec en marchant vers le coin.
            Vector3 dry = Grid.CellToWorld(bank);
            for (float t = 0f; t < 1f; t += 0.03f)
            {
                Vector3 at = Grid.CellToWorld(bank).Lerp(spot.GlobalPosition, t);
                if (!Grid.FootingAt(at, 0.4f, 0f).IsDry)
                {
                    break;
                }

                dry = at;
            }

            _heroView.SnapTo(Grid.OnGround(dry));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            if (Flat2(dry - spot.GlobalPosition).Length() < CastReach)
            {
                return spot;
            }
        }

        return null;
    }

    /// <summary>De quoi pêcher, dans le sac.</summary>
    private void PackTackle()
    {
        _inventory.Add("rod_bamboo", 1);
        _inventory.Add("earthworm", 5);
    }

    /// <summary>Un pêcheur correct : ni parfait, ni maladroit.</summary>
    private static bool PullsWell(Simulation.World.FishingLine line)
        => line.Stage == Simulation.World.FishingStage.Fight && line.Elapsed >= line.Stroke.Lead + (line.Stroke.Window * 0.3);

    private void ShowFishing(string stage)
    {
        if (StandByFish() is not { } spot)
        {
            return;
        }

        Vector3 to = spot.GlobalPosition - _heroView.GlobalPosition;
        CameraRig.RestoreYaw(Mathf.Atan2(-to.X, -to.Z) + 0.7f);
        CameraRig.ZoomTo(9f);
        // Le temps s'arrête à l'instant qu'on veut photographier.
        PackTackle();
        _angler = line => (stage == "fight" && line.Stage == Simulation.World.FishingStage.Bite) || PullsWell(line);
        FishOffer(_heroView.GlobalPosition)?.Open();
    }

    /// <summary>Une prise de bout en bout, une ligne abandonnée, et le carnet dans la sauvegarde.</summary>
    private async Task ProbeFishing()
    {
        LeaveRoom();
        StepOut();
        foreach (FishResource fish in Catalog.Fish)
        {
            Probe(fish.Item is not null && fish.FirstWords.Length > 0 && fish.MaxSize > fish.MinSize, "un poisson est incomplet");
        }

        foreach (Season season in Enum.GetValues<Season>())
        {
            Probe(Enumerable.Range(0, 24).All(h => FishKinds().Any(k => !k.IsRare && k.LivesAt(5) && k.Bites(season, h, false))), $"rien ne mord à une heure du jour ou de la nuit en {season}");
        }

        if (StandByFish() is not { } spot)
        {
            Probe(false, "aucun coin de pêche près de la maison");
            return;
        }

        Probe(FishOffer(_heroView.GlobalPosition) is not null, "on ne propose pas de pêcher");
        int bag = Catalog.Fish.Sum(f => _inventory.Count(f.Item.Id)), casts = _fishLog.Casts;
        double hour = WorldHour;
        foreach (string id in Catalog.Items.Where(i => i.RodReach > 0f || i.IsBait).Select(i => i.Id))
        {
            _inventory.TryRemove(id, _inventory.Count(id));
        }

        FishOffer(_heroView.GlobalPosition)?.Open();
        Probe(!IsFishing, "on pêche sans canne");
        _inventory.Add("rod_bamboo", 1);
        FishOffer(_heroView.GlobalPosition)?.Open();
        Probe(!IsFishing, "on pêche sans appât");
        PackTackle();
        int worms = _inventory.Count("earthworm");
        _angler = line => line.Stage == Simulation.World.FishingStage.Bite || PullsWell(line);
        // Seule la pêche nous intéresse : pas de loup dans le dos.
        double engageAt = _engageAllowedAt;
        _engageAllowedAt = double.MaxValue;
        FishOffer(_heroView.GlobalPosition)?.Open();
        if (IsFishing)
        {
            Probe(_gathering, "on peut marcher la canne à la main");
            await Until(() => !IsFishing, "la partie de pêche ne finit pas", 40);
            _engageAllowedAt = engageAt;
            Probe(Catalog.Fish.Sum(f => _inventory.Count(f.Item.Id)) == bag + 1, $"le poisson n'est pas dans le sac ({hour:0} h)");
            Probe(_inventory.Count("earthworm") == worms - 1, "le lancer ne prend pas un ver");
            Probe(_upkeep.Wear.GetValueOrDefault("rod_bamboo") > 0, "la canne ne s'use pas");
            Probe(CaptureSave().Hero.Fishing is { } saved && saved.Casts == casts + 1 && saved.Best.Count > 0, "la sauvegarde oublie le carnet de pêche");
            FishOffer(_heroView.GlobalPosition)?.Open();
            StopFishing();
            Probe(!_gathering && !spot.Calm && _heroView.Posture is null, "ranger la canne laisse le héros sur place");
        }

        _angler = null;
        await Frames(2);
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
        Probe(_settlements.Where(s => s.Data.Festivals.Count > 0).Select(s => s.Data.FeastDay).Distinct().Count() >= 2, "les fêtes tombent toutes le même jour");
        foreach (Settlement town in _settlements.Where(s => s.Data.Festivals.Count > 0))
        {
            await ProbeFestivalsOf(town);
        }
    }

    private async Task ProbeFestivalsOf(Settlement town)
    {
        StandOn(town.Cell);
        HamletView hamlet = town.Hamlet!;
        _ = FeastToday;
        Season? asked = _feastOverride;
        double? hour = _hourOverride;
        FestivalSave page = town.Festival;
        VillageWorks works = town.Works;
        if (town.Data.IsFallen)
        {
            Probe(FeastOf(Season.Spring) is null, $"{town.Data.Name} : une fête dans un village mort");
            town.Works = Raised(town, town.Data.Works.Select(w => w.Id));
        }

        Probe(Enum.GetValues<Season>().All(s => town.Data.Festivals.Count(f => f.IsIn(s)) == 1), "il n'y a pas une fête par saison");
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

        Log.Info(LogCategory, $"{town.Data.Name}, fêtes : {town.Data.Festivals.Count}, décors, gens et jeux contrôlés.");
        (_feastOverride, _hourOverride, town.Festival, town.Works) = (asked, hour, page, works);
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
