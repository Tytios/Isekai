using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Les passages de côté d'un donjon (demande de l'auteur du 26/12/2026) : un coffre gardé, quelqu'un de blessé, un feu
/// tiède, une fissure qui mène dans le dos du maître. Certains sont une seconde route, d'autres un cul-de-sac. Où ils s'ouvrent et ce qu'ils cachent est dans
/// <see cref="Dungeons.Sides"/> ; ce qu'on y a fait est dans l'état du donjon.
/// </summary>
public partial class WorldController
{
    private const float NookReach = 2.4f;

    /// <summary>Part des PV et de l'endurance qu'on retrouve près des braises.</summary>
    private const float EmberRest = 0.4f;

    /// <summary>Points de guilde pour un blessé secouru.</summary>
    private const int MercyPoints = 10;

    /// <summary>L'identifiant réseau du blessé, après ceux du groupe rencontré en bas.</summary>
    private const int StrayNetId = CrewNetIds + 500;

    /// <summary>Le blessé d'un recoin, et de quel aventurier il a l'allure.</summary>
    private (UnitView View, AdventurerResource Data)? _stray;

    private static bool IsNook(DenView den, DenRoom room) => den.Plan.Nooks.Any(n => n.Room == room);

    /// <summary>Peuple les recoins, une fois le souterrain creusé.</summary>
    private void FillNooks(DungeonSite site, DenView den, int level)
    {
        DungeonState state = StateOf(site);
        foreach (DenNook nook in den.Plan.Nooks)
        {
            for (int k = 0; k < nook.Room.Guards.Count; k++)
            {
                MonsterResource who = site.Data.Dwellers[Draw.For(Seed, "keeper-" + site.Data.Id, state.Times, nook.Index, k).Next(0, site.Data.Dwellers.Count)];
                WorldMonster keeper = Dweller(who, level + (k == 0 ? 1 : 0));
                keeper.Toughness = site.Data.DwellerToughness * KeeperToughness(k);
                keeper.Hp = keeper.MaxHp;
                _guards.Add((keeper, nook.Room, nook.Room.Guards[k]));
                TakePost(keeper, nook.Room.Guards[k]);
            }

            if (nook.Side.Kind == DenSideKind.Wounded && !state.IsSpent(nook.Index))
            {
                LayDown(site, den, nook, state.Times);
            }
        }
    }

    /// <summary>Ceux qui gardent un coffre l'ont mérité : le premier est plus coriace que les autres (mesuré par « --balance=dungeon »).</summary>
    private static float KeeperToughness(int rank) => rank == 0 ? 1.35f : 0.9f;

    private void LayDown(DungeonSite site, DenView den, DenNook nook, int times)
    {
        List<AdventurerResource> faces = Parties.SelectMany(p => p.Members).Where(m => m.Visual is not null && _crew?.Members.Any(c => c.Data.Id == m.Id) != true).ToList();
        if (faces.Count == 0)
        {
            return;
        }

        AdventurerResource who = faces[Draw.For(Seed, "stray-" + site.Data.Id, times).Next(0, faces.Count)];
        UnitView view = UnitView.Create(who.Visual!, "Wounded");
        AddChild(view);
        den.Seat(nook.Spot);
        view.SnapTo(den.At(nook.Spot));
        view.FaceNow(den.At(nook.Room.Center));
        view.Posture = "Sit_Doze";
        _stray = (view, who);
    }

    private void ClearStray()
    {
        _stray?.View.QueueFree();
        _stray = null;
    }

    /// <summary>Un recoin n'a plus de gardien. Il ne compte ni dans les salles du donjon, ni dans sa population.</summary>
    private void NookEmptied(DungeonSite site, DenView den, DenRoom room)
    {
        DenNook nook = den.Plan.Nooks.First(n => n.Room == room);
        if (nook.Side.Guards > 0)
        {
            _living?.Depths.Unguard(LandOf(site), nook.Index);
        }
    }

    /// <summary>Ce qu'on peut faire dans le recoin où l'on se trouve.</summary>
    private Offer? NookOffer(DenView den, Vector3 hero)
    {
        if (CrawlOffer(den, hero) is { } crawl)
        {
            return crawl;
        }

        if (_dungeon is not { } site || den.Plan.Nooks.FirstOrDefault(n => Vec2.Distance(n.Spot, den.On(hero)) <= NookReach) is not { } nook
            || StateOf(site).IsSpent(nook.Index) || _guards.Any(g => g.Room == nook.Room))
        {
            return null;
        }

        return nook.Side.Kind switch
        {
            DenSideKind.Cache when den.PropAt(nook.Spot) is { } chest => new Offer("ouvrir le coffre", () => OpenCache(site, nook), ContourKind.Collect, chest),
            DenSideKind.Wounded when _stray is { } stray => new Offer("parler à la personne blessée", () => OpenStray(site, nook, stray.View), ContourKind.Use, stray.View),
            DenSideKind.Rest when den.PropAt(nook.Spot) is { } embers => new Offer("s'approcher des braises", () => OpenEmbers(site, nook), ContourKind.Use, embers),
            _ => null,
        };
    }

    // ───────────────────────────── La fissure ─────────────────────────────

    /// <summary>Elle se prend dans les deux sens, autant de fois qu'on veut, et chacun pour soi quand on est deux.</summary>
    private Offer? CrawlOffer(DenView den, Vector3 hero)
    {
        Vec2 at = den.On(hero);
        foreach (DenNook nook in den.Plan.Nooks.Where(n => n.Side.Kind == DenSideKind.Crawl && n.FarHole != default))
        {
            foreach ((Vec2 hole, Vec2 exit) in new[] { (nook.Spot, nook.FarSpot), (nook.FarHole, nook.Spot + (Vec2.Normalize(nook.Room.Center - nook.Spot) * 1.2f)) })
            {
                if (Vec2.Distance(at, hole) < 1.7f && den.PropAt(hole) is { } crack)
                {
                    return new Offer("te glisser dans la fissure", () => _ = ThroughTheDoor(() => Squeeze(den, exit, nook)), ContourKind.Use, crack);
                }
            }
        }

        return null;
    }

    private void Squeeze(DenView den, Vec2 exit, DenNook nook)
    {
        StopWalking();
        _heroView.SnapTo(den.At(exit));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        if (_crewJoined && _crew is { } crew)
        {
            crew.Members.ForEach(m => m.View.SnapTo(den.At(exit)));
        }

        Note(NoteKind.Dungeon, "Détour : fissure");
        Log.Info(LogCategory, "Par la fissure, jusqu'à l'antre ou retour.");
    }

    // ───────────────────────────── Le coffre ─────────────────────────────

    private void OpenCache(DungeonSite site, DenNook nook)
    {
        StopWalking();
        DungeonState state = StateOf(site);
        _living?.Depths.Spend(LandOf(site), nook.Index);
        SeededRandom random = Draw.For(Seed, "cache-" + site.Data.Id, state.Times);
        var found = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        foreach ((string id, int count) in Loot.RollTable(_ruinDrops, new Inventory(), random))
        {
            found[id] = count;
        }

        List<ItemResource> rares = MissingRares().ToList();
        if (rares.Count > 0 && random.Next(0, 100) < (OnAFloor ? Outings.RareChance(_outing!.Way) : Dungeons.RareChance))
        {
            found[rares[random.Next(0, rares.Count)].Id] = 1;
        }

        bool shared = _delver is not null;
        (int copper, SortedDictionary<string, int> mine) = ShareChest("UN COFFRE À L'ÉCART", Dungeons.Cache(site.Data.Level + Dungeons.Hardening(state.Times)) / (OnAFloor ? 2 : 1), found, random);
        Game.Instance.Audio.Play(Sfx.Coins);
        string loot = string.Join(", ", mine.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper)));
        Log.Info(LogCategory, $"Coffre à l'écart de {site.Data.Id} : {loot}.");
        Note(NoteKind.Dungeon, "Détour : coffre à l'écart ouvert");
        NoteRares(mine.Keys);
        _choiceMenu.Open("Un coffre à l'écart", $"Personne n'avait prévu que tu tournerais là.\n{(shared ? "Ta part" : "Dedans")} : {loot}.{RareText(mine.Keys)}", () => System.Array.Empty<MenuChoice>(), "banner_choice");
        RefreshExplorationHud();
        SaveNow();
    }

    private void NoteRares(IEnumerable<string> found)
    {
        foreach (ItemResource piece in found.Select(id => _itemsById.GetValueOrDefault(id)).OfType<ItemResource>().Where(i => i.IsRare))
        {
            Note(NoteKind.Rare, piece.Name);
        }
    }

    private bool OwnsItem(string id) => _inventory.Count(id) > 0 || _outfit.Worn.Values.Contains(id);

    /// <summary>Les pièces rares qu'il n'a pas encore, sauf celles qui l'attendent dans le coffre d'un maître.</summary>
    private IEnumerable<ItemResource> MissingRares()
    {
        HashSet<string> waiting = _dungeonSites.Where(s => s.Data.RarePiece is not null && StateOf(s) is { Times: 0, Looted: false }).Select(s => s.Data.RarePiece!.Id).ToHashSet();
        // Ce que gardent les grandes bêtes ne se trouve que chez elles.
        waiting.UnionWith(Catalog.Greats.Select(g => g.RarePiece?.Id).OfType<string>());
        return Catalog.Items.Where(i => i.IsRare && !waiting.Contains(i.Id) && !OwnsItem(i.Id));
    }

    /// <summary>Une pièce rare ne se noie pas dans une liste : on dit ce qu'elle fait.</summary>
    private string RareText(IEnumerable<string> found)
        => string.Concat(found.Select(id => _itemsById.GetValueOrDefault(id)).OfType<ItemResource>().Where(i => i.IsRare).Select(i => $"\n{i.Name}, pièce rare. {ItemText.Knack(i)}."));

    // ───────────────────────────── Le blessé ─────────────────────────────

    private void OpenStray(DungeonSite site, DenNook nook, UnitView view)
    {
        StopWalking();
        view.FaceTowards(_heroView.GlobalPosition);
        int level = site.Data.Level;
        int thanks = 8 + (3 * level), purse = 18 + (7 * level);
        _choiceMenu.Open("Quelqu'un de blessé", "« Ils sont partis en croyant que c'était fait. J'ai trouvé l'idée bonne, alors je n'ai plus bougé. »", () =>
        {
            bool dressing = _itemsById.Values.Any(i => i.IsDressing && _inventory.Count(i.Id) > 0);
            bool spent = StateOf(site).IsSpent(nook.Index);
            return spent ? System.Array.Empty<MenuChoice>() : new List<MenuChoice>
            {
                new("PANSER SA BLESSURE  ·  1 BANDAGE", () => Tend(site, nook, thanks), dressing, dressing ? "La guilde en entendra parler, en bien." : "Il te faudrait un bandage."),
                new("PRENDRE SA BOURSE", () => Rob(site, nook, purse), true, $"{Coins.Text(purse)}. Les gens parlent, même blessés."),
            };
        }, "banner_choice");
    }

    private string Tend(DungeonSite site, DenNook nook, int thanks)
    {
        if (_itemsById.Values.FirstOrDefault(i => i.IsDressing && _inventory.Count(i.Id) > 0) is not { } dressing || !_inventory.TryRemove(dressing.Id, 1))
        {
            return "Tu n'as plus de bandage.";
        }

        _living?.Depths.Spend(LandOf(site), nook.Index);
        _purse.Earn(thanks);
        _guild.AddRankPoints(MercyPoints);
        RememberDeed(DeedKind.TendedWounded, site.Data.Name);
        Game.Instance.Audio.Play(Sfx.Bandage);
        Note(NoteKind.Dungeon, "Détour : blessé secouru");
        Log.Info(LogCategory, $"{site.Data.Id} : un blessé secouru.");
        RefreshExplorationHud();
        SaveNow();
        string advice = _guards.Any(g => g.Man.IsMaster)
            ? $"« Un conseil contre {site.Data.MasterName} : quand le sol s'éclaire, ne reste pas dessus. Moi, j'ai voulu voir. »"
            : "« Tu as déjà nettoyé le fond ? Alors je vais remonter en marchant. Lentement, mais en marchant. »";
        return $"{advice}\nTu reçois {Coins.Text(thanks)}.";
    }

    private string Rob(DungeonSite site, DenNook nook, int purse)
    {
        _living?.Depths.Spend(LandOf(site), nook.Index);
        _purse.Earn(purse);
        RememberDeed(DeedKind.RobbedWounded, site.Data.Name);
        Game.Instance.Audio.Play(Sfx.Coins);
        Note(NoteKind.Dungeon, "Détour : blessé dépouillé");
        Log.Info(LogCategory, $"{site.Data.Id} : un blessé dépouillé.");
        RefreshExplorationHud();
        SaveNow();
        return $"« D'accord. Je me souviendrai de tes bottes. »\nTu prends {Coins.Text(purse)}.";
    }

    // ───────────────────────────── Les braises ─────────────────────────────

    private void OpenEmbers(DungeonSite site, DenNook nook)
    {
        StopWalking();
        _choiceMenu.Open("Un feu presque mort", "Les braises sont encore rouges. Quelqu'un s'est assis là, et n'a pas pris la peine de les éteindre.", () => new List<MenuChoice>
        {
            new("SOUFFLER UN MOMENT", () =>
            {
                Rest(site, nook);
                return null;
            }, true, $"Rend {EmberRest * 100:0} % des PV et de l'endurance. Une fois sur {Dungeons.RestDanger}, le propriétaire revient."),
        }, "banner_choice");
    }

    private void Rest(DungeonSite site, DenNook nook)
    {
        DungeonState state = StateOf(site);
        _living?.Depths.Spend(LandOf(site), nook.Index);
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + Mathf.RoundToInt(MaxHeroHp * EmberRest));
        _stamina.Recover(Mathf.RoundToInt(_stamina.Max * EmberRest));
        RefreshExplorationHud();
        _choiceMenu.Close();
        bool found = _emberOverride ?? Draw.For(Seed, "embers-" + site.Data.Id, state.Times).Next(0, Dungeons.RestDanger) == 0;
        Note(NoteKind.Dungeon, $"Détour : repos{(found ? ", dérangé" : string.Empty)}");
        Log.Info(LogCategory, $"{site.Data.Id} : repos près des braises{(found ? ", et de la visite" : string.Empty)}.");
        if (!found || _den is not { } den)
        {
            Hud.Flash("TU SOUFFLES UN PEU", "Rien ne bouge. Les braises finissent de s'éteindre.", 2.4);
            SaveNow();
            return;
        }

        // Celui qui avait fait ce feu : seul, et de mauvaise humeur.
        WorldMonster owner = Dweller(site.Data.Dwellers[0], site.Data.Level + Dungeons.Hardening(state.Times));
        owner.Toughness = site.Data.DwellerToughness;
        owner.Hp = owner.MaxHp;
        var post = new DenPost(nook.Room.Center, nook.Yaw, DenTask.Idle);
        _guards.Add((owner, nook.Room, post));
        TakePost(owner, post);
        SaveNow();
        FightRoom(owner, surprise: false);
    }

    /// <summary>Tests : le propriétaire du feu revient (vrai), reste au loin (faux), ou le hasard.</summary>
    private bool? _emberOverride;
}
