using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Hands;
using Isekai.Presentation.UI;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Tenue, ceinture, récolte et métiers : ce que le héros porte, ce qu'il cueille dans le monde et
/// ce qu'il en fabrique. Les règles sont dans <see cref="Outfit"/>, <see cref="Gathering"/> et
/// <see cref="Crafts"/>.
/// </summary>
public partial class WorldController : IBagHost, ICraftHost
{
    private const string ToolSwing = "Melee_2H_Attack_Chop";
    private const float GatherReach = 2.6f;
    private static readonly Color GainColor = new(1f, 0.82f, 0.35f);

    /// <summary>Tous les objets, armes, recettes et ressources du jeu.</summary>
    [Export]
    public CatalogResource Catalog { get; set; } = null!;

    private sealed record GatherSpot(GatherNodeResource Data, Node3D View);

    private readonly Dictionary<HexCoord, GatherSpot> _gatherSpots = new();

    /// <summary>Dalles déjà récoltées → temps de jeu où elles repoussent.</summary>
    private readonly Dictionary<HexCoord, double> _gathered = new();
    private readonly HashSet<ChunkCoord> _gatherChunks = new();
    private bool _gatherReady;
    private Outfit _outfit = null!;

    /// <summary>Essais : tout se porte, quel que soit le niveau.</summary>
    private bool _levelFree;
    private Crafts _crafts = new();
    private CraftMenu _craftMenu = null!;
    private JournalMenu _journalMenu = null!;
    private PickupToasts _toasts = null!;
    private HandsStage? _stage;

    // ───────────────────────────── Hôtes des fenêtres ─────────────────────────────

    Inventory IBagHost.Inventory => _inventory;

    IReadOnlyDictionary<string, ItemResource> IBagHost.Items => _itemsById;

    IReadOnlyDictionary<string, WeaponResource> IBagHost.Weapons => _weaponsById;

    Outfit IBagHost.Outfit => _outfit;

    Loadout IBagHost.Loadout => _loadout;

    /// <summary>L'ordre des piles dans le sac, tel que le joueur l'a voulu.</summary>
    private BagLayout _bagLayout = new();

    public BagLayout Layout => _bagLayout;

    UnitVisualResource IBagHost.HeroVisual => Hero.Visual!;

    IEnumerable<HeldItemResource> IBagHost.HeldItems => WornItems();

    IEnumerable<HeldItemResource> IBagHost.StowedItems => StowedItems();

    string IBagHost.BagSummary => $"PV {_heroHp} / {MaxHeroHp}   ·   ENDURANCE {_stamina.Current} / {_stamina.Max}   ·   {BurdenText}";

    int IBagHost.Copper => _purse.Copper;

    string? IBagHost.UseItem(string itemId) => UseItem(itemId);

    string IBagHost.EquipWeapon(string weaponId) => EquipWeapon(weaponId);

    string IBagHost.UnequipOffHand() => UnequipOffHand();

    string IBagHost.StowWeapon(string weaponId) => StowWeapon(weaponId);

    void IBagHost.OutfitChanged() => _heroHp = System.Math.Min(_heroHp, MaxHeroHp);

    Crafts ICraftHost.Crafts => _crafts;

    Inventory ICraftHost.Inventory => _inventory;

    Purse ICraftHost.Purse => _purse;

    /// <summary>Un équipement très au-dessus de lui ne sert pas encore à rêver : la liste resterait trop longue.</summary>
    private const int RecipeForesight = 5;

    /// <summary>Les recettes utiles à ce niveau, ou dont il a déjà tout dans le sac.</summary>
    IReadOnlyList<RecipeResource> ICraftHost.Recipes => Catalog.Recipes
        .Where(r => LevelOf(r.ResultId) <= _progress.Level + RecipeForesight || r.Ingredients.All(i => _inventory.Count(i.Key) >= i.Value)).ToList();

    /// <summary>Niveau demandé par une arme ou une pièce de tenue (1 : aucun).</summary>
    private int LevelOf(string id) => _weaponsById.TryGetValue(id, out WeaponResource? weapon) ? weapon.Level : _itemsById.TryGetValue(id, out ItemResource? item) ? item.Level : 1;

    IReadOnlyList<GearSetResource> IBagHost.GearSets => Catalog.GearSets;

    int IBagHost.HeroLevel => _progress.Level;

    IReadOnlyDictionary<string, ItemResource> ICraftHost.Items => _itemsById;

    IReadOnlyDictionary<string, WeaponResource> ICraftHost.Weapons => _weaponsById;

    CraftStation ICraftHost.Station => Station;

    void ICraftHost.Craft(RecipeResource recipe, System.Action<string?> done) => CraftByHand(recipe, done);

    IReadOnlyList<MasterTrialResource> ICraftHost.Trials => Catalog.Trials;

    MerchantStore IVillageHost.Store
    {
        get
        {
            // Un artisan a pu livrer, un autre client passer.
            Store.Fill(Market);
            return Store;
        }
    }

    private CraftStation Station => InHamlet || _villageMenu.IsOpen ? CraftStation.Workshop
        : Flat2(_heroView.GlobalPosition - Grid.CellToWorld(_camp)).Length() < 12f ? CraftStation.Camp
        : CraftStation.Anywhere;

    // ───────────────────────────── Mise en place ─────────────────────────────

    private void SetUpTrades()
    {
        foreach (ItemResource item in Catalog.Items)
        {
            _itemsById[item.Id] = item;
        }

        _outfit = NewOutfit(null, null);
        _craftMenu = new CraftMenu { Name = "CraftMenu" };
        AddChild(_craftMenu);
        _craftMenu.Closed += () =>
        {
            RefreshExplorationHud();
            SaveNow();
        };
        _journalMenu = new JournalMenu { Name = "JournalMenu" };
        AddChild(_journalMenu);
        _journalMenu.Closed += () =>
        {
            RefreshExplorationHud();
            SaveNow();
        };
        _toasts = new PickupToasts { Name = "PickupToasts" };
        AddChild(_toasts);
        if (Catalog.Gestures is { } gestures)
        {
            _stage = new HandsStage(gestures) { Name = "HandsStage" };
            AddChild(_stage);
        }
    }

    private Outfit NewOutfit(IReadOnlyDictionary<WornSlot, string>? worn, IEnumerable<string?>? belt)
    {
        var outfit = new Outfit(Catalog.Items.Where(i => i.Gear != GearKind.None).ToDictionary(i => i.Id, i => i.ToGear()), worn, belt) { Effective = piece => _upkeep.Effective(piece, SolidityOf(piece.ItemId)), Works = piece => _upkeep.ConditionOf(piece.ItemId, SolidityOf(piece.ItemId)) != Condition.Spent, Sets = Catalog.GearSets.Select(s => s.ToSet()).ToList(), HeroLevel = () => _levelFree ? int.MaxValue : _progress.Level };
        outfit.Changed += ShowOutfit;
        return outfit;
    }

    /// <summary>Tenue de recrue et premier bandage : nouvelle partie sans formation, ou ancienne sauvegarde.</summary>
    private void GiveStartingGear(bool wear)
    {
        foreach (ItemResource item in Catalog.StartingGear.Concat(Catalog.StartingItems))
        {
            _inventory.Add(item.Id, 1);
        }

        if (!wear)
        {
            return;
        }

        foreach (ItemResource item in Catalog.StartingGear)
        {
            _outfit.Equip(item.Id, _inventory);
        }

        foreach (ItemResource item in Catalog.StartingItems)
        {
            _outfit.Attach(item.Id);
        }
    }

    private void LoadTrades(SaveGame save)
    {
        _collection = save.Hero.Finds ?? OldFinds();
        _crafts = new Crafts(save.Hero.Professions, save.Hero.Recipes, save.Hero.Helped);
        // Format 1 : la forge était ouverte à tous ; format 2 : les autres ateliers. Qui pratiquait déjà garde ses outils.
        foreach (MasterTrialResource trial in Catalog.Trials.Where(t => save.Version < (t.Profession == Profession.Blacksmith ? 2 : 3)))
        {
            _crafts.AdmitVeteran(trial.Profession);
        }

        foreach ((string cell, double until) in save.World.Gathered)
        {
            if (ParseCell(cell) is { } at)
            {
                _gathered[at] = until;
            }
        }

        if (save.Hero.IsNew)
        {
            // Il s'équipe plus tard, comme pour toute nouvelle partie.
        }
        else if (save.Hero.Worn is null)
        {
            GiveStartingGear(wear: true);
        }
        else
        {
            _outfit = NewOutfit(save.Hero.Worn, save.Hero.Belt);
        }
    }

    private void OpenTrades()
    {
        StopWalking();
        _craftMenu.Open(this);
    }

    // ───────────────────────────── Récolte ─────────────────────────────

    /// <summary>Pose les ressources d'un chunk ; toujours aux mêmes endroits pour une graine de monde.</summary>
    private void GrowChunk(ChunkCoord chunk)
    {
        _gatherChunks.Add(chunk);
        if (!_gatherReady)
        {
            return;
        }

        StockChunk(chunk);
        List<GatherNode> nodes = Catalog.Gathering.Select(n => n.ToNode()).ToList();
        foreach (HexCoord cell in chunk.Cells(ChunkSize))
        {
            if (cell == HexCoord.Zero || cell.DistanceTo(_camp) == 0 || InVillage(cell) || _ruins.Contains(cell)
                || Gathering.NodeAt(cell, _world.CellAt, nodes, Seed) is not { } node)
            {
                continue;
            }

            if (SpotIn(cell, node.Feature) is { } spot)
            {
                PlantSpot(cell, Catalog.Gathering.First(n => n.Id == node.Id), spot);
            }
        }

        if (ChunkCoord.Of(HexCoord.Zero, ChunkSize) == chunk)
        {
            PlantLesson();
        }
    }

    /// <summary>Un endroit où une plante ou une pierre peut se trouver : ni dans une maison, ni contre un meuble de la cour.</summary>
    private bool CanGrow(Vector3 at)
        => !TrainingFloor().Grow(0.8f).HasPoint(new Vector2(at.X, at.Z))
            && _obstacles.All(o => new Vector2(at.X, at.Z).DistanceTo(o.Center) > o.Radius + 0.9f)
            && Flat2(at - Grid.CellToWorld(_camp)).Length() > CampObstacleRadius + 2f
            && !InAnyHamlet(at);

    /// <summary>
    /// Endroit précis dans la dalle : au pied du décor voulu, ou n'importe où hors du centre. Tourne
    /// autour du centre s'il tombe sur un bâtiment ; rien ne pousse si toute la dalle est bâtie.
    /// </summary>
    private Vector3? SpotIn(HexCoord cell, HexFeature feature)
    {
        Vector3 center = Grid.CellToWorld(cell);
        var random = new SeededRandom((cell.Q * 73856093) ^ (cell.R * 19349663) ^ Seed);
        Vector3 way = cell.Neighbors().Where(n => feature != HexFeature.None && _world.CellAt(n).Feature == feature).Select(n => Grid.CellToWorld(n) - center).FirstOrDefault();
        float angle = way == Vector3.Zero ? random.Next(0, 628) / 100f : Mathf.Atan2(way.Z, way.X) + (random.Next(-40, 41) / 100f);
        float distance = way == Vector3.Zero ? random.Next(18, 36) / 10f : 3.4f;
        for (int step = 0; step < 12; step++)
        {
            // 0, +30°, -30°, +60°… : le plus près possible de l'endroit voulu.
            float turn = angle + ((step + 1) / 2 * (step % 2 == 0 ? -1 : 1) * Mathf.Pi / 6f);
            Vector3 at = center + (new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * distance);
            if (CanGrow(at) && Grid.FootingAt(at, 0.6f, 0f).IsDry)
            {
                return SettleOnGround(at);
            }
        }

        return null;
    }

    private void PlantSpot(HexCoord cell, GatherNodeResource data, Vector3 at)
    {
        if (data.Model?.Instantiate<Node3D>() is not { } view)
        {
            return;
        }

        AddChild(view);
        view.GlobalPosition = at;
        view.Rotation = new Vector3(0f, Mathf.PosMod((cell.Q * 1.7f) + (cell.R * 2.9f), Mathf.Tau), 0f);
        view.Scale = Vector3.One * data.Scale;
        view.Visible = false;
        // Petit losange Or, un peu plus loin que le contour, qui prend le relais de près.
        view.AddChild(new Label3D
        {
            Text = "◆",
            FontSize = 48,
            OutlineSize = 10,
            PixelSize = 0.005f,
            Modulate = GainColor,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = Vector3.Up * (1.5f / data.Scale),
            Scale = Vector3.One / data.Scale,
            VisibilityRangeBegin = ContourReach,
            VisibilityRangeEnd = 28f,
        });
        _gatherSpots[cell] = new GatherSpot(data, view);
    }

    private void UprootChunk(ChunkCoord chunk)
    {
        _gatherChunks.Remove(chunk);
        DrainChunk(chunk);
        foreach (HexCoord cell in _gatherSpots.Keys.Where(c => ChunkCoord.Of(c, ChunkSize) == chunk).ToList())
        {
            _gatherSpots[cell].View.QueueFree();
            _gatherSpots.Remove(cell);
        }
    }

    /// <summary>Les ruines et les bâtiments sont placés : les ressources peuvent pousser autour.</summary>
    private void StartGathering()
    {
        _gatherReady = true;
        foreach (ChunkCoord chunk in _gatherChunks.ToList())
        {
            GrowChunk(chunk);
        }

        Log.Info(LogCategory, $"Récolte : {_gatherSpots.Count} ressources ({string.Join(", ", _gatherSpots.Values.GroupBy(s => s.Data.Id).Select(g => $"{g.Key} {g.Count()}"))}).");
    }

    /// <summary>Une ressource ne se voit que près du héros, et seulement si elle a repoussé.</summary>
    private void RefreshGathering()
    {
        foreach (HexCoord grown in _gathered.Where(g => g.Value <= PlaySeconds).Select(g => g.Key).ToList())
        {
            _gathered.Remove(grown);
        }

        foreach ((HexCoord cell, GatherSpot spot) in _gatherSpots)
        {
            spot.View.Visible = _combat is null && _fog.IsVisible(cell) && !_gathered.ContainsKey(cell);
        }

        RefreshFishSpots();
    }

    private Offer? GatherOffer(Vector3 hero)
    {
        float Gap(GatherSpot spot) => Flat2(spot.View.GlobalPosition - hero).Length();
        if (_gatherSpots.Where(s => s.Value.View.Visible && Gap(s.Value) <= GatherReach).OrderBy(s => Gap(s.Value)).Select(s => ((HexCoord, GatherSpot)?)(s.Key, s.Value)).FirstOrDefault() is not (HexCoord cell, GatherSpot nearest))
        {
            return null;
        }

        bool known = _crafts.Level(nearest.Data.Profession) >= nearest.Data.MinLevel;
        return new Offer(known ? nearest.Data.Prompt : nearest.Data.UnknownPrompt, () => Gather(cell, nearest), ContourKind.Collect, nearest.View);
    }

    // Moments du geste « Gather » (part de sa durée), réglés dans Tools/blender/poses.py.
    private const float GatherSearch = 0.22f;
    private const float GatherPull = 0.46f;
    private const float GatherStow = 0.78f;
    private const float GatherUp = 0.95f;

    /// <summary>Le héros est en train de cueillir : il ne bouge pas et ne fait rien d'autre avant d'avoir fini.</summary>
    private bool _gathering;

    private SignalAwaiter Pause(float seconds)
        => ToSignal(GetTree().CreateTimer(Mathf.Max(0.02f, seconds)), SceneTreeTimer.SignalName.Timeout);

    /// <summary>La plante frémit sous la main qui cherche la tige.</summary>
    private static void Shiver(Node3D plant, float seconds)
    {
        Tween tween = plant.CreateTween();
        const int shakes = 6;
        for (int i = 0; i < shakes; i++)
        {
            float side = i % 2 == 0 ? 0.11f : -0.09f;
            tween.TweenProperty(plant, "rotation", plant.Rotation with { X = side * 0.6f, Z = side }, seconds / shakes).SetTrans(Tween.TransitionType.Sine);
        }
    }

    private async void FreeAfterGathering(float seconds)
    {
        await Pause(seconds);
        _gathering = false;
    }

    private async void Gather(HexCoord cell, GatherSpot spot)
    {
        if (_gathered.ContainsKey(cell))
        {
            return;
        }

        // Réservée tout de suite : on ne la cueille pas deux fois en appuyant vite.
        _gathered[cell] = PlaySeconds + spot.Data.RegrowSeconds;
        StopWalking();
        _gathering = true;
        _heroView.FaceTowards(spot.View.GlobalPosition);
        bool tool = spot.Data.Tool is not null;
        if (tool)
        {
            // Deux coups d'outil ; la récolte cède au second.
            for (int blow = 0; blow < 2; blow++)
            {
                _ = _heroView.PlayToolAction(ToolSwing, spot.Data.Tool, "handslot.r");
                await ToSignal(GetTree().CreateTimer(_heroView.ActionLength(ToolSwing) * 0.5f), SceneTreeTimer.SignalName.Timeout);
                Game.Instance.Audio.Play(spot.Data.Sound);
                _heroView.Burst(_heroView.Forward, spot.Data.ChipColor, 8, 2f);
                if (blow == 0)
                {
                    await ToSignal(GetTree().CreateTimer(_heroView.ActionLength(ToolSwing) * 0.4f), SceneTreeTimer.SignalName.Timeout);
                }
            }
        }
        else
        {
            // À genoux : la main fouille les feuilles, la tige cède, un regard, et dans la sacoche.
            _ = _heroView.PlayAction("Gather");
            float length = _heroView.ActionLength("Gather");
            await Pause(length * GatherSearch);
            if (spot.Data.Sound == Sfx.Pluck && IsInstanceValid(spot.View))
            {
                Game.Instance.Audio.Play(Sfx.Rustle);
                Shiver(spot.View, length * (GatherPull - GatherSearch));
            }

            await Pause(length * (GatherPull - GatherSearch));
            if (_combat is null)
            {
                Game.Instance.Audio.Play(spot.Data.Sound);
            }
        }

        if (IsInstanceValid(spot.View))
        {
            spot.View.Rotation = spot.View.Rotation with { X = 0f, Z = 0f };
            Tween tween = spot.View.CreateTween();
            tween.TweenProperty(spot.View, "scale", spot.View.Scale * new Vector3(1.15f, 0.7f, 1.15f), 0.08);
            tween.TweenProperty(spot.View, "scale", Vector3.One * 0.01f, 0.22).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(() =>
            {
                spot.View.Visible = false;
                spot.View.Scale = Vector3.One * spot.Data.Scale;
            }));
        }

        // Le butin arrive quand il est rangé, pas quand la plante cède.
        float stow = tool ? _heroView.ActionLength(ToolSwing) * 0.5f : _heroView.ActionLength("Gather") * (GatherStow - GatherPull);
        await Pause(stow);
        if (_combat is null)
        {
            Game.Instance.Audio.Play(Sfx.Stow);
        }

        FreeAfterGathering(tool ? 0f : _heroView.ActionLength("Gather") * (GatherUp - GatherStow));
        int xp = _crafts.Xp(spot.Data.Profession);
        if (Gathering.Collect(spot.Data.ToNode(), _crafts, _inventory, _random) is not { } result)
        {
            return;
        }

        _collection = Simulation.Progression.Collection.Find(_collection, result.ItemId, result.Count);
        ItemResource? item = _itemsById.GetValueOrDefault(result.ItemId);
        _toasts.Show(item?.Icon, $"{item?.Name ?? result.ItemId}  +{result.Count}");
        AnnounceXp(spot.Data.Profession, _crafts.Xp(spot.Data.Profession) - xp);
        Log.Info(LogCategory, $"Récolte : {result.ItemId} x{result.Count} ({spot.Data.Profession}, XP {_crafts.Xp(spot.Data.Profession)}).");
        AnnounceTrade(spot.Data.Profession, result.LevelUp);
        TutorialDid(TutorialAction.Gathered);
        SaveIfDue();
    }

    /// <summary>Pratiquer fait progresser : on dit de combien, et où l'on en est.</summary>
    private void AnnounceXp(Profession profession, int xp)
    {
        if (xp > 0)
        {
            _toasts.Show(null, $"{ItemText.Profession(profession)}  +{xp} XP", GainColor);
        }
    }

    private void AnnounceTrade(Profession profession, bool levelUp)
    {
        if (levelUp)
        {
            Game.Instance.Audio.Play(Sfx.LevelUp);
            bool hasMaster = Catalog.Trials.Any(t => t.Profession == profession);
            _toasts.Show(null, $"{ItemText.Profession(profession)}  ·  NIVEAU {_crafts.Level(profession)}  ·  {ItemText.Rank(_crafts.Rank(profession, hasMaster))}", GainColor);
            // Le niveau suffit : on dit une fois où aller, le reste se passe avec le maître.
            if (Catalog.Trials.FirstOrDefault(t => t.Profession == profession) is { } trial && !_crafts.IsAdmitted(profession) && _crafts.Level(profession) == trial.MinLevel
                && ((ICraftHost)this).MastersOf(profession) is { Length: > 0 } masters)
            {
                _toasts.Show(null, $"DE QUOI TE PRÉSENTER À UN MAÎTRE  ·  {masters}", GainColor);
            }
        }
    }

    // ───────────────────────────── Fabrication ─────────────────────────────

    /// <summary>Fabrique depuis la fenêtre : ce qui se martèle se martèle vraiment, puis le résultat arrive.</summary>
    private async void CraftByHand(RecipeResource data, System.Action<string?> done)
    {
        bool owned = data.IsWeapon && _loadout.Owned.Contains(data.ResultId);
        if (_stage is { IsOpen: false } stage && data.Piece is not null && !owned && _crafts.Check(data.ToRecipe(), _inventory, Station) == CraftStatus.Ready)
        {
            await stage.Hammer(data, ResultName(data), HeroHands);
            _marks.Soil(data.NeedsMaster ? 0.35 : 0.12, PlaySeconds);
        }

        done(Craft(data));
    }

    private async void ShowGesture(string id)
    {
        await ToSignal(GetTree().CreateTimer(2.0), SceneTreeTimer.SignalName.Timeout);
        Engine.TimeScale = 0.12;
        if (id == "gather")
        {
            (HexCoord cell, GatherSpot plant) = _gatherSpots.Where(g => g.Value.Data.Sound == Sfx.Pluck).MinBy(g => g.Key.DistanceTo(_heroCell));
            Vector3 at = plant.View.GlobalPosition;
            _heroView.SnapTo(at + (Vector3.Back * 0.9f));
            var view = new Camera3D { Fov = 40f };
            AddChild(view);
            view.LookAtFromPosition(at + new Vector3(2.6f, 1.5f, 1.8f), at + new Vector3(0f, 0.55f, 0.4f));
            view.MakeCurrent();
            Gather(cell, plant);
            return;
        }

        if (Catalog.Recipes.FirstOrDefault(r => r.Id == id) is { } recipe)
        {
            await _stage!.Hammer(recipe, ResultName(recipe), new HandWear(1, 0.5f, false), auto: true);
        }
        else
        {
            await _stage!.Dress(new HandWear(1, 0.2f, false), new HandWear(1, 0.2f, true));
        }
    }

    private string? Craft(RecipeResource data)
    {
        Recipe recipe = data.ToRecipe();
        int before = _crafts.Level(data.Profession);
        if (data.IsWeapon && _loadout.Owned.Contains(data.ResultId))
        {
            return "Tu possèdes déjà cette arme.";
        }

        int xp = _crafts.Xp(data.Profession);
        if (!_crafts.TryCraft(recipe, _inventory, Station))
        {
            return null;
        }

        Note(NoteKind.Craft, _itemsById.TryGetValue(data.ResultId, out ItemResource? made) ? made.Name : _weaponsById.TryGetValue(data.ResultId, out WeaponResource? forged) ? forged.Name : data.ResultId);
        string name = data.ResultId;
        if (data.IsWeapon && _weaponsById.TryGetValue(data.ResultId, out WeaponResource? weapon))
        {
            GainWeapon(weapon);
            name = weapon.Name;
            _toasts.Show(weapon.Icon, weapon.Name);
        }
        else if (_itemsById.TryGetValue(data.ResultId, out ItemResource? item))
        {
            name = item.Name;
            _toasts.Show(item.Icon, $"{item.Name}  +{data.Count}");
        }

        Game.Instance.Audio.Play(Sfx.Craft);
        AnnounceXp(data.Profession, _crafts.Xp(data.Profession) - xp);
        AnnounceTrade(data.Profession, _crafts.Level(data.Profession) > before);
        Log.Info(LogCategory, $"Fabriqué : {data.ResultId} x{data.Count}.");
        FirstTime(FirstDeed.Craft);
        TutorialDid(TutorialAction.Crafted);
        return $"Fabriqué : {name}.";
    }

    /// <summary>Présente sa pièce au maître : s'il l'accepte, l'atelier s'ouvre.</summary>
    private string? Join(MasterTrialResource trial)
    {
        if (!_crafts.TryJoin(trial.ToTrial(), _inventory))
        {
            return null;
        }

        Game.Instance.Audio.Play(Sfx.LevelUp);
        Log.Info(LogCategory, $"Maître : admis ({trial.Profession}).");
        SaveIfDue();
        return $"{trial.Welcome}\n{ItemText.Profession(trial.Profession)}  ·  {ItemText.Rank(_crafts.Rank(trial.Profession, hasMaster: true))}";
    }

    private string? Apprentice(RecipeResource data)
    {
        Recipe recipe = data.ToRecipe();
        if (!_crafts.CanApprentice(recipe, data.ApprenticeLevel) || !_purse.TrySpend(data.ApprenticePrice))
        {
            return null;
        }

        _crafts.Learn(recipe);
        Game.Instance.Audio.Play(Sfx.Page);
        return $"Le maître t'a pris comme apprenti : tu connais la recette « {ResultName(data)} ».";
    }

    /// <summary>Étudie une recette rare : une recette secrète encore inconnue, la plus abordable d'abord.</summary>
    private string? StudyRareRecipe(string itemId)
    {
        RecipeResource? found = Catalog.Recipes.Where(r => r.Secret && !_crafts.Knows(r.ToRecipe())).OrderBy(r => r.ApprenticeLevel).ThenBy(r => r.ApprenticePrice).FirstOrDefault();
        if (found is null)
        {
            return "Tu connais déjà tout ce que ce feuillet pourrait t'apprendre. Un marchand t'en donnera un bon prix.";
        }

        if (!_inventory.TryRemove(itemId, 1))
        {
            return null;
        }

        _crafts.Learn(found.ToRecipe());
        return $"Recette apprise : {ResultName(found)} ({ItemText.Profession(found.Profession).ToLowerInvariant()}, niveau {found.MinLevel}).";
    }

    private string ResultName(RecipeResource recipe) => _weaponsById.TryGetValue(recipe.ResultId, out WeaponResource? weapon) ? weapon.Name : ItemName(recipe.ResultId);

    // ───────────────────────────── Ceinture en combat ─────────────────────────────

    /// <summary>Une carte par utilitaire accroché, hors du deck et de la main.</summary>
    private IEnumerable<CardDefinition> BeltCards(Dictionary<CardDefinition, CardResource> cardData)
    {
        foreach (string id in _outfit.ReadyForCombat(_inventory))
        {
            if (_itemsById.TryGetValue(id, out ItemResource? item) && item.CombatCard is { } card)
            {
                Register(card, cardData);
                yield return card.ToDefinition();
            }
        }
    }

    /// <summary>Les utilitaires joués pendant le combat quittent le sac, quelle que soit l'issue.</summary>
    private void SpendBelt(CombatSession session, Combatant hero)
    {
        foreach (CardUse use in session.CardUses.Where(u => u.Source == hero && u.Card.ItemId is not null))
        {
            _inventory.TryRemove(use.Card.ItemId!, 1);
        }
    }
}
