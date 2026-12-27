using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les habitants du village et l'entraînement (notes de conception §11 et §4).
/// </summary>
/// <remarks>
/// <para>
/// Routines : chaque habitant suit son emploi du temps (<see cref="Routine"/>) selon l'heure du
/// monde (<see cref="DayClock"/>) ; il marche jusqu'au lieu de son activité, ou rentre chez lui
/// (voir <c>WorldController.Houses.cs</c>). Les répliques sont écrites à la main et choisies selon le contexte
/// (<see cref="Dialogue"/>) : rang du joueur, quêtes en cours, lieu, nuit.
/// </para>
/// <para>
/// Entraînement : des leçons payantes du village qui changent une règle de base pour toujours
/// (<see cref="Training"/>) : fatigue plus lente, PD gardés d'un tour à l'autre.
/// </para>
/// </remarks>
public partial class WorldController
{
    private const float VillagerWalkSpeed = 1.1f;

    private readonly SeededRandom _talkRandom = new(11);
    private Training _training = new();
    private double _nextVillagersThinkAt;

    private sealed class Villager
    {
        public required VillagerResource Data { get; init; }

        public required UnitView View { get; init; }

        public required ScheduleEntry[] Schedule { get; init; }

        public required DialogueLine[] Lines { get; init; }

        /// <summary>Petit décalage propre à chacun, pour ne pas se superposer au même endroit.</summary>
        public required Vector3 Jitter { get; init; }

        public ScheduleEntry? Current { get; set; }

        /// <summary>Ce qu'il porte contre lui (plateau, luth).</summary>
        public Node3D? Carried { get; init; }

        /// <summary>Rang parmi les habitants : sa maison dans le hameau.</summary>
        public required int Index { get; init; }

        /// <summary>Dans le hameau, il rentre chez lui à pied : visible jusqu'à sa porte.</summary>
        public bool HomeBound { get; set; }
    }

    private IEnumerable<TrainingDefinition> TrainingDefinitions
        => _settlements.SelectMany(s => s.Data.Trainings).DistinctBy(t => t.Id).Select(t => t.ToDefinition());

    /// <summary>Applique les entraînements suivis et le repas à l'endurance du héros.</summary>
    private void ApplyTraining() => _stamina.FatigueMultiplier = _training.FatigueMultiplier(TrainingDefinitions) * (ActiveMeal?.Fatigue ?? 1f) * (1f - (Skilled(SkillEffect.Stamina) / 100f));

    private int KeptDecisionPoints => _training.KeptDecisionPoints(TrainingDefinitions) + Skilled(SkillEffect.KeptPoints);

    /// <summary>Quelqu'un s'installe ou arrive au village : le voilà à la place que veut son emploi du temps.</summary>
    /// <param name="data">Qui.</param>
    /// <param name="index">Rang parmi les habitants : sa maison, sa place à une fête.</param>
    private void Settle(VillagerResource data, int index)
    {
        UnitView view = UnitView.Create(data.IsKin ? Looks.AsKin(data.Visual!, _look) : data.Visual!, data.Id);
        AddChild(view);
        view.SetLabel(data.Name, new Color(1f, 0.86f, 0.55f));
        Node3D? carried = data.Carried is { } item ? view.Carry(item, data.CarriedAt) : null;
        float angle = index * 2.1f;
        var villager = new Villager
        {
            Data = data,
            View = view,
            Schedule = data.ToSchedule(),
            Lines = data.ToLines(),
            Jitter = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.35f,
            Index = index,
            Carried = carried,
        };
        PutInPlace(villager);
        Villagers.Add(villager);
    }

    private void SetUpVillagers()
    {
        if (Village is null || Hamlet is null)
        {
            return;
        }

        TickVillageLife();
        int index = 0;
        foreach (VillagerResource data in Village.Villagers.Where(v => v.Visual is not null))
        {
            // Son rang ne dépend pas de ceux qui manquent encore : chacun garde sa maison.
            if (LivesHere(data))
            {
                Settle(data, index);
            }

            index++;
        }

        ServeRooms();
    }

    /// <summary>Chaque salle a son service et son barde : ceux dont la journée s'y passe.</summary>
    private void ServeRooms()
    {
        foreach (TavernView room in Taverns)
        {
            List<Villager> here = Villagers.Where(v => v.Data.Post.Length > 0 && v.Schedule.Any(e => RoomOf(e.Place) == room)).ToList();
            room.Staff.SetUp(
                room,
                here.Where(v => v.Data.Post.StartsWith("kitchen_", System.StringComparison.Ordinal)).Select(v => (v.View, v.Carried)),
                here.FirstOrDefault(v => v.Data.Post == "bar")?.View);
            room.Bard.SetUp(room, here.FirstOrDefault(v => v.Data.Post == "stage")?.View);
        }
    }

    /// <summary>Tout de suite à l'endroit où le veut son emploi du temps.</summary>
    private void PutInPlace(Villager villager)
    {
        villager.Current = EntryOf(villager, WorldHour);
        villager.HomeBound = false;
        villager.View.LieDown(null);
        villager.View.SnapTo(HamletSpot(villager, villager.Current?.Place ?? "square"));
        if (villager.Current is { } now && InsideFor(villager, now.Place) is not null)
        {
            Settle(villager, now.Place);
        }
        else if (Hamlet!.FacingAt(villager.Current?.Place ?? "square", villager.Index) is { } facing)
        {
            villager.View.FaceNow(villager.View.GlobalPosition + facing);
        }
    }

    /// <summary>Toutes les quelques secondes : chacun passe à l'activité de l'heure.</summary>
    private void ThinkVillagers()
    {
        if (_time < _nextVillagersThinkAt || _combat is not null)
        {
            return;
        }

        _nextVillagersThinkAt = _time + 2.0;
        TickVillageLife();
        double hour = WorldHour;
        foreach (Villager villager in Villagers)
        {
            ScheduleEntry? next = EntryOf(villager, hour);
            if (next is null || next == villager.Current)
            {
                continue;
            }

            villager.Current = next;
            _ = WalkInHamlet(villager, next.Place);
        }

        RefreshVillagersVisibility();
    }

    /// <summary>Visibles si le village l'est, sauf chez eux ; un repaire est creusé à la même profondeur que les salles du village.</summary>
    private void RefreshVillagersVisibility()
    {
        RefreshCrowd();
        RefreshFolk();
        foreach (Villager villager in Villagers)
        {
            villager.View.Visible = _combat is null && !InDen && (!Routine.IsHome(villager.Current?.Place) || villager.HomeBound || HouseOf(villager) is not null);
        }
    }

    private void HideVillagers()
    {
        _feastCrowd.ForEach(c => c.Visible = false);
        _folk.ForEach(f => f.Visible = false);
        foreach (Villager villager in Villagers)
        {
            villager.View.Visible = false;
        }
    }

    // ───────────────────────────── Fenêtre du village ─────────────────────────────

    private static string PlaceName(string place) => place switch
    {
        "guild" => "dans le hall de la guilde",
        "tavern" => "à la taverne",
        "market" => "au marché",
        "well" => "au puits",
        "gate" => "à la porte du village",
        "family" or "bench" => "devant la maison",
        FestivalClock.Place or "feast_stage" or "feast_stall" => "à la fête, sur la place",
        "stall_new" => "à son étal",
        "belfry" => "au pied du beffroi",
        "forge" or "forge_yard" => "à la grande forge",
        "smelter" => "à la fonderie",
        "shed" => "au hangar",
        "mine" => "au fond de la mine",
        "tower" => "au pied de la tour",
        "lumber" => "au chantier de bois",
        "warehouse" => "aux entrepôts",
        "ramparts" => "le long des remparts",
        "stall_a" or "stall_b" or "stall_c" or "stall_d" => "à son étal",
        "mill_street" or "south_street" or "west_street" or "west_corner" => "dans les ruelles",
        Routine.Home or Routine.Bed => "à la maison",
        _ => "sur la place",
    };

    /// <summary>Parler à un habitant : une réplique choisie selon le contexte.</summary>
    private string Talk(string villagerId)
    {
        Villager? villager = Villagers.FirstOrDefault(v => v.Data.Id == villagerId);
        if (villager is null)
        {
            return string.Empty;
        }

        double hour = WorldHour;
        var context = new DialogueContext(
            (int)_guild.Rank,
            villager.Current?.Place ?? "square",
            _guild.ActiveQuests.Select(q => q.Id).ToHashSet(),
            DayClock.IsNight(hour));
        DialogueLine? line = Dialogue.Pick(villager.Lines.Concat(MemoriesOf(villager).Select(m => m.ToLine())).ToList(), context, _talkRandom);
        return line is null ? $"{villager.Data.Name} te salue d'un signe de tête." : $"{villager.Data.Name} : « {line.Text} »";
    }

    /// <summary>Entraînements pour l'onglet « Entraînement » : données, déjà suivi, accessible.</summary>
    private IReadOnlyList<(TrainingResource Data, bool Learned, bool RankOk)> TrainingList()
        => Village?.Trainings
            .Select(t => (t, _training.Knows(t.Id), (int)_guild.Rank >= t.MinRank))
            .ToList() ?? new List<(TrainingResource, bool, bool)>();

    private string? Learn(string trainingId)
    {
        if (Village?.Trainings.FirstOrDefault(t => t.Id == trainingId) is not { } training
            || !_training.TryLearn(training.ToDefinition(), (int)_guild.Rank, _purse))
        {
            return null;
        }

        ApplyTraining();
        Log.Info(LogCategory, $"Entraînement suivi : {trainingId}.");
        SaveNow();
        return $"Entraînement terminé : {training.Name}.";
    }
}
