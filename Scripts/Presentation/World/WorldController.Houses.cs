using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les maisons des hameaux (notes de conception §11.1) : on y entre comme dans la taverne, on y trouve ceux qui y
/// vivent quand leur journée les y ramène, et on n'y réveille personne. Chez soi, il y a un lit, un coffre et de la soupe.
/// </summary>
public partial class WorldController : IChestHost
{
    private const float HouseZoom = 7f;

    /// <summary>Hauteur des pieds d'un dormeur, entre le matelas et la couette.</summary>
    private const float BedHeight = 0.41f;

    /// <summary>On laisse au visiteur le temps de comprendre qu'il est de trop.</summary>
    private const double GoodNightDelay = 5;

    private double? _wornOutWelcomeAt;

    private IReadOnlyList<HouseView> Houses => _here?.Houses ?? (IReadOnlyList<HouseView>)System.Array.Empty<HouseView>();

    /// <summary>La maison d'un habitant, si l'on peut y entrer.</summary>
    private HouseView? HouseOf(Villager villager) => Houses.FirstOrDefault(h => h.Place == villager.Data.Home);

    private IEnumerable<Villager> ResidentsOf(HouseView house) => Villagers.Where(v => v.Data.Home == house.Place);

    /// <summary>Son rang parmi ceux qui vivent sous le même toit : sa place et son lit.</summary>
    private int RankAtHome(Villager villager) => Villagers.Where(v => v.Data.Home == villager.Data.Home).TakeWhile(v => v != villager).Count();

    private bool IsOwnHouse(HouseView house) => ResidentsOf(house).Any(v => v.Data.IsKin);

    /// <summary>L'intérieur où cette activité mène un habitant (<c>null</c> : dehors, ou derrière une façade).</summary>
    private RoomView? InsideFor(Villager villager, string place) => Routine.IsHome(place) ? HouseOf(villager) : (RoomView?)BackRoom(place) ?? RoomOf(place);

    private void PlaceHouses()
    {
        foreach (PackedScene scene in Village!.Houses)
        {
            if (scene.Instantiate() is HouseView house)
            {
                _here!.Houses.Add(house);
                PlaceRoom(house, $"House_{house.Place}", RoomSpacing * (1 + _here.Houses.Count));
            }
        }
    }

    private void KnockAt(HouseView house)
    {
        if (house.OrderOnly.Length > 0 && !IsInAnOrder)
        {
            _heroView.PlayIdle();
            _choiceMenu.Open(house.Title, house.OrderOnly, () => System.Array.Empty<MenuChoice>(), "banner_village");
            return;
        }

        if (Routine.MayEnter(ResidentsOf(house).Select(v => v.Current?.Place), IsOwnHouse(house)))
        {
            _wornOutWelcomeAt = null;
            _ = ThroughTheDoor(() => EnterRoom(house));
            return;
        }

        _heroView.PlayIdle();
        Game.Instance.Audio.Play(Sfx.StepWood, 4f, 1.3f);
        _choiceMenu.Open(house.Title, house.Asleep, () => System.Array.Empty<MenuChoice>(), "banner_village");
    }

    /// <summary>Quand la maison se couche, le visiteur rentre chez lui.</summary>
    private void TickHouse(HouseView house)
    {
        Villager? sleepy = ResidentsOf(house).FirstOrDefault(v => v.Current?.Place == Routine.Bed && house.Near(v.View.GlobalPosition));
        if (sleepy is null || Routine.MayEnter(ResidentsOf(house).Select(v => v.Current?.Place), IsOwnHouse(house)))
        {
            _wornOutWelcomeAt = null;
            return;
        }

        if (_wornOutWelcomeAt is not { } at)
        {
            sleepy.View.Say("Il est tard. Tire bien la porte derrière toi.");
            _wornOutWelcomeAt = _time + GoodNightDelay;
        }
        else if (_time >= at && !MenuOpen && !_changingRoom)
        {
            _wornOutWelcomeAt = null;
            _ = ThroughTheDoor(LeaveRoom);
        }
    }

    private void LookAt(HouseView house, TownInteraction interaction)
    {
        _heroView.PlayIdle();
        if (StoryAt(house, interaction.Id) is { } read)
        {
            OpenStep(read.Story, read.Step, house.Title);
            return;
        }

        _choiceMenu.Open(house.Title, interaction.Id == "Trophies" ? TrophyText() : house.Describe(interaction.Id), () => System.Array.Empty<MenuChoice>(), "banner_village");
    }

    // ───────────────────────────── Chez soi ─────────────────────────────

    private void OpenBed()
    {
        _heroView.PlayIdle();
        MenuChoice Sleep(string label, double wake, string until) => new(label, () =>
        {
            _ = SleepAtHome(wake);
            return null;
        }, true, $"{until} Tous les PV, toute l'endurance et le noyau de mana.") { Glyph = "sleep" };
        var choices = new List<MenuChoice> { Sleep("LA NUIT", WakeHour, "Jusqu'au matin.") };
        if (WorldHour is > 5 and < EveningHour - 2)
        {
            choices.Insert(0, Sleep("UNE SIESTE", EveningHour, "Jusqu'au soir."));
        }

        _choiceMenu.Open("TON LIT", "Il a toujours été un peu court. Personne n'a jamais songé à en changer.", () => choices, "banner_village");
    }

    private Stash _chest = new();
    private ChestMenu? _chestMenu;

    Stash IChestHost.Chest => _chest;

    void IChestHost.ChestChanged(string itemId)
    {
        if (_inventory.Count(itemId) == 0)
        {
            // La dernière paire de bottes est au coffre : on ne l'a plus aux pieds.
            _outfit.DetachAll(itemId);
            _heroHp = System.Math.Min(_heroHp, MaxHeroHp);
        }
    }

    private void OpenChest()
    {
        _heroView.PlayIdle();
        if (_chestMenu is null)
        {
            _chestMenu = new ChestMenu { Name = "ChestMenu" };
            AddChild(_chestMenu);
            _chestMenu.Closed += () =>
            {
                _heroView.SetHeldItems(WornItems(), StowedItems());
                RefreshExplorationHud();
                SaveNow();
            };
        }

        _chestMenu.Open(this);
    }

    private Task SleepAtHome(double wake)
    {
        _stamina.RestFully();
        return SleepThrough(MaxHeroHp, wake);
    }

    /// <summary>Ce qu'on peut demander à sa mère, chez soi.</summary>
    private IEnumerable<MenuChoice> FamilyChoices(Villager villager)
    {
        if (villager.Data.ServesSoup && _room is HouseView house && HouseOf(villager) == house)
        {
            yield return SoupChoice();
        }
    }

    private MenuChoice SoupChoice() => new("SOUPE", EatSoup, true, HasPerk(Data.StoryPerk.WarmHome)
        ? "Depuis qu'Aubin vient souper, elle en fait pour cinq : tous les PV." : "De quoi se remettre debout : la moitié des PV, jamais plus.");

    private string EatSoup()
    {
        int before = _heroHp;
        _heroHp = HasPerk(Data.StoryPerk.WarmHome) ? MaxHeroHp : FamilyHome.Soup(_heroHp, MaxHeroHp);
        Game.Instance.Audio.Play(Sfx.MugDown, 4f, 0.9f);
        RefreshExplorationHud();
        if (_heroHp == before)
        {
            return "Tu as déjà plus de la moitié de tes PV : la soupe ne fait pas mieux. Elle est bonne quand même.";
        }

        SaveNow();
        return "Tu la manges trop chaude, comme toujours. Te revoilà debout.";
    }
}
