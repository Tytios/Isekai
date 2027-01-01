using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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

    IReadOnlyList<Vital> IBagHost.Vitals
    {
        get
        {
            var vitals = new List<Vital> { new("PV", Inks.Ember, _heroHp, MaxHeroHp), new("ENDURANCE", Inks.Stamina, _stamina.Current, _stamina.Max) };
            if (_magic.MaxMana > 0)
            {
                vitals.Add(new Vital("MANA", Inks.Amethyst, _magic.Mana, _magic.MaxMana));
            }

            vitals.Add(ExperienceOf(_progress));
            vitals.Add(new Vital("SAC", _load > 1 ? Inks.Ember : Inks.Gold, SackKilos, SackCapacity, $"{SackKilos:0.#} / {SackCapacity:0} KG"));
            return vitals;
        }
    }

    /// <summary>Le chemin jusqu'au prochain niveau.</summary>
    public static Vital ExperienceOf(HeroProgress progress) => new($"NIV. {progress.Level}", Inks.Halo, progress.Xp, progress.NextLevelXp ?? 0, progress.NextLevelXp is null ? "MAX" : string.Empty);

    int IBagHost.Copper => _purse.Copper;

    string? IBagHost.UseItem(string itemId) => UseItem(itemId);

    string IBagHost.EquipWeapon(string weaponId) => EquipWeapon(weaponId);

    string IBagHost.EquipLeft(string weaponId) => EquipLeft(weaponId);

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

    void ICraftHost.Craft(RecipeResource recipe, bool byHand, System.Action<string?> done) => CraftByHand(recipe, byHand, done);

    IReadOnlyList<MasterTrialResource> ICraftHost.Trials => Catalog.Trials;

    MerchantStore IVillageHost.Store
    {
        get
        {
            // Un artisan a pu livrer, un autre client passer.
            Store.Fill(Market);
            Store.Open(Today);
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
            _questPanel?.Recall();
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
        _habits.Restore(save.Hero.Habits);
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
            GrowCell(cell, nodes);
        }

        if (ChunkCoord.Of(HexCoord.Zero, ChunkSize) == chunk)
        {
            PlantFirstVacoas(chunk);
        }
    }

    private void GrowCell(HexCoord cell, IReadOnlyList<GatherNode> nodes)
    {
        // Autour d'un gisement ou d'un verger, rien n'est laissé au hasard.
        if (_richCells.TryGetValue(cell, out string? rich) && Catalog.Gathering.FirstOrDefault(n => n.Id == rich) is { } sure)
        {
            if (SpotIn(cell, HexFeature.None, sure) is { } place)
            {
                PlantSpot(cell, sure, place);
            }

            return;
        }

        if (cell == HexCoord.Zero || cell.DistanceTo(_camp) == 0 || InVillage(cell) || _ruins.Contains(cell) || _shrines.Any(s => s.Cell == cell)
            || Gathering.NodeAt(cell, _world.CellAt, nodes, Seed) is not { } node)
        {
            return;
        }

        GatherNodeResource data = Catalog.Gathering.First(n => n.Id == node.Id);
        if (SpotIn(cell, node.Feature, data) is { } spot)
        {
            PlantSpot(cell, data, spot);
        }
    }

    /// <summary>
    /// Un chunk vient d'arriver : ses arbres, au bord, peuvent tomber sur une récolte du chunk d'à côté, qui ne les
    /// connaissait pas encore. Elle se décale.
    /// </summary>
    private void MakeRoomForTrees(ChunkCoord fresh)
    {
        List<GatherNode> nodes = Catalog.Gathering.Select(n => n.ToNode()).ToList();
        foreach ((HexCoord cell, GatherSpot spot) in _gatherSpots.Where(s => ChunkCoord.Of(s.Key, ChunkSize) != fresh && s.Key.Neighbors().Any(n => ChunkCoord.Of(n, ChunkSize) == fresh)).ToList())
        {
            Vector3 at = spot.View.GlobalPosition;
            if (Grid.Terrain!.HitsTrunk(new System.Numerics.Vector2(at.X, at.Z), Grid.WorldToCell(at), GirthOf(spot.Data)))
            {
                spot.View.QueueFree();
                _gatherSpots.Remove(cell);
                GrowCell(cell, nodes);
            }
        }
    }

    /// <summary>
    /// Deux pieds de vacoa à deux pas du départ, à coup sûr : le cataplasme, le premier arc et la première canne en
    /// demandent. Le hasard seul pouvait n'en mettre aucun (retour de l'auteur, 29/12/2026).
    /// </summary>
    private void PlantFirstVacoas(ChunkCoord chunk)
    {
        if (Catalog.Gathering.FirstOrDefault(n => n.Id == FirstPlant) is not { } vacoa)
        {
            return;
        }

        int planted = 0;
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 3).Where(c => c != HexCoord.Zero && ChunkCoord.Of(c, ChunkSize) == chunk).OrderBy(c => c.DistanceTo(HexCoord.Zero)))
        {
            if (planted < 2 && !_gatherSpots.ContainsKey(cell) && _world.CellAt(cell).IsWalkable && cell.DistanceTo(_camp) > 0 && !InVillage(cell) && !_ruins.Contains(cell)
                && SpotIn(cell, HexFeature.None, vacoa) is { } spot)
            {
                PlantSpot(cell, vacoa, spot);
                planted++;
            }
        }
    }

    private const string FirstPlant = "vacoa";

    /// <summary>Un endroit où une plante ou une pierre peut se trouver : ni dans une maison, ni contre un meuble de la cour.</summary>
    /// <remarks>Ni au travers d'un arbre, d'une ruine ou d'un porche, ni au milieu d'un chemin.</remarks>
    private bool CanGrow(Vector3 at, float radius)
        => !TrainingFloor().Grow(0.8f).HasPoint(new Vector2(at.X, at.Z))
            && Solids().All(o => new Vector2(at.X, at.Z).DistanceTo(o.Center) > o.Radius + Mathf.Max(radius, 0.9f))
            && !Grid.Terrain!.HitsTrunk(new System.Numerics.Vector2(at.X, at.Z), Grid.WorldToCell(at), radius)
            && new[] { Vector2.Zero, Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down }.All(s => Grid.Terrain.Relief.Sample(new System.Numerics.Vector2(at.X + (s.X * radius), at.Z + (s.Y * radius))).Road < 0.15f)
            && Flat2(at - Grid.CellToWorld(_camp)).Length() > CampObstacleRadius + 2f
            && !InAnyHamlet(at);

    /// <summary>
    /// Endroit précis dans la dalle : au pied du décor voulu, ou n'importe où hors du centre. Tourne
    /// autour du centre s'il tombe sur un bâtiment ; rien ne pousse si toute la dalle est bâtie.
    /// </summary>
    private Vector3? SpotIn(HexCoord cell, HexFeature feature, GatherNodeResource data)
    {
        Vector3 center = Grid.CellToWorld(cell);
        var random = new SeededRandom((cell.Q * 73856093) ^ (cell.R * 19349663) ^ Seed);
        Vector3 way = cell.Neighbors().Where(n => feature != HexFeature.None && _world.CellAt(n).Feature == feature).Select(n => Grid.CellToWorld(n) - center).FirstOrDefault();
        float angle = way == Vector3.Zero ? random.Next(0, 628) / 100f : Mathf.Atan2(way.Z, way.X) + (random.Next(-40, 41) / 100f);
        float distance = way == Vector3.Zero ? random.Next(18, 36) / 10f : 3.4f;
        float radius = GirthOf(data);
        for (int step = 0; step < 48; step++)
        {
            // 0, +30°, -30°, +60°… : le plus près possible de l'endroit voulu ; puis un tour plus au large, ou plus près.
            float turn = angle + (((step % 12) + 1) / 2 * (step % 2 == 0 ? -1 : 1) * Mathf.Pi / 6f);
            float far = Mathf.Clamp(distance + new[] { 0f, 0.7f, -0.8f, 1.3f }[step / 12], 1.8f, 4.6f);
            Vector3 at = center + (new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * far);
            if (CanGrow(at, radius) && Grid.FootingAt(at, 0.6f, 0f).IsDry)
            {
                return SettleOnGround(at);
            }
        }

        return null;
    }

    private readonly Dictionary<string, float> _girths = new();

    /// <summary>Le rayon au sol de ce qu'on récolte, mesuré sur son modèle.</summary>
    private float GirthOf(GatherNodeResource data)
    {
        if (!_girths.TryGetValue(data.Id, out float girth) && data.Model?.Instantiate<Node3D>() is { } sample)
        {
            sample.Scale = Vector3.One * data.Scale;
            AddChild(sample);
            // Le modèle n'est pas toujours centré sur son pied.
            sample.GlobalPosition = Vector3.Zero;
            (Vector2 center, float reach) = FootOf(sample);
            girth = _girths[data.Id] = center.Length() + reach;
            sample.QueueFree();
            RemoveChild(sample);
        }

        return girth;
    }

    /// <summary>On vient de poser une scène ici : la récolte qui se trouvait au travers s'en va, jusqu'au prochain passage.</summary>
    private void UprootNear(Vector3 at, float radius)
    {
        foreach (HexCoord cell in _gatherSpots.Where(s => Flat2(s.Value.View.GlobalPosition - at).Length() < radius + GirthOf(s.Value.Data)).Select(s => s.Key).ToList())
        {
            _gatherSpots[cell].View.QueueFree();
            _gatherSpots.Remove(cell);
        }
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
            spot.View.Visible = _combat is null && _fog.IsVisible(cell) && !_gathered.ContainsKey(cell) && _crafts.Level(spot.Data.Profession) >= spot.Data.MinLevel;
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

        return new Offer(nearest.Data.Prompt, () => Gather(cell, nearest), ContourKind.Collect, nearest.View)
        {
            Lesson = ItemName(nearest.Data.ItemId),
        };
    }

    /// <summary>
    /// Un geste de métier, tel que réglé dans <c>Tools/blender/combats.py</c> (« Work_ ») et <c>poses.py</c> (« Gather »).
    /// </summary>
    /// <param name="Reach">À quelle distance du milieu de la chose se tenir pour que l'outil ou la main la touche.</param>
    /// <param name="Search">La main fouille les feuilles (part de la durée ; 0 : rien ne frémit).</param>
    /// <param name="Blows">Moments où ça cède ou où l'outil frappe ; la récolte vient au dernier.</param>
    /// <param name="Stow">Moment où le butin est rangé.</param>
    /// <param name="Up">Moment où le héros est de nouveau libre.</param>
    private sealed record WorkGesture(float Reach, float Search, float[] Blows, float Stow, float Up);

    private static readonly Dictionary<string, WorkGesture> WorkGestures = new()
    {
        ["Gather"] = new(0.45f, 0.22f, new[] { 0.46f }, 0.68f, 0.94f),
        ["Work_Pluck"] = new(0.80f, 0.20f, new[] { 0.50f }, 0.80f, 0.94f),
        ["Work_Chop"] = new(0.95f, 0f, new[] { 0.30f, 0.68f }, 0.90f, 0.97f),
        ["Work_Mine"] = new(1.28f, 0f, new[] { 0.28f, 0.66f }, 0.88f, 0.97f),
        ["Work_Skin"] = new(0.95f, 0f, new[] { 0.36f, 0.54f, 0.72f }, 0.84f, 0.97f),
    };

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

    /// <summary>Le bois ou la roche accuse le coup.</summary>
    private static void Jolt(Node3D thing)
    {
        Vector3 size = thing.Scale;
        Tween tween = thing.CreateTween();
        tween.TweenProperty(thing, "scale", size * new Vector3(1.05f, 0.93f, 1.05f), 0.05);
        tween.TweenProperty(thing, "scale", size, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    private async void FreeAfterGathering(float seconds)
    {
        await Pause(seconds);
        _gathering = false;
    }

    /// <summary>
    /// Se met à bonne distance de ce qu'on va travailler, en marchant : ni un coup dans le vide, ni les pieds dedans.
    /// Faux : un combat a commencé en chemin.
    /// </summary>
    private async Task<bool> StepUpTo(Vector3 target, float reach)
    {
        Vector3 away = (_heroView.GlobalPosition - target) with { Y = 0f };
        Vector3 side = away.Length() > 0.05f ? away.Normalized() : -_heroView.Forward;
        Vector3 place = SettleOnGround(target + (side * reach));
        if (Mathf.Abs(away.Length() - reach) > 0.12f && away.Length() < GatherReach + 1f && CanStandAt(place))
        {
            // Un combat ou un changement de lieu peut couper la marche, qui ne finirait alors jamais : on n'attend pas plus.
            Task walk = _heroView.MoveAlong(new[] { place }, 2.4f);
            for (int i = 0; i < 50 && !walk.IsCompleted && _combat is null; i++)
            {
                await Pause(0.05f);
            }

        }

        _heroView.FaceTowards(target);
        await Pause(0.18f);
        return _combat is null && IsInstanceValid(_heroView);
    }

    private async void Gather(HexCoord cell, GatherSpot spot)
    {
        if (_gathered.ContainsKey(cell))
        {
            return;
        }

        TeachTrade(spot.Data.Profession);
        // Réservée tout de suite : on ne la cueille pas deux fois en appuyant vite.
        _gathered[cell] = PlaySeconds + spot.Data.RegrowSeconds;
        StopWalking();
        _gathering = true;
        WorkGesture work = WorkGestures[spot.Data.Gesture];
        if (!await StepUpTo(spot.View.GlobalPosition, work.Reach * (spot.Data.Tool is null ? 1f : Mathf.Sqrt(spot.Data.Scale))))
        {
            _gathered.Remove(cell);
            _gathering = false;
            return;
        }

        float length = _heroView.ActionLength(spot.Data.Gesture);
        _ = _heroView.PlayToolAction(spot.Data.Gesture, spot.Data.Tool, "handslot.r");
        float now = 0f;
        SignalAwaiter Until(float moment)
        {
            float wait = moment - now;
            now = moment;
            return Pause(length * wait);
        }

        if (work.Search > 0f)
        {
            await Until(work.Search);
            if (spot.Data.Sound == Sfx.Pluck && IsInstanceValid(spot.View))
            {
                Game.Instance.Audio.Play(Sfx.Rustle);
                Shiver(spot.View, length * (work.Blows[0] - work.Search));
            }
        }

        foreach (float blow in work.Blows)
        {
            await Until(blow);
            if (_combat is not null)
            {
                break;
            }

            Game.Instance.Audio.Play(spot.Data.Sound);
            if (spot.Data.Tool is not null)
            {
                _heroView.Burst(-_heroView.Forward, spot.Data.ChipColor, 9, 2.2f, _heroView.ToolTip());
                if (IsInstanceValid(spot.View) && blow != work.Blows[^1])
                {
                    Jolt(spot.View);
                }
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
        await Until(work.Stow);
        if (_combat is null)
        {
            Game.Instance.Audio.Play(Sfx.Stow);
        }

        FreeAfterGathering(length * (work.Up - work.Stow));
        int xp = _crafts.Xp(spot.Data.Profession), level = _crafts.Level(spot.Data.Profession);
        if (Gathering.Collect(spot.Data.ToNode(), _crafts, _inventory, _random) is not { } result)
        {
            return;
        }

        int count = result.Count;
        if (_blessings.Use(spot.Data.Profession == Profession.Miner ? Boon.Ore : Boon.Plants, PlaySeconds))
        {
            count++;
            _inventory.Add(result.ItemId, 1);
            RefreshExplorationHud();
        }

        _collection = Simulation.Progression.Collection.Find(_collection, result.ItemId, count);
        ItemResource? item = _itemsById.GetValueOrDefault(result.ItemId);
        _toasts.Show(item?.Icon, $"{item?.Name ?? result.ItemId}  +{count}");
        AnnounceXp(spot.Data.Profession, _crafts.Xp(spot.Data.Profession) - xp);
        Log.Info(LogCategory, $"Récolte : {result.ItemId} x{count} ({spot.Data.Profession}, XP {_crafts.Xp(spot.Data.Profession)}).");
        AnnounceTrade(spot.Data.Profession, result.LevelUp);
        if (result.LevelUp)
        {
            // Des coins déjà connus ont de nouveau quelque chose à montrer.
            foreach (GatherNode seen in Gathering.Revealed(Catalog.Gathering.Select(n => n.ToNode()), spot.Data.Profession, level, _crafts.Level(spot.Data.Profession)))
            {
                _toasts.Show(_itemsById.GetValueOrDefault(seen.ItemId)?.Icon, $"TU SAURAS LE VOIR  ·  {ItemName(seen.ItemId)}", GainColor);
            }

            RefreshGathering();
        }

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
    private async void CraftByHand(RecipeResource data, bool byHand, System.Action<string?> done)
    {
        bool owned = data.IsWeapon && _loadout.Owned.Contains(data.ResultId);
        int good = 0;
        bool pounds = data.Profession == Profession.Alchemist;
        TeachTrade(data.Profession);
        if (byHand && _stage is { IsOpen: false } stage && data.HasHandGame && !owned && _crafts.Check(data.ToRecipe(), _inventory, Station) == CraftStatus.Ready)
        {
            bool show = _lessons.Open($"show_{data.Profession}");
            var work = new HammerWork(_crafts.Level(data.Profession), new Isekai.Simulation.Common.SeededRandom(_random.Next(0, int.MaxValue)));
            good = pounds ? await stage.Pound(ResultName(data), HeroHands, work, Station == CraftStation.Workshop, show) : await stage.Hammer(data, ResultName(data), HeroHands, work, show);
            _marks.Soil(data.NeedsMaster ? 0.35 : 0.12, PlaySeconds);
        }

        done(Craft(data, good));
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
            var work = new HammerWork(1, new Isekai.Simulation.Common.SeededRandom(5));
            var wear = new HandWear(1, 0.5f, false);
            bool show = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--first-time") >= 0;
            _ = recipe.Profession == Profession.Alchemist ? await _stage!.Pound(ResultName(recipe), wear, work, indoors: false, show, auto: true) : await _stage!.Hammer(recipe, ResultName(recipe), wear, work, show, auto: true);
        }
        else
        {
            await _stage!.Dress(new HandWear(1, 0.2f, false), new HandWear(1, 0.2f, true));
        }
    }

    private string? Craft(RecipeResource data, int good = 0)
    {
        (bool perfect, bool fine) = (good >= HammerWork.Blows, good >= HammerWork.FineBlows);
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
        int extra = 0;
        if (data.IsWeapon && _weaponsById.TryGetValue(data.ResultId, out WeaponResource? weapon))
        {
            GainWeapon(weapon);
            name = weapon.Name;
            _toasts.Show(weapon.Icon, weapon.Name);
        }
        else if (_itemsById.TryGetValue(data.ResultId, out ItemResource? item))
        {
            name = item.Name;
            extra = SolidityOf(data.ResultId) > 0 || item.Gear != GearKind.None ? 0 : HammerWork.Extra(data.Count, good);
            if (extra > 0)
            {
                _inventory.Add(data.ResultId, extra);
            }

            _toasts.Show(item.Icon, $"{item.Name}  +{data.Count + extra}");
        }

        if (SolidityOf(data.ResultId) > 0)
        {
            // Une belle pièce s'use moins vite, et porte une étoile.
            _upkeep.Forged(data.ResultId, good);
        }
        else if (perfect)
        {
            _crafts.Gain(data.Profession, (int)System.Math.Ceiling((_crafts.Xp(data.Profession) - xp) * HammerWork.PerfectXp));
        }

        Game.Instance.Audio.Play(fine ? Sfx.LevelUp : Sfx.Craft);
        AnnounceXp(data.Profession, _crafts.Xp(data.Profession) - xp);
        AnnounceTrade(data.Profession, _crafts.Level(data.Profession) > before);
        Log.Info(LogCategory, $"Fabriqué : {data.ResultId} x{data.Count + extra} ({good} coups justes).");
        FirstTime(FirstDeed.Craft);
        return !fine ? $"Fabriqué : {name}."
            : extra > 0 ? perfect ? $"PARFAIT : {name}, {extra} de plus que prévu." : $"BEAU TRAVAIL : {name}, {extra} de plus que prévu."
            : SolidityOf(data.ResultId) <= 0 ? perfect ? $"PIÈCE PARFAITE : {name}. Tu as beaucoup appris." : $"BELLE PIÈCE : {name}."
            : !perfect ? $"BELLE PIÈCE : {name}. Elle s’usera moins vite."
            : data.IsWeapon ? $"PIÈCE PARFAITE : {name}. Un dégât de plus, et presque moitié plus solide."
            : $"PIÈCE PARFAITE : {name}. Deux PV de plus, et presque moitié plus solide.";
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
        return $"Le maître t'accepte à l'atelier : tu connais la recette « {ResultName(data)} ».";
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
