using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le butin reste par terre : on ouvre, on choisit, on laisse. Après cinq minutes, les aventuriers du coin se servent.
/// </summary>
public partial class WorldController : ILootHost
{
    private const float HeapNoticeReach = 5f;

    /// <summary>Le modèle du sac est à l'échelle des dalles ; celui-ci arrive au genou du héros.</summary>
    private const float HeapScale = 5f;

    /// <summary>Un sac posé par terre, là où il reste du butin.</summary>
    [Export]
    public PackedScene? HeapModel { get; set; }

    private readonly List<LootHeap> _heaps = new();
    private readonly Dictionary<LootHeap, Node3D> _heapViews = new();
    private readonly Dictionary<HexCoord, RuinRecord> _ruinRecords = new();

    /// <summary>Ce que laisse le combat qui vient de finir, avant qu'on sache où le poser.</summary>
    private LootHeap? _freshHeap;
    private LootMenu? _lootMenu;

    string ILootHost.LootSummary => BurdenText;

    string ILootHost.HurryText(LootHeap heap)
    {
        if (heap.Ruin.Length > 0)
        {
            return "Personne d'autre ne sait que c'est là.";
        }

        double left = heap.HeroLeft(PlaySeconds);
        return left > 60 ? $"À toi seul encore {(int)(left / 60)} min."
            : left > 0 ? "À toi seul encore un instant."
            : "D'autres aventuriers peuvent se servir.";
    }

    (Texture2D? Icon, string Name, string About) ILootHost.Describe(string key)
    {
        if (key == "copper")
        {
            return (_itemsById.GetValueOrDefault("old_coin")?.Icon, "Des pièces", "Elles n'ont pas d'odeur. Celles-ci, un peu.");
        }

        string id = key[2..];
        if (key[0] == 'w')
        {
            WeaponResource weapon = _weaponsById[id];
            return (weapon.Icon, weapon.Name, Has(id) ? "Tu en as déjà une : ses pièces répareront la tienne." : weapon.Description);
        }

        ItemResource? item = _itemsById.GetValueOrDefault(id);
        return (item?.Icon, item?.Name ?? id, item?.Description ?? string.Empty);
    }

    string ILootHost.TakeLoot(LootHeap heap, string key)
    {
        string said = string.Empty;
        if (key == "copper")
        {
            said = $"{Coins.Text(heap.Copper)} dans ta bourse.";
            _purse.Earn(heap.Copper);
            heap.Copper = 0;
        }
        else if (key[0] == 'w')
        {
            WeaponResource found = _weaponsById[key[2..]];
            heap.Weapons.Remove(found.Id);
            if (!Has(found.Id))
            {
                GainWeapon(found);
                said = $"{found.Name}. {ReadyText(found.Id)}";
            }
            else
            {
                _upkeep.Mend(found.Id, SolidityOf(found.Id), 0.5f);
                said = $"{found.Name} : une de plus. Ses pièces remettent la tienne en état.";
            }
        }
        else
        {
            string id = key[2..];
            int count = heap.Take(id);
            _inventory.Add(id, count);
            said = string.Join("\n", QuestNews(new HashSet<string> { id }).Prepend($"{ItemName(id)} ×{count} : dans ton sac."));
        }

        Log.Info(LogCategory, $"Butin pris : {key}.");
        FeelBurden();
        return said;
    }

    /// <summary>Le tas du combat en cours, prêt à recevoir ce que laissent les vaincus.</summary>
    private LootHeap FreshHeap() => _freshHeap ??= new LootHeap { At = PlaySeconds };

    /// <summary>Le combat est fini : le butin se pose à côté du héros. Renvoie le tas, s'il y a quelque chose dedans.</summary>
    private LootHeap? SetDownHeap(Vector3 at)
    {
        LootHeap? fresh = _freshHeap;
        _freshHeap = null;
        if (fresh is null || fresh.IsEmpty())
        {
            return null;
        }

        Vector3 spot = InDen ? at : Grid.SetDown(at + new Vector3(-1.3f, 0f, 0.9f), footprint: 0.4f, reach: 2f);
        var heap = new LootHeap { Title = "Dépouilles", At = PlaySeconds, Den = _dungeon?.Data.Id ?? string.Empty, X = spot.X, Y = spot.Y, Z = spot.Z };
        heap.Pour(fresh);
        _heaps.Add(heap);
        return heap;
    }

    private void OpenHeap(LootHeap heap)
    {
        StopWalking();
        if (_lootMenu is null)
        {
            _lootMenu = new LootMenu { Name = "LootMenu" };
            AddChild(_lootMenu);
            _lootMenu.Closed += () =>
            {
                RefreshHeaps();
                RefreshObjective();
                RefreshExplorationHud();
                SaveNow();
            };
        }

        _lootMenu.Open(this, heap);
    }

    /// <summary>Sondes et combats automatiques : personne n'est là pour cliquer.</summary>
    private void TakeWhole(LootHeap heap)
    {
        foreach (string key in heap.Weapons.Distinct().Select(w => "w:" + w).Concat(heap.Items.Keys.Select(i => "i:" + i)).Concat(heap.Copper > 0 ? new[] { "copper" } : System.Array.Empty<string>()).ToList())
        {
            ((ILootHost)this).TakeLoot(heap, key);
        }
    }

    /// <summary>Fait vivre les tas : les autres se servent, le temps emporte le reste, les ruines se remplissent.</summary>
    private void RefreshHeaps()
    {
        double now = PlaySeconds;
        foreach (LootHeap heap in _heaps.Where(h => h.Den.Length == 0 && h.IsOpenToOthers(now)).ToList())
        {
            HexCoord cell = Grid.WorldToCell(new Vector3(heap.X, heap.Y, heap.Z));
            if (_lootMenu?.IsOpen != true && _parties.Where(p => p.RemotePeer is null && !p.Busy && !Escorts(p) && p.Cell.DistanceTo(cell) <= HeapNoticeReach).MinBy(p => p.Cell.DistanceTo(cell)) is { } party)
            {
                Log.Info(LogCategory, $"{party.Data.Name} se servent dans le butin laissé en {cell}.");
                if (_fog.IsVisible(cell))
                {
                    _toasts.Show(null, $"{party.Data.Name} : servis dans tes restes", Inks.Faded);
                }

                _living?.Pocket(party.Data.Name, heap);
                heap.Items.Clear();
                heap.Weapons.Clear();
                heap.Copper = 0;
            }
        }

        if (_lootMenu?.IsOpen != true)
        {
            _heaps.RemoveAll(h => h.IsGone(now));
        }

        foreach (RuinRecord record in _ruinRecords.Values.Where(r => now >= r.At + (LootHeap.RuinDays * DayClock.DayLengthSeconds)).ToList())
        {
            var ruin = new HexCoord(record.Q, record.R);
            if (_exploredRuins.Contains(ruin) && ruin != _heroCell)
            {
                _exploredRuins.Remove(ruin);
                _heaps.RemoveAll(h => h.Ruin == CellKey(ruin));
                Log.Info(LogCategory, $"Les ruines en {ruin} ont de nouveau quelque chose à donner.");
            }
        }

        foreach (LootHeap gone in _heapViews.Keys.Where(h => !_heaps.Contains(h)).ToList())
        {
            _heapViews[gone].QueueFree();
            _heapViews.Remove(gone);
        }

        string den = _dungeon?.Data.Id ?? string.Empty;
        foreach (LootHeap heap in _heaps.Where(h => h.Ruin.Length == 0 && HeapModel is not null))
        {
            if (!_heapViews.TryGetValue(heap, out Node3D? view))
            {
                view = HeapModel!.Instantiate<Node3D>();
                AddChild(view);
                view.GlobalPosition = new Vector3(heap.X, heap.Y, heap.Z);
                view.Scale = Vector3.One * HeapScale;
                view.RotationDegrees = new Vector3(0f, (float)(heap.At * 37 % 360), 0f);
                _heapViews[heap] = view;
            }

            view.Visible = _combat is null && heap.Den == den && InDen == (den.Length > 0) && (InDen || _fog.IsVisible(Grid.WorldToCell(view.GlobalPosition)));
        }
    }

    private static string CellKey(HexCoord cell) => $"{cell.Q},{cell.R}";

    private Offer? HeapOffer(Vector3 hero)
        => _heapViews.Where(h => h.Value.Visible && Flat2(h.Value.GlobalPosition - hero).Length() <= TalkReach).OrderBy(h => Flat2(h.Value.GlobalPosition - hero).Length()).FirstOrDefault() is { Key: { } heap, Value: { } view }
            ? new Offer("fouiller les dépouilles", () => OpenHeap(heap), ContourKind.Collect, view) { Hold = 0f }
            : null;

    /// <summary>Où en sont les quêtes que ces choses font avancer.</summary>
    private IEnumerable<string> QuestNews(HashSet<string> touched)
    {
        foreach (QuestDefinition quest in _guild.DiscoverLies(_inventory))
        {
            touched.Remove(quest.TargetId);
            yield return $"« {quest.Title} » : ON T'A MENTI. {quest.Reveal} ({_guild.Progress(quest, _inventory)} / {quest.TrueCount})";
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => touched.Contains(q.TargetId)))
        {
            int done = _guild.Progress(quest, _inventory);
            yield return done >= _guild.CountOf(quest)
                ? $"QUÊTE REMPLIE : {quest.Title}. À rendre à la guilde."
                : $"Quête « {quest.Title} » : {done} / {_guild.CountOf(quest)}.";
        }
    }

    // ───────────────────────────── L'avis de fin ─────────────────────────────

    /// <summary>L'essentiel du combat, en images : le reste attend qu'on déplie.</summary>
    private List<CombatHud.FightSign> _outcomeSigns = new();

    private void SignQuests(IEnumerable<string> slain)
    {
        HashSet<string> touched = slain.ToHashSet();
        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => touched.Contains(q.TargetId)))
        {
            int done = System.Math.Min(_guild.Progress(quest, _inventory), _guild.CountOf(quest));
            _outcomeSigns.Add(new CombatHud.FightSign(Species.FirstOrDefault(s => s.Id == quest.TargetId)?.Portrait, $"{done} / {_guild.CountOf(quest)}", quest.Title, done >= _guild.CountOf(quest)));
        }
    }
}
