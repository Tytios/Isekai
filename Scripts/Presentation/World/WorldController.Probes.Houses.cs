using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>Contrôles des maisons des hameaux : on y entre, on y trouve leurs gens, on n'y réveille personne.</summary>
public partial class WorldController
{
    private async Task ProbeHouses()
    {
        LeaveRoom();
        StepOut();
        double? hour = _hourOverride;
        foreach (Settlement village in _settlements.Where(s => s.Data.Houses.Count > 0))
        {
            StepOut();
            StandOn(village.Cell);
            Probe(_here == village && Houses.Count == village.Data.Houses.Count, $"{village.Data.Name} : une maison manque");
            Probe(Villagers.Where(v => v.Schedule.Any(e => Routine.IsHome(e.Place))).All(v => HouseOf(v) is not null), $"{village.Data.Name} : un habitant dort dehors");
            ProbeFrontDoors(village);
            ProbeSanctuary(village, village.Hamlet!);
            foreach (HouseView house in Houses)
            {
                await ProbeHouse(village, house);
            }
        }

        await ProbeFamilyHome();
        _hourOverride = hour;
        Villagers.ForEach(PutInPlace);
        RefreshVillagersVisibility();
    }

    /// <summary>Les modèles qui ont une porte sur leur façade (vers −Z).</summary>
    private static readonly string[] WithDoor = { "home_", "house_", "miner_house", "worker_house", "tavern", "guild_hall", "city_guild", "city_inn", "belfry", "manor", "barracks", "stable", "wood_", "vale_", "stone_" };

    /// <summary>
    /// Devant chaque porte, il faut la place de passer : ni mur, ni étal, ni souche à moins d'un mètre soixante (retour de
    /// l'auteur du 30/12/2026 : le beffroi ouvrait sur le dos de la taverne). Vaut aussi pour les portes qu'on n'ouvre pas.
    /// </summary>
    private void ProbeFrontDoors(Settlement village)
    {
        int doors = 0;
        IEnumerable<Node3D> buildings = Hamlet!.GetNode("Buildings").GetChildren().Concat(Hamlet.GetChildren().Where(n => n.Name.ToString().StartsWith("Piece_", StringComparison.Ordinal)).SelectMany(p => p.GetChildren())).OfType<Node3D>();
        foreach (Node3D building in buildings)
        {
            string model = building.SceneFilePath.GetFile();
            if (!WithDoor.Any(k => model.StartsWith(k, StringComparison.Ordinal)) || model.Contains("ruin", StringComparison.Ordinal) || building.Name.ToString().StartsWith("Sign_", StringComparison.Ordinal))
            {
                continue;
            }

            doors++;
            Transform3D toBuilding = building.GlobalTransform.AffineInverse();
            float facade = building.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Min(m => (toBuilding * m.GlobalTransform * m.GetAabb()).Position.Z);
            for (float away = 0.8f; away <= 1.7f; away += 0.4f)
            {
                Vector3 step = building.ToGlobal(new Vector3(0f, 0f, facade)) - (building.GlobalBasis.Z.Normalized() * away);
                Probe(Hamlet.IsClear(step, 0.25f), $"{village.Data.Name}, {building.Name} : la porte est coincée à {away:0.0} m");
            }
        }

        Probe(doors >= 5, $"{village.Data.Name} : {doors} portes seulement");
        Log.Info(LogCategory, $"{village.Data.Name} : {doors} portes dégagées.");
    }

    private async Task ProbeHouse(Settlement village, HouseView house)
    {
        string name = $"{village.Data.Name}, {house.Title}";
        Vector3 gate = Hamlet!.ToGlobal(new Vector3(0f, 0f, Hamlet.Plan.Edge - 0.5f));
        Vector3 door = DoorOf(house);
        Probe(Hamlet.CanReach(gate, door), $"{name} : porte inaccessible");
        Probe(Hamlet.IsClear(door, 0.3f), $"{name} : quelque chose encombre le pas de la porte");
        Node3D? knocker = Hamlet.GetNodeOrNull<Node3D>($"Interactions/{house.Place}");
        Probe(knocker is not null && knocker.GlobalPosition.DistanceTo(door) < 2.2f, $"{name} : on ne peut pas y frapper");
        List<Villager> people = ResidentsOf(house).ToList();
        Probe(people.Count > 0, $"{name} : personne n'y vit");
        Probe(people.All(v => v.Lines.Count(l => l.Place == Routine.Home) >= 2), $"{name} : rien à dire à un visiteur");

        _hourOverride = 12;
        Villagers.ForEach(PutInPlace);
        RefreshVillagersVisibility();
        ArriveIn(house);
        await Frames(4);
        Probe(_room == house && house.InRoom(_heroView.GlobalPosition), $"{name} : on n'y entre pas");
        Probe(house.HiddenWalls is >= 1 and <= 2, $"{name} : {house.HiddenWalls} murs effacés");
        foreach (Node3D marker in house.GetNode("Interactions").GetChildren().OfType<Node3D>())
        {
            Vector3? near = house.Navigator.FindPath(house.Flat(_heroView.GlobalPosition), house.Flat(marker.GlobalPosition)) is { Count: > 0 } path ? house.ToGlobal(new Vector3(path[^1].X, 0f, path[^1].Y)) : null;
            Probe(near is { } at && at.DistanceTo(marker.GlobalPosition) < 1.2f, $"{name} : hors d'atteinte, {marker.Name}");
            Probe(!marker.HasMeta("model") || house.HasNode(marker.GetMeta("model").AsString()), $"{name} : rien à souligner pour {marker.Name}");
            Probe(marker.GetMeta("kind").AsString() != nameof(TownInteractionKind.Look) || (marker.Name == "Trophies" ? TrophyText() : house.Describe(marker.Name)).Length > 20, $"{name} : rien à lire sur {marker.Name}");
        }

        LeaveRoom();
        Probe(!Indoors && _heroView.GlobalPosition.DistanceTo(door) < 1.5f, $"{name} : on ne ressort pas devant la porte");

        // Quand les uns dorment le jour et les autres la nuit, il faut encore une heure pour leur rendre visite.
        int visits = Enumerable.Range(6, 18).Count(h => people.Select(v => Routine.Current(v.Schedule, h + 0.5)?.Place).ToList() is var at
            && at.Contains(Routine.Home) && Routine.MayEnter(at, IsOwnHouse(house)));
        Probe(visits > 0, $"{name} : jamais quelqu'un d'éveillé à qui rendre visite");

        foreach (Villager one in people)
        {
            foreach ((string place, bool lying) in new[] { (Routine.Home, false), (Routine.Bed, true) })
            {
                ScheduleEntry? step = one.Schedule.FirstOrDefault(e => e.Place == place);
                Probe(step is not null, $"{one.Data.Name} : jamais « {place} »");
                if (step is null)
                {
                    continue;
                }

                _hourOverride = step.FromHour + 0.1;
                PutInPlace(one);
                RefreshVillagersVisibility();
                Probe(one.View.Visible && house.InRoom(one.View.GlobalPosition) && one.View.IsLying == lying, $"{one.Data.Name} n'est pas chez lui à {step.FromHour} h");
            }

            // Couché : on frappe pour rien, sauf chez soi.
            bool open = Routine.MayEnter(people.Select(v => v.Current?.Place), IsOwnHouse(house));
            Probe(open == IsOwnHouse(house), $"{name} : la porte ne tient pas compte du sommeil de {one.Data.Name}");
            Probe(IsOwnHouse(house) || house.Asleep.Length > 20, $"{name} : silence quand on frappe");
        }

        foreach ((Villager a, Villager b) in people.SelectMany((a, i) => people.Skip(i + 1).Select(b => (a, b))))
        {
            Probe(house.SpotOf(true, RankAtHome(a)).DistanceTo(house.SpotOf(true, RankAtHome(b))) > 0.5f, $"{name} : {a.Data.Name} et {b.Data.Name} ont le même lit");
        }
    }

    /// <summary>Chez soi : la soupe remet debout, le lit remet à neuf, mais seulement le soir.</summary>
    private async Task ProbeFamilyHome()
    {
        StepOut();
        StandOn(_settlements[0].Cell);
        if (Houses.FirstOrDefault(IsOwnHouse) is not { } home || ResidentsOf(home).FirstOrDefault(v => v.Data.ServesSoup) is not { } cook)
        {
            Probe(false, "pas de maison familiale, ou pas de soupe");
            return;
        }

        _hourOverride = cook.Schedule.First(e => e.Place == Routine.Home).FromHour + 0.1;
        Villagers.ForEach(PutInPlace);
        ArriveIn(home);
        await Frames(4);
        Probe(PeopleIn(home).Any(i => i.Id == cook.Data.Id), "on ne peut pas parler à sa mère chez soi");
        Probe(FamilyChoices(cook).Count() == 1, "pas de soupe à la maison");
        _heroHp = 1;
        EatSoup();
        int served = _heroHp;
        EatSoup();
        Probe(served >= MaxHeroHp / 2 && served < MaxHeroHp && _heroHp == served, $"la soupe rend {served} PV sur {MaxHeroHp}");

        // Au pied du lit, c'est le lit qu'on propose ; et la marmite reste chaude quand la mère dort.
        foreach ((string place, TownInteractionKind kind) in new[] { ("Bed", TownInteractionKind.Bed), ("Pot", TownInteractionKind.Supper) })
        {
            Vector3 spot = home.GetNode<Node3D>($"Interactions/{place}").GlobalPosition;
            _heroView.SnapTo(home.Navigator.FindPath(home.Flat(_heroView.GlobalPosition), home.Flat(spot)) is { Count: > 0 } way ? home.ToGlobal(new Vector3(way[^1].X, 0f, way[^1].Y)) : spot);
            await Frames(3);
            Probe(home.Walker.Offered?.Kind == kind, $"devant {place}, on propose {home.Walker.Offered?.Kind.ToString() ?? "rien"}");
        }

        // Les trophées : une tête par espèce, un souvenir par donjon, et ils se gardent.
        LeaveRoom();
        foreach (MonsterResource beast in Species.Where(s => s.Trophy is not null).Take(7))
        {
            HangTrophy(beast, beast.Name, beast.Level);
        }

        _dungeonSites.ForEach(KeepMemento);
        ArriveIn(home);
        await Frames(4);
        int hung = home.FindChildren(TrophyNode, "", true, false).Count;
        Probe(hung == 6 + _dungeonSites.Count && _dungeonSites.All(s => s.Data.Memento is not null), $"{hung} trophées au mur et sur l'étagère");
        Probe(TrophyText().Contains("autre", System.StringComparison.Ordinal) && new TrophyRoom(CaptureSave().Hero.Trophies).Heads.Count == 7, "les trophées ne sont pas sauvegardés");

        _inventory.Add("vital_herb", 6);
        _inventory.Add("iron_ore", 7);
        (int herbs, int ore, double kilos) = (_inventory.Count("vital_herb"), _inventory.Count("iron_ore"), SackKilos);
        OpenChest();
        Probe(_chestMenu!.IsOpen && MenuOpen, "le coffre ne s'ouvre pas");
        int oreAt = _bagLayout.Piles(_inventory).ToList().FindIndex(p => p.ItemId == "iron_ore");
        Probe(_chestMenu.Move($"in:iron_ore#{oreAt}", 3) && _chest.Items.Count("iron_ore") == 3 && SackKilos < kilos, "le coffre ne prend pas le nombre voulu, ou pèse encore");
        _chestMenu.StoreMaterials();
        Probe(_inventory.Count("iron_ore") == 0 && _chest.Items.Count("iron_ore") == ore, "les matériaux ne partent pas au coffre");
        Stash again = new(CaptureSave().Hero.Chest, CaptureSave().Hero.ChestPiles, CaptureSave().Hero.ChestWeapons);
        Probe(again.Items.Count("iron_ore") == ore, "le coffre n'est pas sauvegardé");
        string? held = _loadout.MainHand?.Id;
        Probe(held is null || (!_chestMenu.Move($"inw:{held}") && _loadout.MainHand?.Id == held), "l'arme en main part au coffre");
        for (int i = 0; i < 40 && !_chest.IsEmpty && _chest.Items.Items.Count > 0; i++)
        {
            _chestMenu.Move($"out:{ItemText.PileKey(_chest.Layout.Piles(_chest.Items)[0].ItemId, 0)}");
        }

        Probe(_chest.IsEmpty && _inventory.Count("iron_ore") == ore && _inventory.Count("vital_herb") == herbs, "on ne reprend pas tout ce qu'on a déposé");
        Input.ParseInputEvent(new InputEventAction { Action = InputActions.Cancel, Pressed = true });
        Input.FlushBufferedEvents();
        await Frames(2);
        Probe(!_chestMenu.IsOpen, "le coffre ne se ferme pas");

        _hourOverride = null;
        PassTime((22 - DayClock.Hour(PlaySeconds) + 24) % 24);
        int copper = _purse.Copper;
        _stamina.Recover(-1);
        await SleepAtHome(WakeHour);
        await Frames(4);
        Probe(_heroHp == MaxHeroHp && _stamina.Current == _stamina.Max && _purse.Copper == copper, "la nuit à la maison ne repose pas, ou se paie");
        Probe(System.Math.Abs(WorldHour - WakeHour) < 0.2 && _room == home, $"on se réveille à {DayClock.Format(WorldHour)}");
        Probe(ResidentsOf(home).All(v => !v.View.IsLying), "les parents dorment encore au matin");

        // Chez les autres, on part quand ils se couchent.
        HouseView other = Houses.First(h => !IsOwnHouse(h));
        LeaveRoom();
        ArriveIn(other);
        _hourOverride = ResidentsOf(other).First().Schedule.First(e => e.Place == Routine.Bed).FromHour + 0.1;
        Villagers.ForEach(PutInPlace);
        Engine.TimeScale = 6;
        for (double until = _time + 30; _time < until && Indoors;)
        {
            await Frames(1);
        }

        Engine.TimeScale = 1;
        Probe(!Indoors, "on reste chez les gens pendant qu'ils dorment");
        LeaveRoom();
        StepOut();
    }
}
