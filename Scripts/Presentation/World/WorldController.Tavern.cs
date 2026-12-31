using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Ce qu'on vient faire à la taverne (notes de conception §10.5.2) : délier les langues, jouer au Treize,
/// se mêler d'une bagarre, manger chaud.
/// </summary>
public partial class WorldController
{
    /// <summary>Une chope, en pièces de cuivre.</summary>
    private const int MugPrice = 1;

    private const int BetPrice = 3;

    /// <summary>Mises possibles au Treize, en cuivre : de quoi s'amuser, pas de quoi se ruiner.</summary>
    private static readonly int[] Stakes = { 1, 3, 5 };

    private RumorBook _rumors = new();
    private MealSave? _meal;

    /// <summary>Pari en cours sur l'un des deux bagarreurs.</summary>
    private int? _betOn;

    /// <summary>Le combat en cours se joue aux poings, derrière la taverne.</summary>
    private bool _fistFight;

    private readonly Dictionary<(int Village, int Table), int> _treatedTables = new();

    /// <summary>Tenue et repas : ce qui s'ajoute au héros en combat.</summary>
    private GearStats HeroStats => ActiveMeal is { } meal ? _outfit.Stats + meal.ToMeal().Stats : _outfit.Stats;

    private MealResource? ActiveMeal => _meal is { } eaten && eaten.Lasts(PlaySeconds) ? _settlements.SelectMany(s => (s.Data.Tavern?.Meals ?? new()).Concat(s.Data.Festivals.SelectMany(f => f.Dishes))).FirstOrDefault(m => m.Id == eaten.Id) : null;

    // ───────────────────────────── Aux tables ─────────────────────────────

    /// <summary>Les tablées et la bagarre du moment, comme interactions.</summary>
    private IEnumerable<TownInteraction> TavernLife(TavernView room)
    {
        if (room != Tavern || room.Crowd.IsBrawling)
        {
            return room == Tavern && room.Crowd.CanStepIn
                ? new[] { new TownInteraction("brawl", TownInteractionKind.Brawl, "te mêler de la bagarre", room.Flat(room.Crowd.FightAt), 3.4f) }
                : Enumerable.Empty<TownInteraction>();
        }

        return room.Crowd.Parties.Select(p => new TownInteraction($"table:{p.Table}", TownInteractionKind.Table, p.Local ? "t'asseoir avec les habitués" : "t'asseoir avec les voyageurs", room.Flat(p.At), 2.3f));
    }

    private Node3D? TavernModel(string id)
        => id == "brawl" ? Tavern?.Crowd.Fighters.FirstOrDefault()
            : id.StartsWith("table:", System.StringComparison.Ordinal) ? Tavern?.Crowd.Parties.FirstOrDefault(p => $"table:{p.Table}" == id)?.Speaker : null;

    private void OpenTable(string id)
    {
        if (Tavern is not { } tavern || _here is not { } here || tavern.Crowd.Parties.FirstOrDefault(p => $"table:{p.Table}" == id) is not { } party)
        {
            return;
        }

        party.Speaker.FaceTowards(party.At);
        _heroView.FaceTowards(party.At);
        int round = MugPrice * party.Size;
        string greeting = party.Local
            ? here.Standing >= 0 ? "« Pousse-toi, fais une place à la jeunesse. »" : "Les voix baissent quand tu approches."
            : "« Assieds-toi, si tu as des histoires. Ou de quoi payer. »";
        _choiceMenu.Open(party.Local ? "Une tablée d'habitués" : "Des voyageurs", greeting, () =>
        {
            int today = Today;
            bool told = _treatedTables.GetValueOrDefault((here.Index, party.Table), -1) == today;
            var choices = new List<MenuChoice>
            {
                new($"UNE TOURNÉE  ·  {Coins.Text(round).ToUpperInvariant()}", () => BuyRound(party, round), !told && _purse.Copper >= round,
                    told ? "Cette table t'a dit ce qu'elle savait. Reviens demain, ou change de table." : "Une chope pour chacun, du jus de pomme pour toi. Ce qu'on t'apprend est vrai, et va sur ta carte."),
            };
            if (party.Local && _diceMenu is not null)
            {
                int left = ThirteenGame.GamesPerDay - (here.DiceDay == today ? here.DiceGames : 0);
                choices.AddRange(Stakes.Select(stake => new MenuChoice($"JOUER  ·  {Coins.Text(stake).ToUpperInvariant()}", () =>
                {
                    PlayThirteen(stake);
                    return null;
                }, left > 0 && _purse.Copper >= stake, left > 0 ? $"Le Treize : au plus près de 13 sans le dépasser. Encore {left} partie(s) aujourd'hui." : "« On arrête là pour ce soir. Va dormir. »")));
            }

            return choices;
        }, "banner_village", aside: true);
    }

    /// <summary>Une tournée contre un renseignement ; s'il n'y a rien à apprendre, on ne prend pas l'argent.</summary>
    private string BuyRound(TableParty party, int price)
    {
        List<Rumor> facts = Facts().ToList();
        if (!_rumors.HasMore(facts))
        {
            return Pick(Catalog.Talk?.Nothing) ?? "« Rien de neuf. Garde tes pièces. »";
        }

        if (_here is not { } here || !_purse.TrySpend(price))
        {
            return "« Reviens quand ta bourse sera plus lourde. »";
        }

        int today = Today;
        _treatedTables[(here.Index, party.Table)] = today;
        Tavern!.Crowd.Treat(party.Table);
        Game.Instance.Audio.Play(Sfx.Coins, -6f);
        Rumor heard = _rumors.Hear(facts, today, Draw.For(Seed, "rumor", here.Index, party.Table, today))!;
        if (heard.Kind == RumorKind.Village && _settlements.FirstOrDefault(s => s.Data.Id == heard.Subject) is { } village)
        {
            Discover(village);
        }

        Log.Info(LogCategory, $"Rumeur : {heard.Kind} {heard.Subject}.");
        RefreshExplorationHud();
        SaveNow();
        return heard.Text + (heard.Cell is null ? string.Empty : $"\n(Noté sur ta carte : {InputActions.KeyOf(InputActions.WorldMap)}.)");
    }

    /// <summary>Tout ce qui est vrai en ce moment, et que quelqu'un pourrait raconter.</summary>
    private IEnumerable<Rumor> Facts()
    {
        if (Catalog.Talk is not { } talk)
        {
            yield break;
        }

        string Tell(string[] ways, HexCoord cell) => (Pick(ways) ?? string.Empty).Replace("{lieu}", Heading(cell, Grid.CellToWorld(VillageCell)));

        foreach (HexCoord ruin in _ruins.Where(r => StateOf(r) != RuinState.Searched))
        {
            yield return new Rumor(RumorKind.Ruin, $"{ruin.Q},{ruin.R}", Tell(talk.Ruin, ruin), ruin.Q, ruin.R);
        }

        foreach (DungeonSite site in _dungeonSites.Where(d => !_fog.Explored.Contains(d.Cell)))
        {
            yield return new Rumor(RumorKind.Dungeon, site.Data.Id, Tell(new[] { site.Data.Hearsay }, site.Cell), site.Cell.Q, site.Cell.R);
        }

        // Les bêtes qui sortent du lot : vétérans et chefs de zone.
        foreach (WorldMonster monster in _monsters.Where(m => m.IsAlpha || (m.Herd is not null && m.Data.IsBoss)).OrderBy(m => m.Home.DistanceTo(VillageCell)).Take(4))
        {
            yield return new Rumor(RumorKind.Monster, monster.LairKey, Tell(talk.Monster, monster.Home).Replace("{nom}", monster.DisplayName).Replace("{niveau}", $"{monster.Level}"), monster.Home.Q, monster.Home.R);
        }

        foreach (Rumor great in GreatFacts().Concat(RivalFacts()))
        {
            yield return great;
        }

        foreach (Rumor name in FugitiveFacts(talk))
        {
            yield return name;
        }

        foreach (WorldParty party in _parties.Where(p => p.RemotePeer is null && !p.Busy && IsHurt(p)))
        {
            yield return new Rumor(RumorKind.Party, party.Data.Name, Tell(talk.Party, party.Cell).Replace("{nom}", party.Data.Name), party.Cell.Q, party.Cell.R);
        }

        foreach (Settlement village in _settlements.Where(s => !s.Known && s.Data.Hearsay.Length > 0))
        {
            yield return new Rumor(RumorKind.Village, village.Data.Id, village.Data.Hearsay.Replace("{lieu}", Heading(village.Cell, Grid.CellToWorld(VillageCell))), village.Cell.Q, village.Cell.R);
        }
    }

    private string? Pick(string[]? lines) => lines is { Length: > 0 } ? lines[_talkRandom.Next(0, lines.Length)] : null;

    private static bool IsHurt(WorldParty party) => party.Members.Any(m => m.Hp * 2 < m.Data.MaxHp);

    /// <summary>Les rumeurs périmées disparaissent de la carte.</summary>
    private void PruneRumors() => _rumors.Prune(Today, r => r.Kind switch
    {
        RumorKind.Ruin => r.Cell is { } cell && _exploredRuins.Contains(cell),
        RumorKind.Dungeon => r.Cell is { } gate && _fog.Explored.Contains(gate),
        RumorKind.Village => _settlements.Any(s => s.Data.Id == r.Subject && s.Visited),
        RumorKind.Monster => IsStaleGreatRumor(r) || IsStaleRivalRumor(r) || r.Subject.StartsWith("evade-", System.StringComparison.Ordinal) && _fugitives.Find(r.Subject) is null,
        RumorKind.Party => _parties.FirstOrDefault(p => p.Data.Name == r.Subject) is not { } party || !IsHurt(party),
        _ => false,
    });

    /// <summary>Ce que les rumeurs ajoutent à la carte.</summary>
    private IEnumerable<(HexCoord Cell, string Name, MapSign Sign)> RumorsOnMap()
    {
        PruneRumors();
        foreach (Rumor rumor in _rumors.Known)
        {
            if (rumor.Cell is { } cell && rumor.Kind is RumorKind.Ruin or RumorKind.Monster or RumorKind.Party or RumorKind.Dungeon)
            {
                yield return rumor.Kind switch
                {
                    RumorKind.Monster => (rumor.Cell!.Value, "on y a vu une bête", MapSign.Beast),
                    RumorKind.Party => (rumor.Cell!.Value, rumor.Subject, MapSign.Wounded),
                    RumorKind.Dungeon => (rumor.Cell!.Value, _dungeonSites.FirstOrDefault(d => d.Data.Id == rumor.Subject)?.Data.Name ?? string.Empty, MapSign.Dungeon),
                    _ => (rumor.Cell!.Value, "ruines, dit-on", MapSign.Ruin),
                };
            }
        }
    }

    /// <summary>Un bandage donné à un groupe blessé : ils s'en souviendront, et d'autres aussi.</summary>
    private string TendParty(WorldParty party)
    {
        if (_itemsById.Values.FirstOrDefault(i => i.IsDressing && _inventory.Count(i.Id) > 0) is not { } dressing || !_inventory.TryRemove(dressing.Id, 1))
        {
            return "Tu n'as plus de bandage.";
        }

        foreach (PartyMember member in party.Members)
        {
            member.Hp = System.Math.Min(member.Data.MaxHp, member.Hp + (member.Data.MaxHp / 2) + 1);
        }

        Game.Instance.Audio.Play(Sfx.Equip);
        ShiftMood(party, 2);
        _living?.Companies.Live(party.Data.Name, Isekai.Simulation.Living.CompanyDeed.Tended, Today);
        RememberDeed(DeedKind.HelpedParty, party.Data.Name);
        SaveNow();
        return "« On ne l'oubliera pas. Vraiment. »";
    }

    // ───────────────────────────── Le Treize ─────────────────────────────

    private void PlayThirteen(int stake)
    {
        int today = Today;
        if (_here is not { } here || _diceMenu is null || !_purse.TrySpend(stake))
        {
            return;
        }

        if (here.DiceDay != today)
        {
            here.DiceDay = today;
            here.DiceGames = 0;
        }

        here.DiceGames++;
        // La mise est partie et la partie comptée avant le premier dé : quitter ne la rend pas.
        SaveNow();
        var game = new ThirteenGame(Draw.For(Seed, "thirteen", here.Index, today, here.DiceGames));
        bool More() => here.DiceGames < ThirteenGame.GamesPerDay && _purse.Copper >= stake;
        _diceMenu.Thirteen(game, stake, () =>
        {
            _purse.Earn(stake + game.Payout(stake));
            Log.Info(LogCategory, $"Treize : {game.HeroTotal} contre {game.RivalTotal}, {game.Outcome} (mise {stake}).");
            RefreshExplorationHud();
            SaveNow();
            return game.Outcome switch
            {
                ThirteenOutcome.Won => $"Tu ramasses {Coins.Text(stake * 2)}. « Tu as de la chance. Ça passera. »",
                ThirteenOutcome.Even => "Chacun reprend sa mise. « On n'a rien vu. »",
                _ => "« Merci pour la chope ! »",
            };
        }, More, () => PlayThirteen(stake));
    }

    // ───────────────────────────── Bagarre ─────────────────────────────

    private void OpenBrawl()
    {
        if (Tavern is not { } tavern || _here is not { } here || !tavern.Crowd.CanStepIn)
        {
            return;
        }

        StopWalking();
        _heroView.FaceTowards(tavern.Crowd.FightAt);
        DiceCheck check = BrawlCheck(here);
        _choiceMenu.Open("Bagarre !", "Une chope renversée, deux fiertés, et toute la salle qui regarde.", () =>
        {
            var choices = new List<MenuChoice>
            {
                new($"LES SÉPARER  ·  {check.Chance} %", () =>
                {
                    _diceMenu?.Check("LES SÉPARER", "Tu te glisses entre les deux, paumes ouvertes.\nRéussi : la chope est pour toi. Raté : le poing aussi.", check, () => SeparateFighters(here, check),
                        roll => roll.Success ? "« Bon, bon… On se calme. »" : "Le poing n'était pas pour toi. Ton nez n'est pas de cet avis.", _ => { }, "banner_village");
                    return null;
                }, _diceMenu is not null, "Deux dés. Ta réputation dans ce village t'aide, ou te dessert."),
                new("T'EN MÊLER", () =>
                {
                    StepOutside();
                    return null;
                }, !IsGuest && Catalog.Fists is not null && Catalog.Brawler is not null && _heroHp > 5, "« On règle ça dehors ! » Un combat à mains nues, derrière la taverne. Personne n'en meurt ; on a mal, et on en parle."),
            };
            if (_betOn is null && tavern.Crowd.CanBet && tavern.Crowd.Fighters.Count == 2)
            {
                foreach ((int who, string name) in new[] { (TavernBrawl.Clumsy, "LE MALADROIT"), (TavernBrawl.Bumped, "LA CHOPE") })
                {
                    choices.Add(new MenuChoice($"{name}  ·  {Coins.Text(BetPrice).ToUpperInvariant()}", () => Bet(who), _purse.Copper >= BetPrice, $"Parier sur celui {(who == TavernBrawl.Clumsy ? "qui a bousculé l'autre" : "qui a perdu sa chope")}. Le plus de coups placés l'emporte ; à égalité, on te rend ta mise.") { Glyph = "coin" });
                }
            }

            return choices;
        }, "banner_village", aside: true);
    }

    private DiceCheck BrawlCheck(Settlement here) => new(Difficulty.CheckTarget(), new DiceBonus[]
    {
        new("on t'écoute, ici", here.Standing >= 3 ? 1 : 0),
        new("on se méfie de toi", here.Standing < 0 ? -1 : 0),
        new($"rang {_guild.Rank}", _guild.Rank >= AdventurerRank.D ? 1 : 0),
    });

    private DiceRoll SeparateFighters(Settlement here, DiceCheck check)
    {
        DiceRoll roll = check.Roll(Draw.For(Seed, "brawl", here.Index, Today, (int)PlaySeconds));
        if (roll.Success)
        {
            // On rend les paris : le combat n'est pas allé au bout.
            if (_betOn is not null)
            {
                _purse.Earn(BetPrice);
                _betOn = null;
            }

            here.Standing = Standing.Shift(here.Standing, 2);
            Tavern?.Crowd.BreakUp();
        }
        else
        {
            _heroHp = System.Math.Max(1, _heroHp - 3);
            _ = _heroView.PlayAction("Hit_A");
            Game.Instance.Audio.Play(Sfx.Hit);
        }

        RefreshExplorationHud();
        SaveNow();
        return roll;
    }

    private string? Bet(int who)
    {
        if (!_purse.TrySpend(BetPrice))
        {
            return "« Pas de crédit. »";
        }

        _betOn = who;
        Game.Instance.Audio.Play(Sfx.Coins, -4f);
        RefreshExplorationHud();
        SaveNow();
        return null;
    }

    /// <summary>Le tenancier a séparé les deux hommes : on paie les paris.</summary>
    private void SettleBet(int winner)
    {
        if (_betOn is not { } who)
        {
            return;
        }

        _betOn = null;
        int back = winner < 0 ? BetPrice : winner == who ? BetPrice * 2 : 0;
        _purse.Earn(back);
        _toasts.Show(null, winner < 0 ? "Égalité : ta mise t'est rendue" : winner == who ? $"Pari gagné : {Coins.Text(back)}" : "Pari perdu", winner == who ? GainColor : null);
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Dehors, à mains nues : un combat en règle, sans arme, sans mort, sans butin.</summary>
    private void StepOutside()
    {
        if (Tavern?.Crowd.Fighters is not { Count: > 0 } fighters || Catalog.Fists is not { } fists || Catalog.Brawler is not { } brawler)
        {
            return;
        }

        // Le vrai visage de celui qu'on défie ; la salle, elle, disparaît quand on en sort.
        var visual = fighters[0].Visual;
        if (_betOn is not null)
        {
            _purse.Earn(BetPrice);
            _betOn = null;
        }

        _ = ThroughTheDoor(() => BeginFistFight(visual, fists, brawler));
    }

    private void BeginFistFight(UnitVisualResource visual, WeaponResource fists, MonsterResource brawler)
    {
        LeaveRoom();
        // On quitte la marche du hameau : le combat a sa propre carte et ses propres touches.
        InHamlet = false;
        Hamlet?.Walker.Leave();
        Hud.ShowExploration();
        HideVillagers();
        _ownLoadout = _loadout;
        _trialWeapon = fists;
        _loadout = NewLoadout(System.Array.Empty<string>(), null, null);
        ShowHeldItems();
        var data = (MonsterResource)brawler.Duplicate();
        data.Visual = visual;
        UnitView view = UnitView.Create(visual, "Brawler");
        AddChild(view);
        var rival = new WorldMonster { Data = data, View = view, Home = _heroCell, Cell = _heroCell.Neighbor(HexDirection.West), NetId = _nextNetId++, LevelBonus = System.Math.Clamp(_progress.Level - 1, 0, 6), DisplayName = data.Name };
        rival.Hp = rival.MaxHp;
        _fistFight = true;
        if (!TryEngage(heroHasInitiative: true, rival, training: true))
        {
            _fistFight = false;
            ReturnTrialWeapon();
            ShowHeldItems();
            view.QueueFree();
        }
    }

    /// <summary>On se relève, on se serre la main ; le village, lui, a tout vu.</summary>
    private void EndFistFight(CombatSession session)
    {
        _fistFight = false;
        bool won = session.Outcome == CombatOutcome.Victory;
        if (_here is { } here)
        {
            here.Standing = Standing.Shift(here.Standing, won ? 1 : -1);
        }

        // Un œil au beurre noir, jamais plus.
        _heroHp = System.Math.Max(1, _heroHp - (won ? 2 : 5));
        BringHeroBack(Tavern is { } tavern && Hamlet is not null ? DoorOf(tavern) : Grid.CellToWorld(_heroCell));
        ReturnToWorld();
        if (won)
        {
            RememberDeed(DeedKind.WonBrawl, "cette bagarre");
        }

        Hud.Flash(won ? "TU TIENS ENCORE DEBOUT" : "TU VOIS DES ÉTOILES", won
            ? "Il te tend la main pour que tu l'aides à se relever. « Ma tournée. »"
            : "On te relève, on t'époussette. Demain, tout le village le saura.", 3.0);
        RefreshExplorationHud();
        SaveNow();
    }

    // ───────────────────────────── Les gens de la taverne ─────────────────────────────

    /// <summary>Ce qu'on peut demander en plus au tenancier (un repas) et au barde (une chanson).</summary>
    private IEnumerable<MenuChoice> TavernChoices(Villager villager)
    {
        if (villager.Data.ServiceTab == InnTab && villager.Data.ServiceLabel.Length > 0 && Village?.Tavern is { Meals.Count: > 0 } tavern)
        {
            yield return new MenuChoice("MANGER", () =>
            {
                OpenMeals(villager, tavern);
                return null;
            }, true, "Un plat tient au corps jusqu'au lendemain, même heure. Un seul à la fois.");
        }

        if (villager.Data.Post == "stage" && _chronicle.Ballad is not null)
        {
            yield return new MenuChoice("UNE CHANSON", () => Ballad(), true, "Ce qui s'est passé ces jours-ci, en vers. Il en rajoute.");
        }
    }

    private const int InnTab = 2;

    private void OpenMeals(Villager villager, TavernResource tavern)
    {
        string Now() => ActiveMeal is { } eaten ? $"Tu as déjà « {eaten.Name} » dans le ventre : un autre plat le remplacerait." : "« Qu'est-ce que je te sers ? »";
        _choiceMenu.Open($"{villager.Data.Name} · la carte", Now(), () => tavern.Meals.Select(meal =>
        {
            int price = Standing.Price(meal.Price, _here?.Standing ?? 0);
            string effects = string.Join("  ·  ", new[] { ItemText.Stats(meal.ToMeal().Stats), meal.Fatigue < 1f ? $"Fatigue −{Mathf.RoundToInt((1f - meal.Fatigue) * 100f)} %" : string.Empty }.Where(e => e.Length > 0));
            return new MenuChoice($"{meal.Name.ToUpperInvariant()}  ·  {Coins.Text(price).ToUpperInvariant()}", () => Eat(meal, price), _purse.Copper >= price && ActiveMeal?.Id != meal.Id, $"{effects}\n{meal.Description}") { Glyph = "food" };
        }).ToList(), "banner_village", aside: true);
    }

    private string Eat(MealResource meal, int price)
    {
        if (!_purse.TrySpend(price))
        {
            return "« Pas de crédit pour les affamés. Ce sont les pires. »";
        }

        int before = MaxHeroHp;
        _meal = MealSave.Eat(meal.Id, PlaySeconds);
        _heroHp = System.Math.Clamp(_heroHp + System.Math.Max(0, MaxHeroHp - before), 1, MaxHeroHp);
        ApplyTraining();
        Game.Instance.Audio.Play(Sfx.Eat);
        Log.Info(LogCategory, $"Repas : {meal.Name} (−{price} cuivre).");
        RefreshExplorationHud();
        SaveNow();
        return $"{meal.Description}\nÇa tient au corps jusqu'à demain.";
    }

    /// <summary>Le repas est digéré : ses PV en plus s'en vont.</summary>
    private void TickMeal()
    {
        if (_meal is not { } eaten || eaten.Lasts(PlaySeconds) || _combat is not null)
        {
            return;
        }

        _meal = null;
        _heroHp = System.Math.Min(_heroHp, MaxHeroHp);
        ApplyTraining();
        RefreshExplorationHud();
    }
}
