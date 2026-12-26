using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Marchands et maîtres : on traite avec une personne, devant elle, pour ce qu'elle vend ou enseigne, et seulement
/// à ses heures. La nuit, la plupart dorment chez eux ; la guilde, elle, veille toujours.
/// </summary>
/// <remarks>Les règles sont dans <see cref="Trader"/> et <see cref="Crafts"/> ; ici, on trouve la personne et on ouvre la conversation.</remarks>
public partial class WorldController
{
    private const int MerchantTab = 1;
    private const int WorkshopTab = 5;

    /// <summary>D'un étal, on hèle le marchand s'il se tient à moins que ça.</summary>
    private const float StallReach = 9f;

    IReadOnlyList<Trader> IVillageHost.Traders => Traders(_here);

    private static List<Trader> Traders(Settlement? town)
        => town?.Data.Villagers.Where(v => v.IsTrader).Select(v => v.ToTrader()).ToList() ?? new List<Trader>();

    /// <summary>Est-il à son poste ? Ailleurs, il mange, il boit ou il dort.</summary>
    private static bool AtWork(Villager villager) => villager.Data.WorksAt(villager.Current?.Place);

    /// <summary>« Il reprend vers 13 h. »</summary>
    private string BackAt(Villager villager)
        => new Trader(villager.Data.Id, System.Array.Empty<string>(), false, villager.Data.WorkPlaces()).NextOpening(villager.Schedule, WorldHour) is { } hour
            ? $"De retour au travail vers {hour:0} h."
            : string.Empty;

    /// <summary>Ce que cette personne peut faire pour le héros, à cette heure.</summary>
    private IEnumerable<MenuChoice> TradeChoices(Villager villager)
    {
        bool working = AtWork(villager);
        if (villager.Data.IsTrader)
        {
            yield return new MenuChoice(villager.Data.ServiceTab == MerchantTab && villager.Data.ServiceLabel.Length > 0 ? villager.Data.ServiceLabel : "ACHETER OU VENDRE", () =>
            {
                _villageMenu.Open(this, MerchantTab, villager.Data);
                return null;
            }, working, working ? villager.Data.TradeHint : $"Pas maintenant. {BackAt(villager)}");
        }

        if (villager.Data.ServiceLabel.Length > 0 && villager.Data.ServiceTab != MerchantTab)
        {
            yield return new MenuChoice(villager.Data.ServiceLabel, () =>
            {
                _villageMenu.Open(this, villager.Data.ServiceTab, villager.Data);
                return null;
            }, working, working ? string.Empty : $"Pas maintenant. {BackAt(villager)}");
        }

        foreach (MenuChoice repair in RepairChoices(villager))
        {
            yield return repair;
        }

        foreach (Profession profession in villager.Data.Teaches)
        {
            if (Catalog.Trials.FirstOrDefault(t => t.Profession == profession) is { } trial)
            {
                yield return new MenuChoice($"PARLER DU MÉTIER  ·  {ItemText.Profession(profession)}", () =>
                {
                    OpenMaster(villager, trial);
                    return null;
                }, true, _crafts.IsAdmitted(profession) ? "Tu es de l'atelier." : "On n'entre pas à l'atelier sans avoir montré ce qu'on sait faire. Ni sans avoir balayé.");
            }
        }
    }

    /// <summary>
    /// Devant un étal : si celui qui le tient est là, on lui parle ; sinon, on apprend où il est passé. Personne ne
    /// se sert tout seul, et surtout pas la nuit.
    /// </summary>
    private void VisitStall(TownInteraction stall)
    {
        List<(Villager Keeper, float Gap)> keepers = Villagers
            .Where(v => v.Data.IsTrader)
            .SelectMany(v => v.Data.WorkPlaces()
                .Where(p => !Routine.IsHome(p) && RoomOf(p) is null)
                .Select(p => (v, Flat2(Hamlet!.PlacePosition(p, v.Index) - _heroView.GlobalPosition).Length())))
            .OrderBy(k => k.Item2)
            .ToList();
        if (keepers.Where(k => AtWork(k.Keeper) && k.Keeper.View.Visible && Flat2(k.Keeper.View.GlobalPosition - _heroView.GlobalPosition).Length() < StallReach)
            .Select(k => k.Keeper).FirstOrDefault() is { } present)
        {
            OnHamletInteraction(new TownInteraction(present.Data.Id, TownInteractionKind.Talk, string.Empty, stall.Position));
            return;
        }

        string where = keepers.Select(k => k.Keeper).FirstOrDefault() is { } away
            ? $"L'étal de {away.Data.Name} est bâché. {away.Data.Name} {away.Current?.Activity ?? "est ailleurs"} ({PlaceName(away.Current?.Place ?? string.Empty)}). {BackAt(away)}"
            : "L'étal est vide. Même le chat est parti.";
        _choiceMenu.Open("Étal fermé", where, () => new List<MenuChoice>
        {
            new("PRENDRE UNE POMME ET PARTIR", () => "La bâche est nouée trois fois. Quelqu'un te connaît."),
        }, "banner_trade");
    }

    // ───────────────────────────── Maîtres ─────────────────────────────

    /// <summary>
    /// Le maître d'un métier. Avant d'avoir le niveau, on se rend utile : un coup de main par jour, contre un peu de
    /// savoir et quelques pièces. Ensuite on montre sa pièce, et l'atelier s'ouvre.
    /// </summary>
    private void OpenMaster(Villager villager, MasterTrialResource data, string? words = null)
    {
        MasterTrial trial = data.ToTrial();
        Profession profession = data.Profession;
        string standing = $"{ItemText.Profession(profession)}  ·  {ItemText.Rank(_crafts.Rank(profession, hasMaster: true))}, niveau {_crafts.Level(profession)}";
        string opening = words ?? (_crafts.IsAdmitted(profession) ? $"« Tiens, te voilà. Les outils sont où tu les as laissés, c'est-à-dire pas à leur place. »" : $"« {data.Refusal} »");
        _choiceMenu.Open($"{villager.Data.Name} · {villager.Data.Role}", $"{opening}\n{standing}", () => MasterChoices(villager, data, trial).ToList(), "banner_craft", aside: true);
    }

    private IEnumerable<MenuChoice> MasterChoices(Villager villager, MasterTrialResource data, MasterTrial trial)
    {
        int day = DayClock.Day(PlaySeconds);
        if (trial.ChoreOf(day) is { } chore)
        {
            bool open = _crafts.CanHelp(trial, day);
            int owned = _inventory.Count(chore.ItemId);
            yield return new MenuChoice(
                open ? $"DONNER UN COUP DE MAIN  ·  {chore.Count} × {ItemName(chore.ItemId).ToUpperInvariant()}" : "COUP DE MAIN DU JOUR : DÉJÀ DONNÉ",
                () => HelpMaster(data, trial, day, chore),
                open && owned >= chore.Count,
                open
                    ? $"Tu en as {owned}. Tu y gagnes {_crafts.ChoreXp(trial.Profession)} XP de métier et {Coins.Text(ChorePay(chore))}. Un par jour ; demain, ce sera autre chose."
                    : "Demain, il manquera forcément autre chose.");
        }

        if (!_crafts.IsAdmitted(trial.Profession))
        {
            yield return new MenuChoice($"MONTRER TON TRAVAIL  ·  {trial.Count} × {ItemName(trial.ItemId).ToUpperInvariant()}", () => Join(data) is { } welcome ? welcome : "« Pas encore. »",
                _crafts.CanJoin(trial, _inventory),
                $"Il faut le niveau {trial.MinLevel} du métier (tu es au niveau {_crafts.Level(trial.Profession)}) et la pièce, faite de tes mains ou non : on ne posera pas la question.");
        }

        foreach (RecipeResource recipe in Catalog.Recipes.Where(r => r.Profession == trial.Profession && r.ApprenticeLevel > 0 && !_crafts.Knows(r.ToRecipe())))
        {
            yield return new MenuChoice($"APPRENDRE : {ResultName(recipe).ToUpperInvariant()}  ·  {Coins.Text(recipe.ApprenticePrice).ToUpperInvariant()}", () => Apprentice(recipe) ?? "« Pas encore. »",
                _crafts.CanApprentice(recipe.ToRecipe(), recipe.ApprenticeLevel) && _purse.Copper >= recipe.ApprenticePrice,
                $"Recette secrète. Il faut être de l'atelier, et au niveau {recipe.ApprenticeLevel} du métier.");
        }

        yield return new MenuChoice("REVENIR À AUTRE CHOSE", () =>
        {
            TalkTo(villager);
            return null;
        });
    }

    /// <summary>Le maître paie ce qu'on lui apporte à sa valeur : on aide, on ne se fait pas voler.</summary>
    private int ChorePay((string ItemId, int Count) chore) => System.Math.Max(1, (_itemsById.GetValueOrDefault(chore.ItemId)?.Price ?? 1) * chore.Count);

    private string HelpMaster(MasterTrialResource data, MasterTrial trial, int day, (string ItemId, int Count) chore)
    {
        int before = _crafts.Level(trial.Profession);
        int xp = _crafts.TryHelp(trial, day, _inventory);
        if (xp == 0)
        {
            return "Il te manque quelque chose.";
        }

        _purse.Earn(ChorePay(chore));
        Game.Instance.Audio.Play(Sfx.Coins);
        AnnounceXp(trial.Profession, xp);
        AnnounceTrade(trial.Profession, _crafts.Level(trial.Profession) > before);
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, $"Coup de main : {trial.Profession}, {chore.Count} x {chore.ItemId}, +{xp} XP.");
        return Say(data.Thanks);
    }

    /// <summary>Où trouver un maître de ce métier, parmi les villages connus.</summary>
    string ICraftHost.MastersOf(Profession profession)
        => string.Join(", ", _settlements.Where(s => s.Known).SelectMany(s => s.Data.Villagers.Where(v => v.Teaches.Contains(profession)).Select(v => $"{v.Name} ({s.Data.Name})")));
}
