using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les gens revenus dans les villages relevés (notes de conception §11.16) : ils se souviennent de ce que le héros a fait,
/// et quelques-uns lui demandent une petite suite de services.
/// </summary>
public partial class WorldController
{
    /// <summary>Les demandes personnelles attendent qu'il y ait un peu de vie autour.</summary>
    private const VillageLife FavoursFrom = VillageLife.Hamlet;

    // ───────────────────────────── Souvenirs ─────────────────────────────

    /// <summary>Ce dont il se souvient : seulement de ce qui a été relevé.</summary>
    private IEnumerable<DialogueLineResource> MemoriesOf(Villager villager)
        => villager.Data.Memories.Where(m => Works.Plans.Any(p => p.Id == m.AfterWork) && Works.StageOf(m.AfterWork, Today) == WorkStage.Done);

    /// <summary>Un jour sur deux, il en parle de lui-même ; sinon, au fil de la conversation.</summary>
    private string? MemoryTalk(Villager villager)
        => MemoriesOf(villager).ToList() is { Count: > 0 } known && Draw.For(Seed, "memory-" + villager.Data.Id, Today) is var draw && draw.Next(0, 2) == 0
            ? $"« {known[draw.Next(0, known.Count)].Text} »"
            : null;

    // ───────────────────────────── Services ─────────────────────────────

    private FavourResource? FavourOf(Villager villager)
        => _here is { Data.IsFallen: true } here && LifeOf(here) >= FavoursFrom ? here.Data.Favours.FirstOrDefault(f => f.Who == villager.Data.Id) : null;

    /// <summary>Une fois le dernier service rendu, il ne reste que l'amitié.</summary>
    private string? FavourTalk(Villager villager)
        => FavourOf(villager) is { After.Length: > 0 } favour && _here!.Favours.IsOver(favour.Id) && Draw.For(Seed, "friend-" + villager.Data.Id, Today) is var draw && draw.Next(0, 3) == 0
            ? $"« {favour.After[draw.Next(0, favour.After.Length)]} »"
            : null;

    private IEnumerable<MenuChoice> FavourChoices(Villager villager)
    {
        if (FavourOf(villager) is not { } favour || _here is not { } here || !here.Favours.IsOpen(favour.Id, Today))
        {
            yield break;
        }

        FavourStepResource step = favour.Steps[here.Favours.StepOf(favour.Id)];
        if (!here.Favours.IsHeard(favour.Id))
        {
            yield return new MenuChoice(here.Favours.StepOf(favour.Id) == 0 ? "« TU AVAIS QUELQUE CHOSE À ME DEMANDER ? »" : "« ET LA SUITE ? »", () =>
            {
                here.Favours.Hear(favour.Id);
                Game.Instance.Audio.Play(Sfx.PaperTouch);
                SaveNow();
                return $"« {step.Ask} »\n\nIl faut : {FavourNeeds(here, step, favour.Id)}.";
            });
            yield break;
        }

        bool ready = here.Favours.IsReady(favour.Id, _inventory.Count);
        yield return new MenuChoice(favour.Title.ToUpperInvariant(), () => ready ? FinishFavour(here, favour, step) : $"« {step.Ask} »\n\nIl faut : {FavourNeeds(here, step, favour.Id)}.",
            true, ready ? "Tout y est : le lui donner." : GameTranslation.Say($"Il faut encore : {FavourNeeds(here, step, favour.Id)}."));
    }

    private string FavourNeeds(Settlement town, FavourStepResource step, string id)
    {
        List<string> needs = step.Materials.Select(m => GameTranslation.Say($"{ItemName(m.Key)} ×{m.Value} (tu en as {_inventory.Count(m.Key)})")).ToList();
        if (step.Prey is { } prey)
        {
            needs.Add(town.Favours.KillsLeft(id) is > 0 and int left ? GameTranslation.Say($"chasser {prey.Name} ×{left}") : GameTranslation.Say("la chasse est finie"));
        }

        return string.Join(", ", needs);
    }

    private string FinishFavour(Settlement here, FavourResource favour, FavourStepResource step)
    {
        foreach ((string item, int count) in here.Favours.Finish(favour.Id, Today))
        {
            _inventory.TryRemove(item, count);
        }

        foreach ((string item, int count) in step.Gifts)
        {
            _inventory.Add(item, count);
        }

        here.Standing = Standing.Shift(here.Standing, 1);
        ProgressReport report = _progress.Apply(new CombatRewards(step.RewardXp, new Dictionary<string, CardReward>()));
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.HpGained);
        Game.Instance.Audio.Play(Sfx.Stow);
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, $"« {favour.Title} » : étape {here.Favours.StepOf(favour.Id)} sur {favour.Steps.Count}.");
        string gains = string.Join(", ", step.Gifts.Select(g => GameTranslation.Say($"{ItemName(g.Key)} ×{g.Value}")).Prepend($"+{step.RewardXp} XP"));
        return $"« {step.Thanks} »\n\n{gains}{(report.LevelsGained > 0 ? $"\nNIVEAU {_progress.Level} ATTEINT." : string.Empty)}";
    }

    /// <summary>Une nuit à l'auberge d'ici : rien, si quelqu'un nous y garde une chambre.</summary>
    private int InnPrice => _here is { } here && here.Data.Favours.Any(f => f.GivesBed && here.Favours.IsOver(f.Id)) ? 0 : Village?.InnPrice ?? 0;

    int IVillageHost.InnPrice => InnPrice;

    // ───────────────────────────── Chasses, carnet, boussole ─────────────────────────────

    /// <summary>Services entendus et pas encore rendus.</summary>
    private IEnumerable<(Settlement Town, FavourResource Favour, FavourStepResource Step)> OpenFavours()
        => _settlements.OrderBy(s => s.Cell.DistanceTo(_heroCell)).SelectMany(s => s.Data.Favours.Where(f => s.Favours.IsHeard(f.Id) && !s.Favours.IsOver(f.Id)).Select(f => (s, f, f.Steps[s.Favours.StepOf(f.Id)])));

    private IEnumerable<string> AdvanceFavours(IEnumerable<string> slain)
    {
        var touched = new HashSet<(Settlement Town, string Id)>();
        foreach (string species in slain)
        {
            foreach (Settlement town in _settlements)
            {
                touched.UnionWith(town.Favours.RecordKill(species).Select(id => (town, id)));
            }
        }

        return touched.Select(t => (t.Town.Data.Favours.First(f => f.Id == t.Id).Title, Left: t.Town.Favours.KillsLeft(t.Id)))
            .Select(f => f.Left > 0 ? $"« {f.Title} » : encore {f.Left} à chasser." : $"« {f.Title} » : la chasse est finie. Il ne reste qu'à le dire.");
    }

    private IEnumerable<JournalEntry> FavourEntries() => OpenFavours().Take(4).Select(f =>
    {
        int count = f.Step.Kills + f.Step.Materials.Values.Sum();
        int done = f.Step.Kills - f.Town.Favours.KillsLeft(f.Favour.Id) + f.Step.Materials.Sum(m => System.Math.Min(m.Value, _inventory.Count(m.Key)));
        VillagerResource who = f.Town.Data.Villagers.First(v => v.Id == f.Favour.Who);
        string goal = string.Join(", ", f.Step.Materials.Select(m => GameTranslation.Say($"{m.Value} × {ItemName(m.Key)}")).Concat(f.Step.Prey is { } prey ? new[] { GameTranslation.Say($"{f.Step.Kills} × {prey.Name}") } : System.Array.Empty<string>()));
        var paper = new PaperText(f.Favour.Id, f.Favour.Title, f.Step.Ask, goal, $"{f.Step.RewardXp} XP", who.Name, 1, AdventurerRank.F, true) { Seed = f.Favour.Id.Aggregate(29, (h, c) => ((h * 31) + c) % 99991), Dirt = 0.2f };
        return new JournalEntry(f.Favour.Id, paper, done, count, done >= count, string.Empty) { Next = $"Retourne voir {who.Name}", Return = $"TOUT Y EST : RETOURNE VOIR {who.Name} ({f.Town.Data.Name})" };
    });

    private IEnumerable<(HexCoord Cell, string Name, string Id)> FavourHunts()
        => OpenFavours().Where(f => f.Step.Prey is not null && f.Town.Favours.KillsLeft(f.Favour.Id) > 0 && _preyLairs.ContainsKey((f.Town.Data.Id, f.Step.Prey!.Id)))
            .Select(f => (_preyLairs[(f.Town.Data.Id, f.Step.Prey!.Id)], f.Favour.Title, f.Favour.Id));
}
