using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Le butin provisoire, dans tous les donjons (demande de l'auteur du 31/12/2026) : rien n'est à soi avant d'être ressorti, ou
/// d'avoir battu le maître. Et l'expédition (demande de l'auteur du 30/12/2026, d'abord aux Caves du Vieux-Moulin, puis partout, chaque donjon avec son passage à lui) : sous le maître, une trappe ; en
/// bas de chaque étage, remonter ou s'enfoncer. Rien n'est acquis avant d'être remonté. Règles : <see cref="Outings"/>.
/// </summary>
/// <remarks>
/// Un étage est un donjon comme un autre (<see cref="DungeonSite"/>), né pour cette sortie et oublié en la quittant : on y
/// marche, on s'y bat et on y ouvre les coffres avec le même code.
/// </remarks>
public partial class WorldController
{
    private const float HatchReach = 2.2f;

    /// <summary>L'étage à partir duquel on rapporte de quoi trouver un autre donjon.</summary>
    private const int ClueDepth = 3;

    /// <summary>La sortie en cours, dans un donjon qui a des étages.</summary>
    private Outing? _outing;
    private DungeonSite? _outingHome;

    /// <summary>Le maître du donjon est battu : plus rien de ce qu'on y a pris ne peut se perdre.</summary>
    private bool IsSecured => InDen && _outing is { Depth: 0 } && _denCleared;

    /// <summary>« 3 objets, 44 » : ce qui n'est pas encore à soi (vide : rien, ou tout est acquis).</summary>
    private string AtStake()
        => _outing is not { } outing || IsSecured || (outing.Haul(_inventory.Items).Count == 0 && outing.CopperHaul(_purse.Copper) == 0) ? string.Empty
            : $"{Things(outing.Haul(_inventory.Items).Values.Sum())}, {Coins.Text(outing.CopperHaul(_purse.Copper))}";

    /// <summary>On passe d'un étage à l'autre : la sortie n'est pas finie.</summary>
    private bool _changingFloor;

    private readonly Dictionary<string, OutingRecord> _outingRecords = new();

    /// <summary>Ce qui est resté en bas, à dire quand on se réveille.</summary>
    private string? _leftBelow;

    private static string Things(int count) => GameTranslation.Say(count == 1 ? "1 objet" : $"{count} objets");

    private bool OnAFloor => _outing is { Depth: > 0 };

    private static bool IsDeep(DungeonSite site) => site.Data.Below.Count > 0;

    private OutingRecord RecordOf(DungeonSite site) => _outingRecords.GetValueOrDefault(site.Data.Id) ?? new OutingRecord();

    /// <summary>En passant le porche, on compte ce qu'on a : le reste sera du butin.</summary>
    private void BeginOuting(DungeonSite site)
    {
        if (!OnAFloor)
        {
            _outingHome = site;
            _outing = new Outing(RecordOf(site).Count + 1, _inventory.Items, _purse.Copper);
        }
    }

    // ───────────────────────────── La trappe ─────────────────────────────

    private bool HasHatch => _outing is { } outing && _outingHome is { } home && outing.Depth < home.Data.Below.Count;

    private int DepthNow => _outing?.Depth ?? 0;

    /// <remarks>Dans le donjon, on peut se glisser jusqu'à elle dans le dos du maître ; plus bas, il faut avoir vidé la salle.</remarks>
    private Offer? HatchOffer(DenView den, Vector3 hero)
        => HasHatch && (_denCleared ? _hoard == 0 : !OnAFloor && _denAlarm is null) && den.Hatch is { } hatch && Vec2.Distance(den.On(hero), den.Plan.Hatch) < HatchReach
            ? new Offer("ouvrir la trappe", () => OpenHatch(_outingHome!), ContourKind.Use, hatch)
            : null;

    /// <param name="home">Le donjon ; on peut l'ouvrir du porche, quand on connaît le chemin.</param>
    private void OpenHatch(DungeonSite home)
    {
        StopWalking();
        _choiceMenu.Open("La trappe", $"{(OnAFloor ? "Deux passages descendent." : GameTranslation.Say(home.Data.HatchText))}\n{StakeText()}{BagText(home)}", () => HatchChoices(home).ToList(), leave: "ATTENDRE");
    }

    /// <summary>Remonter d'abord : c'est le choix qu'on oublie.</summary>
    private IEnumerable<MenuChoice> HatchChoices(DungeonSite home)
    {
        if (OnAFloor)
        {
            yield return ClimbChoice();
        }

        (OutingWay left, OutingWay right) = Outings.Ways(Seed, home.Data.Id, _outing?.Number ?? RecordOf(home).Count + 1, DepthNow + 1, OwnWayOf(home));
        foreach (OutingWay way in new[] { left, right })
        {
            int price = Outings.Price(way, home.Data.Below[DepthNow].Level);
            (string label, string hint) = way switch
            {
                OutingWay.Rubble => ("L’ÉBOULIS", "Des gravats partout : on trébuche en chargeant. Dessous, un filon de fer."),
                OutingWay.Silk => ("LA SOIE", "Des toiles dans chaque salle. Ça colle, ça brûle, et ça se vend."),
                OutingWay.Relief => ("LA RELÈVE", "Un seul garde par salle : le meilleur. Il a une carte sur lui."),
                OutingWay.Toll => ("LE PÉAGE", "Tu paies, ils s’écartent presque tous. En échange, rien à prendre."),
                OutingWay.Heat => ("LA FOURNAISE", "Il pleut des braises. Au bout, tu retrempes ton arme : +1 dégât jusqu’à la sortie."),
                OutingWay.Dark => ("LE NOIR", "On y voit à deux cases. Personne n’a pu fouiller avant toi : pièces rares."),
                OutingWay.Water => ("L’EAU", "Elle monte pendant qu’on se bat. Elle a charrié plein de choses."),
                _ => ("LA FOULE", "Du monde dans chaque salle. Et tous les poches pleines."),
            };
            yield return new MenuChoice(label, () =>
            {
                if (!_purse.TrySpend(price))
                {
                    return "Le péage n’accepte ni promesses, ni œufs.";
                }

                _choiceMenu.Close();
                _ = ThroughTheDoor(() => GoDeeper(home, way));
                return null;
            }, _stamina.CanEngage && _purse.Copper >= price, hint)
            {
                Glyph = way switch { OutingWay.Dark => "dark", OutingWay.Water => "water", OutingWay.Rubble => "down", OutingWay.Silk => "chain", OutingWay.Relief => "shield", OutingWay.Toll => "coin", OutingWay.Heat => "fire", _ => "people" },
                Needs = price == 0 ? System.Array.Empty<MenuNeed>() : new[] { new MenuNeed(null, "Le passage", Coins.Text(price), _purse.Copper >= price) },
            };
        }
    }

    private static OutingWay? OwnWayOf(DungeonSite home) => home.Data.OwnWay == OutingWay.Crowd ? null : home.Data.OwnWay;

    private MenuChoice ClimbChoice() => new("REMONTER", () =>
    {
        _choiceMenu.Close();
        _ = ThroughTheDoor(LeaveDen);
        return null;
    }, true, "Tout ce que tu as trouvé est à toi, une fois dehors.");

    /// <summary>Ce qu'on risque, en une ligne.</summary>
    private string StakeText()
    {
        if (_outing is not { } outing)
        {
            return "Rien n’est à toi avant d’être remonté. Si tu tombes, la moitié du butin reste en bas.";
        }

        int items = outing.Haul(_inventory.Items).Values.Sum();
        if (items == 0 && outing.CopperHaul(_purse.Copper) == 0 && outing.Cards.Count == 0)
        {
            return "Si tu tombes, la moitié de ce que tu trouveras reste en bas. Pour l’instant, tu ne risques que toi.";
        }

        var stake = new List<string> { Things(items), Coins.Text(outing.CopperHaul(_purse.Copper)) };
        stake.AddRange(outing.Cards.Select(CardName));
        return $"Pas encore à toi : {string.Join(", ", stake)}. Si tu tombes, la moitié reste en bas{(outing.Cards.Count > 0 ? ", cartes comprises" : string.Empty)}.";
    }

    private void GoDeeper(DungeonSite home, OutingWay way)
    {
        if (!InDen)
        {
            BeginOuting(home);
        }

        if (_outing is not { } outing || !HasHatch)
        {
            return;
        }

        bool secured = IsSecured;
        if (InDen)
        {
            _changingFloor = true;
            LeaveDen();
            _changingFloor = false;
        }

        if (outing.Depth == 0)
        {
            _outingRecords[home.Data.Id] = RecordOf(home) with { Count = outing.Number };
        }

        if (secured)
        {
            outing.Secure(_inventory.Items, _purse.Copper);
        }

        outing.GoDown(way);
        var floor = (DungeonResource)home.Data.Below[outing.Depth - 1].Duplicate();
        floor.Id = Outings.FloorId(home.Data.Id, outing.Number, outing.Depth, way);
        floor.Style = Outings.StyleOf(way);
        EnterDungeon(new DungeonSite(floor, home.Cell, home.At));
    }

    // ───────────────────────────── Le sac resté en bas ─────────────────────────────

    private Node3D? _lostBag;

    /// <summary>« Ton sac t'attend à l'étage 2 » : la première raison d'y retourner.</summary>
    private string BagText(DungeonSite home) => RecordOf(home).Bag is { } bag ? $"\nTon sac t’attend {FloorText(bag.Depth)}." : string.Empty;

    private static string FloorText(int depth) => GameTranslation.Say(depth == 0 ? "là où tu es tombé" : $"au fond de l’étage {depth}");

    /// <summary>Le sac de la dernière chute, au milieu de la salle où l'on est tombé.</summary>
    private void LayLostBag(DenView den)
    {
        _lostBag = _outing is { } outing && _outingHome is { } home && RecordOf(home).Bag is { } bag && bag.Depth == outing.Depth
            ? den.Drop("sack", (bag.Room >= 0 && bag.Room < den.Plan.Rooms.Count ? den.Plan.Rooms[bag.Room] : den.Plan.Rooms[^1]).Center) : null;
    }

    /// <summary>Même sous leur nez, si personne ne regarde.</summary>
    private Offer? BagOffer(Vector3 hero)
        => _lostBag is { } sack && _denAlarm is null && Flat2(sack.GlobalPosition - hero).Length() < HatchReach
            ? new Offer("reprendre ton sac", TakeLostBag, ContourKind.Collect, sack)
            : null;

    private void TakeLostBag()
    {
        if (_lostBag is not { } sack || _outing is not { } outing || _outingHome is not { } home || RecordOf(home).Bag is not { } bag)
        {
            return;
        }

        StopWalking();
        sack.QueueFree();
        _lostBag = null;
        _outingRecords[home.Data.Id] = RecordOf(home) with { Bag = null };
        foreach ((string id, int count) in bag.Items)
        {
            _inventory.Add(id, count);
        }

        _purse.Earn(bag.Copper);
        List<string> cards = bag.Cards.Where(c => _cardsById.ContainsKey(c) && !_progress.Collection.Contains(c) && !outing.Cards.Contains(c)).ToList();
        cards.ForEach(outing.Find);
        Game.Instance.Audio.Play(Sfx.Coins);
        string held = string.Join(", ", new[] { Things(bag.Items.Values.Sum()), Coins.Text(bag.Copper) }.Concat(cards.Select(CardName)));
        Note(NoteKind.Dungeon, $"Sac repris, étage {bag.Depth} : {held}");
        Log.Info(LogCategory, $"Sac repris à l'étage {bag.Depth} : {held}.");
        Hud.Flash("TON SAC", $"{held}. Rien n’a bougé, sauf le fromage.", 2.6);
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Les cartes trouvées en bas se jouent tout de suite, en plus du deck. On ne les apprend qu'en remontant.</summary>
    private IEnumerable<string> CardsAtHand()
        => _outing is { } outing ? outing.Cards.Where(id => !_progress.Deck.Contains(id) && !_loadout.IsDead(FamilyOf(id))) : System.Array.Empty<string>();

    /// <summary>Depuis le porche, quand on connaît déjà le chemin : la trappe est ouverte pour de bon.</summary>
    private IEnumerable<MenuChoice> ShortcutChoices(DungeonSite site)
    {
        if (!IsDeep(site) || RecordOf(site) is not { Count: > 0 } known)
        {
            yield break;
        }

        yield return new MenuChoice("LA TRAPPE", () =>
        {
            OpenHatch(site);
            return null;
        }, _stamina.CanEngage, $"Droit aux étages du dessous : ils changent à chaque sortie.{(known.Deepest > 0 ? $" Ton record : étage {known.Deepest}." : string.Empty)}");
    }

    // ───────────────────────────── Un étage ─────────────────────────────

    /// <summary>Le coffre au bout d'un étage. Quand quelqu'un le gardait, il y a une carte : on en choisit une.</summary>
    private void OpenFloorChest(DungeonSite floor, Outing outing)
    {
        StopWalking();
        int copper = _hoard;
        _hoard = 0;
        SeededRandom random = Draw.For(Seed, "chest-" + floor.Data.Id);
        var found = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        for (int i = Outings.Finds(outing.Way); i > 0; i--)
        {
            foreach ((string id, int count) in Loot.RollTable(_ruinDrops, new Inventory(), random))
            {
                found[id] = found.GetValueOrDefault(id) + count;
            }
        }

        List<ItemResource> rares = MissingRares().ToList();
        if (rares.Count > 0 && random.Next(0, 100) < Outings.RareChance(outing.Way))
        {
            found[rares[random.Next(0, rares.Count)].Id] = 1;
        }

        if (_outingHome!.Data is { OwnPrize: { } prize } home && outing.Way == home.OwnWay)
        {
            found[prize.Id] = found.GetValueOrDefault(prize.Id) + home.OwnPrizeCount;
        }

        string heat = string.Empty;
        if (Outings.Tempers(outing.Way))
        {
            outing.TemperBlade();
            heat = "\nLe feu est encore bon : ton arme ressort plus dure. +1 dégât jusqu’à la sortie.";
        }

        (copper, found) = ShareChest(floor.Data.Name.ToUpperInvariant(), copper, found, random);
        Game.Instance.Audio.Play(Sfx.Coins);
        NoteRares(found.Keys);
        string loot = string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper)));
        Log.Info(LogCategory, $"Coffre de l'étage {outing.Depth} : {loot}.");
        List<CardResource> cards = floor.Data.Master is null && !Outings.HoldsCard(outing.Way) ? new List<CardResource>() : FloorCards(outing, random);
        string inside = $"Dans le coffre : {loot}.{RareText(found.Keys)}{heat}";
        if (cards.Count > 0)
        {
            _choiceMenu.Open(floor.Data.Name, $"{inside}\nLa carte choisie se joue dès maintenant. Elle est à toi si tu remontes.", () => cards.Select(card => new MenuChoice(card.Name.ToUpperInvariant(), () =>
            {
                TakeFloorCard(floor, card);
                return null;
            }) { Card = card }).ToList(), mustChoose: true);
        }
        else
        {
            _choiceMenu.Open(floor.Data.Name, HasHatch ? inside : $"{floor.Data.Story}\n{inside}", () => HasHatch ? new List<MenuChoice>() : new List<MenuChoice> { ClimbChoice() });
        }

        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>La carte en poche, la question se pose tout de suite : la mettre à l'abri, ou continuer.</summary>
    private void TakeFloorCard(DungeonSite floor, CardResource card)
    {
        _outing!.Find(card.Id);
        Note(NoteKind.Dungeon, $"Carte trouvée, étage {_outing.Depth} : {card.Name}");
        if (HasHatch)
        {
            OpenHatch(_outingHome!);
            return;
        }

        _choiceMenu.Open(floor.Data.Name, $"{floor.Data.Story}\n{StakeText()}", () => new List<MenuChoice> { ClimbChoice() });
    }

    /// <summary>Deux cartes des profondeurs qu'il n'a pas encore.</summary>
    private List<CardResource> FloorCards(Outing outing, SeededRandom random)
        => _outingHome!.Data.DeepCards.Where(c => !_progress.Collection.Contains(c.Id) && !outing.Cards.Contains(c.Id)).OrderBy(_ => random.Next(0, 1000)).Take(2).ToList();

    // ───────────────────────────── La fin ─────────────────────────────

    /// <summary>Remonté sur ses jambes : tout ce qu'on a trouvé est acquis.</summary>
    private void SettleOuting()
    {
        if (_changingFloor || _outing is not { } outing || _outingHome is not { } home)
        {
            return;
        }

        _outing = null;
        _outingHome = null;
        if (outing.Depth == 0)
        {
            string taken = Things(outing.Haul(_inventory.Items).Values.Sum());
            bool over = StateOf(home).EmptyAt is not null;
            Hud.Flash("DE L’AIR", $"{taken}, {Coins.Text(outing.CopperHaul(_purse.Copper))} : c’est à toi.{(over ? string.Empty : " Derrière, ils se réinstallent déjà.")}", 2.6);
            return;
        }

        OutingRecord before = RecordOf(home);
        _outingRecords[home.Data.Id] = before with { Deepest = System.Math.Max(before.Deepest, outing.Depth) };
        List<CardResource> learnt = outing.Cards.Where(_progress.TryAddToCollection).Select(id => _cardsById[id]).ToList();
        int items = outing.Haul(_inventory.Items).Values.Sum();
        string haul = $"{Things(items)}, {Coins.Text(outing.CopperHaul(_purse.Copper))}";
        Note(NoteKind.Dungeon, $"Expédition finie : étage {outing.Depth}, {haul}, {learnt.Count} carte(s)");
        Log.Info(LogCategory, $"Expédition {outing.Number} : remonté de l'étage {outing.Depth}, {haul}, cartes : {string.Join(", ", outing.Cards)}.");
        string next = NextGoal(outing.Haul(_inventory.Items).Keys.ToList());
        string cards = string.Concat(learnt.Select(c => $"\n[ SYSTÈME ]  Compétence acquise : {c.Name.ToUpperInvariant()}. À placer dans le deck au feu de camp."));
        _choiceMenu.Open("De l’air", $"Cette fois, c’est à toi : {haul}.{cards}{Clue(home, before, outing.Depth)}{next}", () => System.Array.Empty<MenuChoice>());
    }

    /// <summary>À quoi sert ce qu'on rapporte : l'arme ou la pièce de tenue la plus proche d'être faite.</summary>
    private string NextGoal(IReadOnlyCollection<string> found)
    {
        IEnumerable<Recipe> gear = Catalog.Recipes
            .Where(r => r.IsWeapon ? !_loadout.Owned.Contains(r.ResultId) : _itemsById.GetValueOrDefault(r.ResultId) is { } made && made.Gear != GearKind.None && !OwnsItem(made.Id))
            .Select(r => r.ToRecipe());
        if (_crafts.Nearest(gear, _inventory, found) is not { } goal)
        {
            return string.Empty;
        }

        string name = goal.Recipe.IsWeapon ? _weaponsById[goal.Recipe.ResultId].Name : ItemName(goal.Recipe.ResultId);
        return goal.Lacks is { } lacks ? $"\nProchain but : {name}. Il manque {ItemName(lacks)} ×{goal.Count}." : $"\nTu as de quoi fabriquer : {name}.";
    }

    /// <summary>L'ami remonte avec nous : il a gagné les mêmes cartes.</summary>
    private void ShareOutingCards()
    {
        if (!_changingFloor && _delver is not null && _outing is { Cards.Count: > 0 } outing)
        {
            TellGuest(new SpoilsMessage("REMONTÉS À DEUX", new Dictionary<string, int>(), 0, Cards: outing.Cards.ToList()));
        }
    }

    /// <summary>Assez bas, on trouve de quoi aller ailleurs : un autre donjon, avec sa règle à lui.</summary>
    private string Clue(DungeonSite home, OutingRecord before, int depth)
    {
        if (before.Deepest >= ClueDepth || depth < ClueDepth || SiteOf(home.Data.LeadsTo) is not { } other || _fog.Explored.Contains(other.Cell))
        {
            return string.Empty;
        }

        string told = other.Data.Hearsay.Replace("{lieu}", Heading(other.Cell, Grid.CellToWorld(VillageCell)));
        return !_rumors.Learn(new Rumor(RumorKind.Dungeon, other.Data.Id, told, other.Cell.Q, other.Cell.R), Today) ? string.Empty : $"\nEn bas, un plan griffonné : {other.Data.Name}. C’est sur ta carte.";
    }

    /// <summary>Tombé en bas : la moitié des trouvailles y reste, et les cartes avec.</summary>
    private void LoseHaul()
    {
        if (_outing is not { } outing)
        {
            return;
        }

        if (IsSecured)
        {
            outing.Secure(_inventory.Items, _purse.Copper);
        }

        int room = outing.Depth == 0 && _den is { } den ? den.Plan.Rooms.ToList().IndexOf(den.Plan.Rooms.MinBy(r => Vec2.Distance(r.Center, den.On(_foughtFrom)))!) : -1;
        (SortedDictionary<string, int> items, int copper) = outing.Lost(_inventory.Items, _purse.Copper, IsSafeBelow);
        foreach ((string id, int count) in items)
        {
            _inventory.TryRemove(id, count);
        }

        _purse.TrySpend(copper);
        var lost = new List<string>();
        if (items.Count > 0)
        {
            lost.Add(Things(items.Values.Sum()));
        }

        if (copper > 0)
        {
            lost.Add(Coins.Text(copper));
        }

        lost.AddRange(outing.Cards.Select(CardName));
        _leftBelow = null;
        if (lost.Count > 0 && _outingHome is { } home)
        {
            _outingRecords[home.Data.Id] = RecordOf(home) with { Bag = new LostBag(outing.Depth, new Dictionary<string, int>(items), copper, outing.Cards.ToList(), room) };
            _leftBelow = $"Resté en bas : {string.Join(", ", lost)}. Ton sac t’attend {FloorText(outing.Depth)}. Une nouvelle chute, et il est perdu.";
        }

        Note(NoteKind.Dungeon, $"Expédition perdue : étage {outing.Depth}, {string.Join(", ", lost)}");
        Log.Info(LogCategory, $"Tombé à l'étage {outing.Depth} : {string.Join(", ", lost)} perdus.");
        _outing = null;
        _outingHome = null;
    }

    /// <summary>L'équipement, les pièces rares et les objets d'une histoire ne se perdent jamais.</summary>
    private bool IsSafeBelow(string id)
        => _itemsById.GetValueOrDefault(id) is { } item && (item.Gear != GearKind.None || item.IsRare || _dungeonSites.Any(s => s.Data.Keepsake?.Id == id));

    /// <summary>Développement, « --show=hatch[:menu] » : au bord de la trappe, dans la salle du maître déjà vidée ; « floor:Dark » : à l'étage 1 (« :end » : au fond) ; « floor:Dark:bag » : devant le sac perdu ; « floor:Heat:forges:fight » : en plein combat, dans le donjon nommé ; « floor:Crowd:guard » : devant le coffre de l'étage 3 (« :climb » : puis remonté).</summary>
    private async Task ShowOuting(string[] scene)
    {
        DungeonSite site = scene.Select(SiteOf).FirstOrDefault(s => s is not null) ?? _dungeonSites.First(IsDeep);
        StandOn(site.Cell);
        Refreshed();
        _crewOverride = false;
        EnterDungeon(site);
        if (scene[0] == "floor")
        {
            if (scene.Contains("bag"))
            {
                _outingRecords[site.Data.Id] = new OutingRecord(1, 0, new LostBag(1, new Dictionary<string, int> { ["travel_ration"] = 2 }, 30, new List<string>()));
            }

            GoDeeper(site, System.Enum.Parse<OutingWay>(scene.ElementAtOrDefault(1) ?? "Crowd"));
            if (scene.Contains("fight"))
            {
                FightRoom(_guards[0].Man, surprise: true);
                return;
            }

            if (scene.ElementAtOrDefault(2) is "guard" or "climb")
            {
                GoDeeper(site, OutingWay.Water);
                GoDeeper(site, OutingWay.Dark);
                _hoard = Outings.Hoard(5, OutingWay.Dark);
                _heroView.SnapTo(_den!.At(_den.Plan.Chest + new Vec2(-1.2f, 1.2f)));
                CameraRig.SnapTo(_heroView.GlobalPosition);
                await Frames(4);
                OpenDungeonChest(_dungeon!);
                if (scene[2] == "climb")
                {
                    TakeFloorCard(_dungeon!, FloorCards(_outing!, Draw.For(Seed, "show"))[0]);
                    _choiceMenu.Close();
                    LeaveDen();
                }

                return;
            }

            if (scene.Contains("bag"))
            {
                _guards.ForEach(g => g.Man.View.QueueFree());
                _guards.Clear();
                _heroView.SnapTo(_den!.At(_den.Plan.Rooms[^1].Center + new Vec2(0.9f, 1.2f)));
                CameraRig.SnapTo(_heroView.GlobalPosition);
                return;
            }

            if (scene.ElementAtOrDefault(2) is not "end")
            {
                return;
            }
        }

        _guards.ForEach(g => g.Man.View.QueueFree());
        _guards.Clear();
        _denCleared = true;
        _hoard = 0;
        _heroView.SnapTo(_den!.At(_den.Plan.Hatch + new Vec2(0.4f, 1.5f)));
        _heroView.FaceNow(_den.At(_den.Plan.Hatch));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        await Frames(4);
        if (scene.Contains("menu"))
        {
            OpenHatch(site);
        }
    }
}
