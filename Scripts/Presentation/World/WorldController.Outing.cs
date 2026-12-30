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
/// L'expédition (demande de l'auteur du 30/12/2026, essai sur les Caves du Vieux-Moulin) : sous le maître, une trappe ; en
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

    private const string ClueSite = "carriere";

    /// <summary>La sortie en cours, dans un donjon qui a des étages.</summary>
    private Outing? _outing;
    private DungeonSite? _outingHome;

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
        if (!OnAFloor && IsDeep(site))
        {
            _outingHome = site;
            _outing = new Outing(RecordOf(site).Count + 1, _inventory.Items, _purse.Copper);
        }
    }

    // ───────────────────────────── La trappe ─────────────────────────────

    private bool HasHatch => _outing is { } outing && _outingHome is { } home && outing.Depth < home.Data.Below.Count;

    private int DepthNow => _outing?.Depth ?? 0;

    private Offer? HatchOffer(DenView den, Vector3 hero)
        => HasHatch && _denCleared && _hoard == 0 && den.Hatch is { } hatch && Vec2.Distance(den.On(hero), den.Plan.Hatch) < HatchReach
            ? new Offer("ouvrir la trappe", () => OpenHatch(_outingHome!), ContourKind.Use, hatch)
            : null;

    /// <param name="home">Le donjon ; on peut l'ouvrir du porche, quand on connaît le chemin.</param>
    private void OpenHatch(DungeonSite home)
    {
        StopWalking();
        _choiceMenu.Open("La trappe", $"{(OnAFloor ? "Deux passages descendent." : "Sous la paille, une trappe. En dessous, deux passages, et un courant d’air qui sent la farine.")}\n{StakeText()}", () => HatchChoices(home).ToList(), leave: "ATTENDRE");
    }

    /// <summary>Remonter d'abord : c'est le choix qu'on oublie.</summary>
    private IEnumerable<MenuChoice> HatchChoices(DungeonSite home)
    {
        if (OnAFloor)
        {
            yield return ClimbChoice();
        }

        (OutingWay left, OutingWay right) = Outings.Ways(Seed, home.Data.Id, _outing?.Number ?? RecordOf(home).Count + 1, DepthNow + 1);
        foreach (OutingWay way in new[] { left, right })
        {
            (string label, string hint) = way switch
            {
                OutingWay.Dark => ("DESCENDRE DANS LE NOIR", "On y voit à deux cases. Personne n’a pu fouiller avant toi : pièces rares."),
                OutingWay.Water => ("DESCENDRE LES PIEDS DANS L’EAU", "Elle monte pendant qu’on se bat. Elle a charrié plein de choses."),
                _ => ("DESCENDRE LÀ OÙ ÇA GROUILLE", "Du monde dans chaque salle. Et tous les poches pleines."),
            };
            yield return new MenuChoice(label, () =>
            {
                _choiceMenu.Close();
                _ = ThroughTheDoor(() => GoDeeper(home, way));
                return null;
            }, _stamina.CanEngage, hint);
        }
    }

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

        outing.GoDown(way);
        var floor = (DungeonResource)home.Data.Below[outing.Depth - 1].Duplicate();
        floor.Id = Outings.FloorId(home.Data.Id, outing.Number, outing.Depth, way);
        floor.Style = Outings.StyleOf(way);
        EnterDungeon(new DungeonSite(floor, home.Cell, home.At));
    }

    /// <summary>Depuis le porche, quand on connaît déjà le chemin : la trappe est ouverte pour de bon.</summary>
    private IEnumerable<MenuChoice> ShortcutChoices(DungeonSite site)
    {
        if (!IsDeep(site) || RecordOf(site) is not { Count: > 0 } known)
        {
            yield break;
        }

        yield return new MenuChoice(known.Deepest > 0 ? $"LA TRAPPE  ·  RECORD : ÉTAGE {known.Deepest}" : "LA TRAPPE", () =>
        {
            OpenHatch(site);
            return null;
        }, _stamina.CanEngage, "Droit aux étages du dessous : ils changent à chaque sortie. Si tu tombes, la moitié du butin y reste.");
    }

    // ───────────────────────────── Un étage ─────────────────────────────

    private static List<DenSide> FloorSides(int depth) => Outings.HasEmbers(depth) ? new List<DenSide> { new(1, DenSideKind.Rest) } : new List<DenSide>();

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

        (copper, found) = ShareChest(floor.Data.Name.ToUpperInvariant(), copper, found, random);
        Game.Instance.Audio.Play(Sfx.Coins);
        NoteRares(found.Keys);
        string loot = string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper)));
        Log.Info(LogCategory, $"Coffre de l'étage {outing.Depth} : {loot}.");
        List<CardResource> cards = floor.Data.Master is null ? new List<CardResource>() : FloorCards(outing, random);
        string inside = $"Dans le coffre : {loot}.{RareText(found.Keys)}";
        if (cards.Count > 0)
        {
            _choiceMenu.Open(floor.Data.Name, inside, () => cards.Select(card => new MenuChoice(card.Name.ToUpperInvariant(), () =>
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
            return;
        }

        OutingRecord before = RecordOf(home);
        _outingRecords[home.Data.Id] = before with { Deepest = System.Math.Max(before.Deepest, outing.Depth) };
        List<CardResource> learnt = outing.Cards.Where(_progress.TryAddToCollection).Select(id => _cardsById[id]).ToList();
        int items = outing.Haul(_inventory.Items).Values.Sum();
        string haul = $"{Things(items)}, {Coins.Text(outing.CopperHaul(_purse.Copper))}";
        Note(NoteKind.Dungeon, $"Expédition finie : étage {outing.Depth}, {haul}, {learnt.Count} carte(s)");
        Log.Info(LogCategory, $"Expédition {outing.Number} : remonté de l'étage {outing.Depth}, {haul}, cartes : {string.Join(", ", outing.Cards)}.");
        string cards = string.Concat(learnt.Select(c => $"\n[ SYSTÈME ]  Compétence acquise : {c.Name.ToUpperInvariant()}. À placer dans le deck au feu de camp."));
        _choiceMenu.Open("De l’air", $"Cette fois, c’est à toi : {haul}.{cards}{Clue(before, outing.Depth)}", () => System.Array.Empty<MenuChoice>());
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
    private string Clue(OutingRecord before, int depth)
    {
        if (before.Deepest >= ClueDepth || depth < ClueDepth || SiteOf(ClueSite) is not { } other || _fog.Explored.Contains(other.Cell))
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
        _leftBelow = lost.Count > 0 ? $"Resté en bas : {string.Join(", ", lost)}." : null;
        Note(NoteKind.Dungeon, $"Expédition perdue : étage {outing.Depth}, {string.Join(", ", lost)}");
        Log.Info(LogCategory, $"Tombé à l'étage {outing.Depth} : {string.Join(", ", lost)} perdus.");
        _outing = null;
        _outingHome = null;
    }

    /// <summary>L'équipement, les pièces rares et les objets d'une histoire ne se perdent jamais.</summary>
    private bool IsSafeBelow(string id)
        => _itemsById.GetValueOrDefault(id) is { } item && (item.Gear != GearKind.None || item.IsRare || _dungeonSites.Any(s => s.Data.Keepsake?.Id == id));

    /// <summary>Développement, « --show=hatch[:menu] » : au bord de la trappe, dans la salle du maître déjà vidée ; « floor:Dark » : à l'étage 1 (« :end » : au fond) ; « floor:Crowd:guard » : devant le coffre de l'étage 3 (« :climb » : puis remonté).</summary>
    private async Task ShowOuting(string[] scene)
    {
        DungeonSite site = _dungeonSites.First(IsDeep);
        StandOn(site.Cell);
        Refreshed();
        _crewOverride = false;
        EnterDungeon(site);
        if (scene[0] == "floor")
        {
            GoDeeper(site, System.Enum.Parse<OutingWay>(scene.ElementAtOrDefault(1) ?? "Crowd"));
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
