using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Visiter une ruine : on choisit d'entrer, on lance deux dés. Les règles sont dans <see cref="RuinVisit"/>.
/// </summary>
/// <remarks>
/// Le lancer dépend de la graine du monde et de la ruine, et son résultat est enregistré avant que les dés ne
/// roulent : recharger la partie ne sert à rien. À plusieurs, seul l'hôte lance.
/// </remarks>
public partial class WorldController
{
    /// <summary>Le dé, pour les ruines et les tavernes.</summary>
    [ExportGroup("Dés")]
    [Export]
    public PackedScene? DieModel { get; set; }

    /// <summary>Ruines dont le héros a réveillé le gardien, sans l'avoir vaincu.</summary>
    private readonly HashSet<HexCoord> _wokenRuins = new();
    private DiceMenu? _diceMenu;

    /// <summary>La ruine que garde l'alpha du combat en cours.</summary>
    private HexCoord? _guardedRuin;

    private static Difficulty Difficulty => Game.Instance.Settings.Difficulty;

    private RuinState StateOf(HexCoord ruin) => _exploredRuins.Contains(ruin) ? RuinState.Searched : _wokenRuins.Contains(ruin) ? RuinState.Awake : RuinState.Quiet;

    private void SetUpDice()
    {
        if (DieModel is { } die)
        {
            _diceMenu = new DiceMenu(die) { Name = "DiceMenu" };
            AddChild(_diceMenu);
        }

        _fairMenu = new FairMenu { Name = "FairMenu" };
        AddChild(_fairMenu);
    }

    /// <summary>Sur une ruine qui a encore quelque chose à donner : on propose d'y entrer.</summary>
    private Offer? RuinOffer()
        => IsGuest || !_ruins.Contains(_heroCell) ? null
            : StateOf(_heroCell) == RuinState.Searched
                ? _heaps.FirstOrDefault(h => h.Ruin == CellKey(_heroCell) && !h.IsEmpty()) is { } left ? new Offer("reprendre la fouille", () => OpenHeap(left), ContourKind.Collect) { Hold = 0f } : null
            : StateOf(_heroCell) == RuinState.Awake
                ? new Offer("affronter ce qui garde les ruines", () => OpenRuin(_heroCell), ContourKind.Attack) { Hold = 0f }
                : new Offer("visiter les ruines", () => OpenRuin(_heroCell), ContourKind.Use);

    private DiceCheck RuinCheck(HexCoord ruin) => RuinVisit.Weigh(Difficulty, RuinVisit.DangerOf(ruin), new RuinVisitor(
        _progress.Level,
        _rumors.Knows(RumorKind.Ruin, ruin),
        _parties.Any(p => Escorts(p) && p.Cell.DistanceTo(ruin) <= 2),
        _stamina.Stage >= FatigueStage.Weary,
        DayClock.IsNight(DayClock.Hour(PlaySeconds))));

    private void OpenRuin(HexCoord ruin)
    {
        StopWalking();
        if (StateOf(ruin) == RuinState.Awake)
        {
            (MonsterResource species, int level)? guard = Guardian(ruin);
            string who = guard is { } g ? $"{g.species.Name} alpha, niveau {g.level}" : "Quelque chose";
            _choiceMenu.Open("Les ruines", $"{who} attend entre les pierres. Il n'a pas oublié ton odeur. Le butin est derrière lui.", () => new[]
            {
                new MenuChoice("COMBATTRE", () =>
                {
                    WakeGuardian(ruin, ambush: false);
                    return null;
                }, _stamina.CanEngage, "Pas de dés, cette fois : la surprise est passée."),
            }, "banner_choice");
            return;
        }

        string[] signs =
        {
            "Des pierres plus vieilles que les royaumes. Rien ne bouge. C'est bien ce qui t'inquiète.",
            "Des traces de griffes, à hauteur d'épaule. Il y a quelque chose là-dedans, et ce n'est pas la poussière.",
            "Des os rongés, un froid de cave. Ici, on entre sans parler et on sort sans courir.",
        };
        DiceCheck check = RuinCheck(ruin);
        _diceMenu?.Check(
            "VISITER LES RUINES",
            signs[RuinVisit.DangerOf(ruin)] + "\nRéussi : le butin, sans un bruit. Raté : l'alpha du coin se réveille.",
            check,
            () => EnterRuin(ruin, check),
            roll => roll.Success ? "Tu te glisses entre les pierres sans déranger personne." : "Une dalle bascule. Au fond, deux yeux s'ouvrent.",
            roll =>
            {
                if (roll.Success)
                {
                    LootRuin(ruin);
                }
                else
                {
                    WakeGuardian(ruin, ambush: true);
                }
            });
    }

    private int TimesIn(HexCoord ruin) => _ruinRecords.GetValueOrDefault(ruin)?.Times ?? 0;

    /// <summary>Le hasard de cette visite : le même si on recharge, un autre quand la ruine s'est remplie.</summary>
    private SeededRandom RuinDice(HexCoord ruin) => TimesIn(ruin) is > 0 and var times ? Draw.For(Seed, "ruin", ruin.Q, ruin.R, times) : Draw.For(Seed, "ruin", ruin.Q, ruin.R);

    /// <summary>Lance les dés ; ce qu'ils disent est enregistré tout de suite.</summary>
    private DiceRoll EnterRuin(HexCoord ruin, DiceCheck check)
    {
        DiceRoll roll = check.Roll(RuinDice(ruin));
        if (!roll.Success)
        {
            _wokenRuins.Add(ruin);
            SaveNow();
        }

        Log.Info(LogCategory, $"Visite des ruines en {ruin} : {roll.First}+{roll.Second}{roll.Bonus:+0;-0;+0} contre {roll.Target}, {(roll.Success ? "réussi" : "raté")}.");
        return roll;
    }

    private void LootRuin(HexCoord ruin)
    {
        if (!_exploredRuins.Add(ruin))
        {
            return;
        }

        _wokenRuins.Remove(ruin);
        // Le tirage dépend de la ruine : mêmes trouvailles qu'on ait réussi le lancer ou battu le gardien.
        IReadOnlyDictionary<string, int> found = Loot.RollTable(_ruinDrops, _inventory, new SeededRandom(Seed ^ (ruin.Q * 31) ^ (ruin.R * 977) ^ (TimesIn(ruin) * 7919)));
        // Personne n'entre pour rien : à défaut d'objet, quelques pièces oubliées.
        int copper = 6 + (4 * RuinVisit.DangerOf(ruin));
        RememberDeed(DeedKind.RuinSearched, "ces vieilles ruines");
        Log.Info(LogCategory, $"Ruines fouillées en {ruin} : {string.Join(", ", found.Select(f => $"{f.Key} x{f.Value}"))}, {copper} cuivre.");
        _ruinRecords[ruin] = new RuinRecord(ruin.Q, ruin.R, TimesIn(ruin) + 1, PlaySeconds);
        Vector3 at = Grid.CellToWorld(ruin);
        var heap = new LootHeap { Title = "Les ruines", Ruin = CellKey(ruin), At = PlaySeconds, X = at.X, Y = at.Y, Z = at.Z, Copper = copper };
        foreach ((string id, int count) in found)
        {
            heap.Add(id, count);
        }

        // L'alpha est tombé devant ce qu'il gardait : tout se ramasse au même endroit.
        if (_freshHeap is { } fallen)
        {
            heap.Pour(fallen);
            _freshHeap = null;
        }

        _heaps.Add(heap);
        RefreshExplorationHud();
        SaveNow();
        OpenHeap(heap);
    }

    /// <summary>L'espèce la plus proche des ruines, à portée du héros, et son niveau.</summary>
    private (MonsterResource Species, int Level)? Guardian(HexCoord ruin)
    {
        int level = RuinVisit.AlphaLevel(Difficulty, _progress.Level, RuinVisit.DangerOf(ruin));
        IEnumerable<(HexCoord, string, int)> lairs = _activeLairs.Concat(Spawns.Where(s => s.Monster is not null).Select(s => KeyValuePair.Create(new HexCoord(s.Cell.X, s.Cell.Y), s.Monster!)))
            .Where(l => !l.Value.IsBoss && l.Value.Temperament != Temperament.Timid && l.Value.Visual is not null)
            .Select(l => (l.Key, l.Value.Id, l.Value.Level));
        string? id = RuinVisit.AlphaSpecies(ruin, lairs, _progress.Level);
        return Species.FirstOrDefault(s => s.Id == id) is { } species ? (species, level) : null;
    }

    /// <summary>L'alpha sort de l'ombre. Il n'existe que le temps du combat : le reste du temps, il garde.</summary>
    private void WakeGuardian(HexCoord ruin, bool ambush)
    {
        if (Guardian(ruin) is not { } guard)
        {
            LootRuin(ruin);
            return;
        }

        HexCoord cell = ruin.Neighbors().Where(_map.IsWalkable).DefaultIfEmpty(ruin.Neighbor(HexDirection.West)).First();
        var pack = new List<WorldMonster>();
        foreach ((MonsterResource data, int bonus, float toughness) in GuardianPack(guard.Species, guard.Level, Difficulty))
        {
            SpawnMonster(data, cell);
            WorldMonster monster = _monsters[^1];
            bool alpha = pack.Count == 0;
            monster.IsGuardian = true;
            monster.LevelBonus = bonus;
            monster.Toughness = toughness;
            monster.DisplayName = alpha ? $"{data.Name} alpha" : data.Name;
            monster.Hp = monster.MaxHp;
            monster.View.Scale *= alpha ? AlphaScale : 1f;
            pack.Add(monster);
        }

        _guardedRuin = ruin;
        if (!TryEngage(heroHasInitiative: !ambush, pack[0], foes: pack))
        {
            _guardedRuin = null;
            RemoveGuardians();
        }
    }

    /// <summary>L'alpha, plus coriace que ceux de son niveau, et ceux qui dorment à ses pieds.</summary>
    private static List<(MonsterResource Data, int Bonus, float Toughness)> GuardianPack(MonsterResource species, int level, Difficulty difficulty)
    {
        // Une petite bête ne garde pas des ruines toute seule ; une grosse, si.
        int others = RuinVisit.Underlings(difficulty, level, species.Level);
        int ahead = System.Math.Max(1, level - species.Level);
        var pack = new List<(MonsterResource, int, float)> { (species, ahead, RuinVisit.AlphaToughness(ahead, others > 0)) };
        pack.AddRange(Enumerable.Repeat((species, 0, RuinVisit.UnderlingToughness(difficulty, ahead)), others));
        return pack;
    }

    private void RemoveGuardians()
    {
        foreach (WorldMonster guard in _monsters.Where(m => m.IsGuardian).ToList())
        {
            _monsters.Remove(guard);
            guard.View.QueueFree();
        }
    }

    /// <summary>Fin du combat contre le gardien : vaincu, il laisse le passage ; sinon il reprend sa garde.</summary>
    private void SettleGuardian(CombatSession session)
    {
        if (_guardedRuin is not { } ruin)
        {
            return;
        }

        _guardedRuin = null;
        RemoveGuardians();
        if (session.Outcome == CombatOutcome.Victory)
        {
            LootRuin(ruin);
        }
    }
}
