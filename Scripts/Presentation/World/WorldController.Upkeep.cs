using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// L'usure de l'équipement et ses réparations, les armes amochées qu'on ramasse sur les vaincus, et ce qui traîne sur le
/// champ de bataille. Les règles sont dans <see cref="Upkeep"/>.
/// </summary>
public partial class WorldController
{
    private Upkeep _upkeep = new();

    /// <summary>Coups reçus pendant ce combat : c'est la tenue qui les encaisse.</summary>
    private int _hitsTaken;

    /// <summary>Solidité d'une arme ou d'une pièce de tenue (0 : ne s'use pas).</summary>
    private int SolidityOf(string id) => _upkeep.Solidity(id, _weaponsById.TryGetValue(id, out WeaponResource? weapon) ? weapon.Durability : _itemsById.TryGetValue(id, out ItemResource? item) ? item.Solidity : 0);

    private string NameOfGear(string id) => _weaponsById.TryGetValue(id, out WeaponResource? weapon) ? weapon.Name : ItemName(id);

    /// <summary>Dégâts d'une arme dans son état actuel. Une arme prêtée est toujours bien entretenue.</summary>
    private int PowerOf(WeaponResource weapon) => weapon.Power - (_trialWeapon is null ? _upkeep.PowerPenalty(weapon.Id, SolidityOf(weapon.Id)) : 0);

    (int Left, int Full) IBagHost.SolidityOf(string id) => (_upkeep.Left(id, SolidityOf(id)), SolidityOf(id));

    bool IBagHost.IsPerfect(string id) => _upkeep.IsPerfect(id);

    Condition IBagHost.ConditionOf(string id) => _upkeep.ConditionOf(id, SolidityOf(id));

    private void CountHits(CombatSession session, Combatant hero)
    {
        _hitsTaken = 0;
        WatchFight(session, hero);
        session.Events.Subscribe<DamageDealtEvent>(e => _hitsTaken += e.Target == hero && e.Damage > 0 ? 1 : 0);
    }

    /// <summary>
    /// Ce que le combat a coûté à l'équipement : un point par carte jouée avec une arme, un point à une pièce de tenue par
    /// coup reçu. On ne parle que de ce qui change quelque chose.
    /// </summary>
    private string SettleWear(CombatSession session, Combatant hero)
    {
        var changed = new List<string>();
        void Use(string id)
        {
            // Qui soigne ses affaires s'épargne une partie des coups d'usure.
            if (_random.Next(0, 100) < Skilled(SkillEffect.WearCare))
            {
                return;
            }

            if (_upkeep.Use(id, SolidityOf(id), 1))
            {
                changed.Add(id);
            }
        }

        Loadout? back = _loadout.Back;
        foreach (CardUse use in session.CardUses.Where(u => u.Source == hero && u.Card.ItemId is null))
        {
            string[] families = FamilyOf(use.Card.Id).Split('+');
            Loadout? arms = use.FromReserve ? back : _loadout;
            foreach (WeaponDefinition held in new[] { arms?.MainHand, arms?.OffHand }.OfType<WeaponDefinition>().Where(w => families.Contains(w.Family)).Take(families.Length))
            {
                if (_weaponsById[held.Id].NextStage is not null)
                {
                    _upkeep.Handle(held.Id);
                }

                Use(held.Id);
            }
        }

        List<string> clothes = _outfit.Worn.Values.Where(id => SolidityOf(id) > 0).ToList();
        for (int i = 0; i < _hitsTaken && clothes.Count > 0; i++)
        {
            Use(clothes[_random.Next(0, clothes.Count)]);
        }

        _hitsTaken = 0;
        return string.Join("\n", changed.Distinct().Select(WearText));
    }

    /// <summary>On range ce qu'on avait en main à la fin : l'arme sortie pendant le combat y reste.</summary>
    private void KeepDrawn(Combatant hero)
    {
        if (hero.UsesReserve)
        {
            Rearm(l => l.Swap());
        }
        else
        {
            ShowHeldItems();
        }
    }

    private string WearText(string id)
    {
        bool spent = _upkeep.ConditionOf(id, SolidityOf(id)) == Condition.Spent;
        string cost = _weaponsById.ContainsKey(id)
            ? $"{(spent ? Upkeep.SpentPenalty : Upkeep.WornPenalty)} dégât(s) de moins"
            : spent ? "elle ne protège plus qu'à moitié" : "elle tient encore, mais plus pour longtemps";
        return $"{NameOfGear(id)} : {(spent ? "hors d'usage" : "usure")}, {cost}. Un forgeron ou une trousse d'entretien y remédie.";
    }

    // ───────────────────────────── Réparer ─────────────────────────────

    /// <summary>Tout ce qui se répare : les armes possédées, ce qu'on porte, et les cannes à pêche, le plus abîmé d'abord.</summary>
    private List<string> Damaged() => _loadout.Owned.Concat(_outfit.Worn.Values).Concat(Catalog.Items.Where(i => i.RodReach > 0f && _inventory.Count(i.Id) > 0).Select(i => i.Id)).Distinct()
        .Where(id => SolidityOf(id) > 0 && _upkeep.Wear.ContainsKey(id))
        .OrderBy(id => _upkeep.Ratio(id, SolidityOf(id))).ThenBy(id => id, System.StringComparer.Ordinal).ToList();

    private int FullRepairPrice(string id) => _weaponsById.TryGetValue(id, out WeaponResource? weapon) ? weapon.FullRepairPrice : _itemsById.TryGetValue(id, out ItemResource? item) ? item.FullRepairPrice : 0;

    /// <summary>Prix pour remettre cet objet dans l'état que cette personne sait lui rendre (0 : rien à y gagner).</summary>
    private int RepairPrice(string id, float upTo) => _upkeep.RepairPrice(id, SolidityOf(id), FullRepairPrice(id), upTo);

    /// <summary>« Faire réparer », chez qui sait le faire.</summary>
    private IEnumerable<MenuChoice> RepairChoices(Villager villager)
    {
        float upTo = villager.Data.Mends;
        if (upTo <= 0f)
        {
            yield break;
        }

        List<string> damaged = Damaged().Where(id => RepairPrice(id, upTo) > 0).ToList();
        bool working = AtWork(villager);
        yield return new MenuChoice("FAIRE RÉPARER", () =>
        {
            OpenRepairs(villager);
            return null;
        }, working && damaged.Count > 0, !working ? $"Pas maintenant. {BackAt(villager)}"
            : damaged.Count == 0 ? "Tout ce que tu portes est en bon état, ou il n'y peut plus rien."
            : upTo < 1f ? "Un coup de pierre et de marteau : de quoi repartir, pas une remise à neuf." : "Tes armes et ta tenue, comme neuves.");
    }

    private void OpenRepairs(Villager villager)
        => _choiceMenu.Open($"{villager.Data.Name} · {villager.Data.Role}", villager.Data.MendsLine, () => RepairLines(villager.Data.Mends).ToList(), "banner_craft", aside: true);

    private IEnumerable<MenuChoice> RepairLines(float upTo)
    {
        List<(string Id, int Price)> work = Damaged().Select(id => (id, RepairPrice(id, upTo))).Where(w => w.Item2 > 0).ToList();
        int total = work.Sum(w => w.Price);
        if (work.Count > 1)
        {
            yield return new MenuChoice($"TOUT RÉPARER  ·  {Coins.Text(total)}", () => Repair(work, upTo), _purse.Copper >= total);
        }

        foreach ((string id, int price) in work)
        {
            int solidity = SolidityOf(id);
            yield return new MenuChoice($"{NameOfGear(id).ToUpperInvariant()}  ·  {Coins.Text(price)}", () => Repair(new[] { (id, price) }, upTo), _purse.Copper >= price, $"Solidité {_upkeep.Left(id, solidity)} sur {solidity}.");
        }
    }

    private string Repair(IReadOnlyList<(string Id, int Price)> work, float upTo)
    {
        if (!_purse.TrySpend(work.Sum(w => w.Price)))
        {
            return "Il manque quelques pièces.";
        }

        foreach ((string id, _) in work)
        {
            _upkeep.Mend(id, SolidityOf(id), upTo >= 1f ? 1f : upTo - _upkeep.Ratio(id, SolidityOf(id)));
        }

        Game.Instance.Audio.Play(Sfx.Craft);
        Log.Info(LogCategory, $"Réparé : {string.Join(", ", work.Select(w => w.Id))}.");
        RefreshExplorationHud();
        SaveNow();
        return work.Count == 1 ? $"{NameOfGear(work[0].Id)} : réparation faite." : "Tout est réparé.";
    }

    /// <summary>La trousse d'entretien : elle s'occupe de ce qui en a le plus besoin.</summary>
    private string? UseMendingKit(ItemResource kit)
    {
        if (Damaged().FirstOrDefault() is not { } id || !_inventory.TryRemove(kit.Id, 1))
        {
            return null;
        }

        int solidity = SolidityOf(id);
        _upkeep.Mend(id, solidity, kit.Mends);
        Game.Instance.Audio.Play(Sfx.Craft);
        return $"{NameOfGear(id)} : solidité {_upkeep.Left(id, solidity)} sur {solidity}.";
    }

    // ───────────────────────────── Améliorer une arme de fortune ─────────────────────────────

    /// <summary>« Prochaine étape : Arc raidi. 3 / 3 Fibre végétale, 0 / 1 Cuir tanné. Encore 8 cartes à jouer avec. »</summary>
    WeaponExpertise IBagHost.ExpertiseWith(string family) => WeaponExpertise.Of(family, _progress, FamilyOf);

    /// <summary>L'expertise de ce qu'il tient à cet instant du combat : changer d'arme en change.</summary>
    private WeaponExpertise ExpertiseOf(Combatant hero)
        => WeaponExpertise.Of(hero.UsesReserve && _loadout.Back is { } back ? back : _loadout, _progress, FamilyOf);

    string IBagHost.StageText(string weaponId)
    {
        if (!_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) || weapon.NextStage is not { } next)
        {
            return string.Empty;
        }

        int left = System.Math.Max(0, weapon.StageUses - _upkeep.Handled.GetValueOrDefault(weaponId));
        string needs = string.Join(", ", weapon.StageNeeds.Select(n => $"{System.Math.Min(n.Value, _inventory.Count(n.Key))}/{n.Value} {ItemName(n.Key)}"));
        string known = left > 0 ? $"Encore {left} carte(s) à jouer avec, le temps de trouver ce qui lui manque." : "Tu sais exactement quoi changer.";
        return $"Prochaine étape : {next.Name} ({needs}). {known}";
    }

    bool IBagHost.CanImprove(string weaponId)
        => _weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) && weapon.NextStage is { } next && !Has(next.Id) && _combat is null && _ownLoadout is null
            && _upkeep.Handled.GetValueOrDefault(weaponId) >= weapon.StageUses && weapon.StageNeeds.All(n => _inventory.Count(n.Key) >= n.Value);

    /// <summary>Refait l'arme : elle change de nom et d'allure, garde sa place, et repart comme neuve.</summary>
    string? IBagHost.Improve(string weaponId)
    {
        if (!((IBagHost)this).CanImprove(weaponId))
        {
            return null;
        }

        WeaponResource weapon = _weaponsById[weaponId];
        WeaponResource next = weapon.NextStage!;
        foreach ((string item, int count) in weapon.StageNeeds)
        {
            _inventory.TryRemove(item, count);
        }

        Rearm(l => l.Transform(weaponId, next.Id));
        _upkeep.Forget(weaponId);
        foreach (CardResource card in next.Cards.Where(c => !c.IsMagic))
        {
            _progress.TryAddToCollection(card.Id);
        }

        _toasts.Show(next.Icon, next.Name);
        Log.Info(LogCategory, $"Arme améliorée : {weaponId} devient {next.Id}.");
        SaveNow();
        return $"{weapon.Name} devient : {next.Name}.";
    }

    // ───────────────────────────── Armes des vaincus ─────────────────────────────

    /// <summary>
    /// L'arme d'un vaincu, quand elle a survécu : amochée, mais d'un autre genre que la nôtre. La même en double donne ses
    /// pièces à celle qu'on a.
    /// </summary>
    private IEnumerable<string> LootWeapons(CombatSession session, Combatant hero)
    {
        foreach (Combatant slain in session.Combatants.Where(c => c.Team != hero.Team && !c.IsAlive))
        {
            if (Species.FirstOrDefault(s => s.Id == slain.DefinitionId) is not { WeaponDrops.Count: > 0 } species
                || _random.Next(0, 1000) >= (int)((_dropChanceOverride ?? species.WeaponDropChance) * 1000f))
            {
                continue;
            }

            // Ce qu'on n'a pas encore passe devant : le but est de donner autre chose à essayer.
            List<WeaponResource> kinds = species.WeaponDrops.Where(w => !Has(w.Id)).ToList();
            WeaponResource found = kinds.Count > 0 ? kinds[_random.Next(0, kinds.Count)] : species.WeaponDrops[_random.Next(0, species.WeaponDrops.Count)];
            if (!Has(found.Id))
            {
                GainWeapon(found);
                Log.Info(LogCategory, $"Arme ramassée : {found.Id}.");
                yield return $"ARME RAMASSÉE : {found.Name}. {ReadyText(found.Id)}";
            }
            else if (_upkeep.Mend(found.Id, SolidityOf(found.Id), 0.5f))
            {
                yield return $"{found.Name} : une de plus. Ses pièces remettent la tienne en état.";
            }
        }
    }

    private bool Has(string weaponId) => _loadout.Owned.Contains(weaponId) || _chest.Weapons.Contains(weaponId);

    // ───────────────────────────── À portée de main ─────────────────────────────

    /// <summary>Chances, sur cent, qu'une chose traîne près du héros (l'auteur les veut rares, 30/12/2026).</summary>
    private const int LooseChance = 45;

    /// <summary>Chances, sur cent, que l'œil du métier repère une place quand le terrain s'y prête.</summary>
    private const int TradeSpotChance = 65;

    /// <summary>
    /// Une seule case dorée à la fois : celle d'un métier d'abord, sinon peut-être une chose qui traîne. La compétence qui
    /// fait mieux chercher en ajoute une, toujours.
    /// </summary>
    private int LooseFinds(CombatSession session, Combatant hero, ArenaPlace place, int seed, Dictionary<CardDefinition, CardResource> cardData)
    {
        var dice = new SeededRandom(seed ^ 0x2A65);
        // « --trades » : tous les métiers, à tous les coups (captures, vérifications).
        bool shown = OS.GetCmdlineUserArgs().Contains("--trades");
        bool trade = (dice.Next(0, 100) < TradeSpotChance || shown) && MarkTradeSpot(session, hero, place, dice, cardData, shown);
        return Skilled(SkillEffect.Finds) + (!trade && dice.Next(0, 100) < LooseChance ? 1 : 0);
    }

    /// <summary>Cherche une place pour l'un des métiers du héros, dans un ordre tiré au sort.</summary>
    private bool MarkTradeSpot(CombatSession session, Combatant hero, ArenaPlace place, SeededRandom dice, Dictionary<CardDefinition, CardResource> cardData, bool everyTrade)
    {
        var trades = new List<Profession> { Profession.Miner, Profession.Woodcutter, Profession.Herbalist };
        trades.RemoveAll(t => !everyTrade && _crafts.Level(t) < CombatSession.TradeEyeLevel);
        dice.Shuffle(trades);
        foreach (Profession trade in trades)
        {
            if (trade == Profession.Herbalist)
            {
                if (Catalog.TradeFinds.FirstOrDefault(f => f.Card is not null && f.Places.Contains(place)) is { } plant && session.LitterSpots(hero, 1, dice) is [var cell])
                {
                    LayCard(session, cell, plant.Card!, cardData);
                    return true;
                }
            }
            else if (session.FindTradeSpot(hero, trade == Profession.Miner ? HexFeature.Rock : HexFeature.Trees, dice) is { } spot)
            {
                session.MarkSpot(spot.Cell, spot.Anchor);
                return true;
            }
        }

        return false;
    }

    private static void LayCard(CombatSession session, HexCoord spot, CardResource card, Dictionary<CardDefinition, CardResource> cardData)
    {
        Register(card, cardData);
        CardDefinition definition = card.ToDefinition();
        cardData[definition] = card;
        session.Drop(spot, definition);
    }

    /// <summary>Laisse traîner sur le terrain de quoi se servir, pour qui prend la peine d'aller le chercher.</summary>
    private void ScatterFinds(CombatSession session, Combatant finder, int count, ArenaPlace place, int seed, Dictionary<CardDefinition, CardResource> cardData)
    {
        List<CardResource> here = Catalog.Finds.Where(f => f.Card is not null && f.Places.Contains(place)).Select(f => f.Card!).ToList();
        if (here.Count == 0)
        {
            return;
        }

        var dice = new SeededRandom(seed ^ 0x71D5 ^ finder.Id);
        foreach (HexCoord spot in session.LitterSpots(finder, count, dice))
        {
            LayCard(session, spot, here[dice.Next(0, here.Count)], cardData);
        }
    }
}
