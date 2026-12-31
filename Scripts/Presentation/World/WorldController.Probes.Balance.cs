using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// « --balance » : mesure les combats du début de partie avec les vraies données, sans affichage. Chaque
/// rencontre est jouée des dizaines de fois par l'IA des deux côtés.
/// </summary>
/// <remarks>
/// L'IA ne pare pas, ne prépare pas ses combinaisons et ne fuit pas : un joueur attentif fait mieux. Ces
/// chiffres servent à comparer des rencontres entre elles, pas à prédire le score d'un joueur.
/// </remarks>
public partial class WorldController
{
    private const int BalanceFights = 60;

    private sealed record Tally(int Won, double HpLeft, double Rounds);

    private void MeasureBalance()
    {
        // « --balance=alpha » ou « --balance=foes » : une moitié seulement, pour lancer les deux de front.
        string only = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--balance", System.StringComparison.Ordinal))["--balance".Length..].TrimStart('=');
        if (only == "dungeon")
        {
            MeasureDungeons();
            Game.Instance.Quit(0);
            return;
        }

        if (only.StartsWith("habits", System.StringComparison.Ordinal))
        {
            // « habits1 » à « habits4 » : un quart des espèces, pour les observer toutes de front.
            MeasureHabits(only["habits".Length..].ToInt());
            Game.Instance.Quit(0);
            return;
        }

        if (only.StartsWith("ladder", System.StringComparison.Ordinal))
        {
            // « ladder1 » à « ladder4 » : un quart des espèces, à lancer de front.
            MeasureLadder(only["ladder".Length..].ToInt());
            Game.Instance.Quit(0);
            return;
        }

        if (only.StartsWith("cards", System.StringComparison.Ordinal))
        {
            // « cards1 » à « cards4 » : un quart des cartes du héros, à lancer de front.
            MeasureCards(only.Length > "cards".Length ? only["cards".Length..].ToInt() : 0);
            Game.Instance.Quit(0);
            return;
        }

        if (only.StartsWith("melee", System.StringComparison.Ordinal))
        {
            MeasureMelee(only["melee".Length..].ToInt());
            Game.Instance.Quit(0);
            return;
        }

        if (only == "money")
        {
            MeasureMoney();
            Game.Instance.Quit(0);
            return;
        }

        if (only == "greats")
        {
            MeasureGreats();
            Game.Instance.Quit(0);
            return;
        }

        if (only == "rare")
        {
            MeasureRares();
            Game.Instance.Quit(0);
            return;
        }

        if (only == "weapons")
        {
            MeasureWeapons();
            Game.Instance.Quit(0);
            return;
        }

        string[][] foes = only == "alpha" ? System.Array.Empty<string[]>() : new[]
        {
            new[] { "goblin_raider" }, new[] { "goblin_archer" }, new[] { "lean_wolf" }, new[] { "marauder" }, new[] { "goblin_raider", "goblin_archer" }, new[] { "lean_wolf", "lean_wolf" },
            new[] { "goblin_raider", "goblin_raider", "goblin_raider" }, new[] { "goblin_raider", "goblin_raider", "goblin_archer" }, new[] { "marauder", "goblin_raider" }, new[] { "iron_fang_wolf" }, new[] { "iron_fang_wolf", "lean_wolf" }, new[] { "lean_wolf", "lean_wolf", "lean_wolf" },
            new[] { "goblin_shaman", "goblin_raider" }, new[] { "goblin_shaman", "goblin_raider", "goblin_raider" }, new[] { "iron_fang_wolf", "iron_fang_wolf" }, new[] { "blade_claw_stalker" }, new[] { "shadow_hound" }, new[] { "hobgoblin" }, new[] { "goblin_raider", "goblin_archer", "goblin_archer" }, new[] { "goblin_raider", "goblin_archer", "goblin_archer", "goblin_shaman" },
        };
        // « foes1 » à « foes4 » : un quart des rencontres, pour les mesurer de front.
        int part = only.StartsWith("foes", System.StringComparison.Ordinal) ? only["foes".Length..].ToInt() : 0;
        foreach (string[] group in foes.Where((_, i) => part == 0 || i % 4 == part - 1))
        {
            GD.Print($"[Mesure] {string.Join(" + ", group),-48}" + string.Join("", new[] { 1, 2, 3, 4, 5, 6 }.Select(level => Cell(level, group.Select(id => (Species.First(s => s.Id == id), 0, 1f)).ToList(), 0))));
        }

        foreach (string[] group in foes.Take(part == 0 ? 5 : 0))
        {
            GD.Print($"[Mesure] {"Harsh " + string.Join(" + ", group),-48}" + string.Join("", new[] { 2, 3, 4, 5, 6 }.Select(level => Cell(level, group.Select(id => (Species.First(s => s.Id == id), 0, 1f)).ToList(), Difficulty.Harsh.MonsterPower()))));
        }

        foreach (Difficulty difficulty in only.StartsWith("foes", System.StringComparison.Ordinal) ? System.Array.Empty<Difficulty>() : System.Enum.GetValues<Difficulty>())
        {
            foreach (string id in new[] { "goblin_raider", "goblin_archer", "iron_fang_wolf", "blade_claw_stalker" })
            {
                GD.Print($"[Mesure] {difficulty,-8} alpha {id,-34}" + string.Join("", new[] { 2, 3, 4, 5, 6 }.Select(level =>
                {
                    MonsterResource species = Species.First(s => s.Id == id);
                    int alpha = RuinVisit.AlphaLevel(difficulty, level, 1);
                    return species.Level > level ? "        —        " : Cell(level, GuardianPack(species, alpha, difficulty), difficulty.MonsterPower());
                })));
            }
        }

        Game.Instance.Quit(0);
        string Cell(int level, List<(MonsterResource Data, int Bonus, float Toughness)> pack, int power)
        {
            Tally tally = Fight(level, pack, power);
            return $"  n{level} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,2:0}t";
        }
    }

    /// <summary>
    /// « --balance=dungeon » : une salle ordinaire, une salle bondée et le maître, pour un héros équipé comme on l'est à
    /// ce niveau (cartes montées, épée d'acier, cuir). Chaque salle est prise à pleine santé : on peut remonter se soigner.
    /// </summary>
    private void MeasureDungeons()
    {
        // « --balance=dungeon --only=citerne,forges » : ceux-là seulement, pour lancer plusieurs mesures de front.
        string[]? only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only=", System.StringComparison.Ordinal))?["--only=".Length..].Split(',');
        foreach (DungeonResource site in Catalog.Dungeons.SelectMany(d => d.Below.Prepend(d)).Where(d => only is null || only.Contains(d.Id)).OrderBy(d => d.Level))
        {
            ArenaPlace? ground = site.Style switch { DenStyle.Cistern => ArenaPlace.Cistern, DenStyle.Quarry => ArenaPlace.Mine, _ => null };
            // « --ground=Cistern » (Mine) : la même salle, l'eau qui monte ou dans le noir (étages d'expédition).
            ground = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--ground=", System.StringComparison.Ordinal)) is { } forced ? System.Enum.Parse<ArenaPlace>(forced["--ground=".Length..]) : ground;
            List<(MonsterResource, int, float)> Room(int count, bool master)
            {
                var pack = Enumerable.Range(0, count).Select(i => site.Dwellers[i % site.Dwellers.Count]).Select((d, i) => (d, System.Math.Max(0, site.Level - d.Level), DwellerToughness(site, i))).ToList();
                if (master && site.Master is not null)
                {
                    pack[0] = (site.Master!, System.Math.Max(0, site.Level + 2 - site.Master!.Level), site.MasterToughness);
                }

                return pack;
            }

            foreach ((string name, List<(MonsterResource, int, float)> pack) in new[] { ("salle", Room(site.Crowd, false)), ("bondée", Room(site.Crowd + 2, false)), ("maître", Room(site.Crowd, true)), ("recoin", Room(System.Math.Min(2, site.Crowd), false).Select((f, i) => (f.Item1, f.Item2 + (i == 0 ? 1 : 0), site.DwellerToughness * KeeperToughness(i))).ToList()) }.Where(m => m.Item1 != "maître" || site.Master is not null))
            {
                GD.Print($"[Mesure] {site.Id + " " + name,-24}" + string.Join("", Enumerable.Range(site.Level - 1, 6).Select(level =>
                {
                    Tally tally = Fight(level, pack, 0, geared: true, master: name == "maître" ? site.PlanFor(1) : null, ground: ground);
                    return $"  n{level} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,2:0}t";
                })));
            }
        }
    }

    /// <summary>
    /// « --balance=ladder » : chaque espèce seule contre un héros équipé comme on l'est à son niveau, puis un peu et
    /// beaucoup plus haut. C'est la courbe de tout le jeu : elle montre où l'on piétine et où l'on s'ennuie.
    /// </summary>
    private void MeasureLadder(int part)
    {
        foreach (MonsterResource species in Species.Where(s => s.Id != "training_dummy").OrderBy(s => s.Level).ThenBy(s => s.Id).Where((_, i) => part == 0 || i % 4 == part - 1))
        {
            GD.Print($"[Mesure] {species.Level,2} {species.Id,-22}" + string.Join("", new[] { 0, 2, 5 }.Select(ahead =>
            {
                int level = System.Math.Max(2, species.Level + ahead);
                Tally tally = Fight(level, new() { (species, 0, 1f) }, 0, kit: Kit.At(level));
                return $"  n{level,-2} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,2:0}t";
            })) + string.Join("", new[] { 2, 3 }.Select(count =>
            {
                Tally tally = Fight(System.Math.Max(2, species.Level + 1), Enumerable.Repeat((species, 0, 1f), count).ToList(), 0, kit: Kit.At(species.Level + 1));
                return $"  ×{count} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV";
            })));
        }
    }

    /// <summary>
    /// « --balance=cards » : quatre exemplaires d'une carte parmi quatre coups droits, contre une bête puis contre deux. La
    /// dernière colonne dit combien de fois on l'a jouée par combat : une carte jamais jouée n'intéresse pas l'IA, ou coûte trop.
    /// </summary>
    private void MeasureCards(int part)
    {
        CardDefinition plain = Catalog.Weapons.First(w => w.Id == "steel_sword").Cards.First(c => c.Id == "sword_straight_strike").ToDefinition(4);
        // « --only=outing_hook,trophy_queen » : ces cartes-là, même sans famille d'arme.
        string[]? only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only=", System.StringComparison.Ordinal))?["--only=".Length..].Split(',');
        IEnumerable<CardResource> all = DirAccess.GetFilesAt("res://Data/Cards").Select(f => GD.Load<CardResource>($"res://Data/Cards/{f}")).Where(c => only is null ? c.Family.Length > 0 : only.Contains(c.Id)).Where(c => !c.Id.StartsWith("status_", System.StringComparison.Ordinal)).OrderBy(c => c.Id);
        foreach (CardResource card in all.Where((_, i) => part == 0 || i % 4 == part - 1))
        {
            CardDefinition own = card.ToDefinition(4);
            var deck = Enumerable.Repeat(plain, 4).Concat(Enumerable.Repeat(own, 4)).ToList();
            var plays = new Dictionary<string, int>();
            string Against(string id, int count, int level)
            {
                Tally tally = Fight(level, Enumerable.Repeat((Species.First(s => s.Id == id), 0, 1f), count).ToList(), 0, kit: Kit.At(level), deck: deck, plays: plays);
                return $"  {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,4:0.0}t";
            }

            string result = Against("fallen_knight", 1, 10) + Against("iron_fang_wolf", 3, 7);
            GD.Print($"[Mesure] {card.Family,-10} {card.Id,-26}{result}  jouée {plays.GetValueOrDefault(own.Id) / (2.0 * BalanceFights),4:0.0}  coût {own.Cost}{(own.ManaCost > 0 ? $"+{own.ManaCost}" : "")}");
        }
    }

    /// <summary>
    /// « --balance=melee1 » à « melee4 » : une bande seule, puis avec une autre dans la mêlée (chacun pour soi, puis aidée).
    /// Et une arme neuve, avec ses deux premières cartes puis toutes.
    /// </summary>
    private void MeasureMelee(int part)
    {
        (string A, string B)[] pairs = { ("lean_wolf", "goblin_raider"), ("goblin_archer", "marauder"), ("goblin_raider", "bandit"), ("ant_soldier", "lean_wolf") };
        (string a, string b) = pairs[(part - 1) % pairs.Length];
        if (Species.FirstOrDefault(m => m.Id == a) is { } first && Species.FirstOrDefault(m => m.Id == b) is { } other)
        {
            foreach (int count in new[] { 2, 3 })
            {
                List<(MonsterResource, int, float)> Band(MonsterResource kind) => Enumerable.Repeat((kind, 0, 1f), count).ToList();
                string Cells(System.Func<int, Tally> fight) => string.Concat(new[] { 1, 3, 5 }.Select(level => fight(level) is var t ? $"  n{level} {t.Won * 100 / BalanceFights,3}% {t.HpLeft,3:0} PV {t.Rounds,2:0}t" : string.Empty));
                GD.Print($"[Mesure] {a} ×{count} seuls          {Cells(l => Fight(l, Band(first), Difficulty.MonsterPower()))}");
                GD.Print($"[Mesure] {a} et {b} ×{count}, tous    {Cells(l => Fight(l, Band(first).Concat(Band(other)).ToList(), Difficulty.MonsterPower(), second: Team.Rivals))}");
                GD.Print($"[Mesure] {a} ×{count}, {b} aident     {Cells(l => Fight(l, Band(first).Concat(Band(other)).ToList(), Difficulty.MonsterPower(), second: Team.Players))}");
            }
        }

        foreach (WeaponResource weapon in _weaponsById.Values.Where(w => w.Slot == EquipSlot.MainHand && w.Id is "worn_sword" or "hunting_bow" or "battle_axe" or "guard_spear").OrderBy(w => w.Id).Where((_, i) => i % 4 == part - 1))
        {
            List<string> cards = weapon.Cards.Where(c => !c.IsMagic && !c.IsStance).Select(c => c.Id).ToList();
            List<CardDefinition> stances = weapon.Cards.Where(c => c.IsStance).Select(c => c.ToDefinition()).ToList();
            string[] known = WeaponLessons.Basics(cards, IsAttack).ToArray();
            string Cells(int size) => string.Concat(new[] { 1, 3 }.Select(level => Fight(level, new List<(MonsterResource, int, float)> { (Species.First(m => m.Id == "lean_wolf"), 0, 1f), (Species.First(m => m.Id == "goblin_raider"), 0, 1f) }, Difficulty.MonsterPower(), weapon: weapon, deck: known.Concat(cards.Except(known)).Take(size).Select(id => _cardsById[id].ToDefinition()).Concat(stances).ToList()) is var t ? $"  n{level} {t.Won * 100 / BalanceFights,3}% {t.HpLeft,3:0} PV {t.Rounds,2:0}t" : string.Empty));
            GD.Print($"[Mesure] {weapon.Id} ({string.Join(", ", known)}) et ses postures : 1 carte{Cells(1)}   2 cartes{Cells(2)}   3 cartes{Cells(3)}   tout{Cells(5)}");
        }
    }

    /// <summary>« --balance=money » : ce que laisse une bête en moyenne, et ce que paient les quêtes, par niveau.</summary>
    private void MeasureMoney()
    {
        foreach (MonsterResource species in Species.Where(s => s.Loot.Count > 0).OrderBy(s => s.Level))
        {
            double loot = species.Loot.Where(l => l.Item is not null).Sum(l => l.Chance * (l.Min + l.Max) / 2.0 * l.Item!.Price);
            double core = HasCore(species) ? Simulation.Town.ManaCores.Payment(species.Level) : 0;
            GD.Print($"[Mesure] {species.Level,2} {species.Id,-20} butin {loot,8:0.0}  quartiers {Simulation.Town.Butchery.Quarters(species.CarcassKilos)}  noyau {core}  {string.Join(", ", species.Loot.Where(l => l.Item is not null).Select(l => $"{l.Item!.Id} {l.Chance:0.##}×{l.Item.Price}"))}");
        }
    }

    /// <summary>« --balance=greats » : les grandes bêtes rares, avec leur grand coup, leur colère et leur renfort ; et les bêtes de région, seules et à plusieurs.</summary>
    private void MeasureGreats()
    {
        foreach (GreatBeastResource great in Catalog.Greats.Append(Catalog.Rival!))
        {
            GD.Print($"[Mesure] {great.Beast!.Level,2} {great.Beast.Id,-18}" + string.Join("", new[] { -11, -6, -2, 0, 2, 4 }.Select(ahead =>
            {
                int level = System.Math.Max(2, great.Beast.Level + ahead);
                Tally tally = Fight(level, new() { (great.Beast, 0, 1f) }, 0, kit: Kit.At(level), master: great.PlanFor(1), kin: great.KinCount > 0 ? (great.Kin!, great.KinCount) : null);
                return $"  n{level,-2} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,4:0.0}t";
            })));
        }

        foreach (MonsterResource species in Catalog.Monsters.Where(m => m.Region.Length > 0 && !m.IsBoss).OrderBy(m => m.Level))
        {
            GD.Print($"[Mesure] {species.Level,2} {species.Id,-18}" + string.Join("", new[] { (0, 1), (2, 1), (1, 2), (3, 3) }.Select(c =>
            {
                Tally tally = Fight(species.Level + c.Item1, Enumerable.Repeat((species, 0, 1f), c.Item2).ToList(), 0, kit: Kit.At(species.Level + c.Item1));
                return $"  ×{c.Item2} n{species.Level + c.Item1,-2} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,4:0.0}t";
            })));
        }
    }

    /// <summary>« --balance=weapons » : les familles d'armes entre elles, contre les mêmes bêtes, à quatre moments du jeu.
    /// « --balance=weapons --only=guard_spear,battle_axe » : celles-là seulement, pour lancer plusieurs mesures de front.</summary>
    private void MeasureWeapons()
    {
        string[] asked = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only=", System.StringComparison.Ordinal))?["--only=".Length..].Split(',') ?? System.Array.Empty<string>();
        foreach ((WeaponResource weapon, bool casts) in Catalog.Weapons.Where(w => w.Slot == 0 && w.Cards.Count >= 3 && (asked.Length == 0 || asked.Contains(w.Id))).SelectMany(w => w.SpellPower > 0 ? new[] { (w, false), (w, true) } : new[] { (w, false) }))
        {
            GD.Print($"[Mesure] {weapon.Id + (casts ? " +sorts" : ""),-24}" + string.Join("", new[] { 1, 4, 9, 22 }.Select(level =>
            {
                // Les trois espèces les plus proches de ce niveau : une seule favoriserait la portée ou la mêlée.
                List<Tally> tallies = Species.Where(s => s.Id != "training_dummy").OrderBy(s => System.Math.Abs(s.Level - level)).ThenBy(s => s.Id).Take(3)
                    .Select(s => Fight(level + 1, Enumerable.Repeat((s, 0, 1f), level < 4 ? 1 : 2).ToList(), 0, kit: Kit.At(level + 1), weapon: weapon, mage: casts ? MageAt(level + 1) : null)).ToList();
                // Gagner ne dit pas tout : ce sont les PV gardés qui trahissent une arme qu'on ne peut pas punir.
                return $"  n{level + 1,-2} {tallies.Average(t => t.Won * 100 / BalanceFights),3:0}% {tallies.Average(t => t.HpLeft),3:0}PV {tallies.Average(t => t.Rounds),4:0.0}t";
            })));
        }
    }

    /// <summary>La magie d'un héros qui médite sans en faire son métier : son mana, son niveau de magie, ses sorts.</summary>
    private sealed record Mage(int Mana, int Level, IReadOnlyList<CardResource> Spells);

    private Mage MageAt(int level)
    {
        (int mana, int magic, string[] spells) = level switch
        {
            < 5 => (1, 1, new[] { "magic_bolt" }),
            < 10 => (4, 2, new[] { "magic_bolt" }),
            < 16 => (8, 4, new[] { "magic_bolt", "magic_frost" }),
            _ => (15, 6, new[] { "magic_bolt", "magic_frost", "magic_lightning" }),
        };
        return new Mage(mana, magic, spells.Select(id => GD.Load<CardResource>($"res://Data/Cards/{id}.tres")).ToList());
    }

    /// <summary>
    /// « --balance=rare » : ce que chaque pièce rare change, seule, à quatre moments du jeu. Le joueur automatique ne joue pas
    /// autour d'elles : c'est un plancher, il dit surtout si l'une est trop forte sans rien faire pour.
    /// </summary>
    private void MeasureRares()
    {
        foreach (ItemResource? piece in Catalog.Items.Where(i => i.IsRare).Prepend(null))
        {
            Perks perks = piece is null ? Perks.None : new Outfit(new Dictionary<string, GearDefinition> { [piece.Id] = piece.ToGear() }, new Dictionary<WornSlot, string> { [Outfit.SlotsFor(piece.Gear)[0]] = piece.Id }).PerksWith(Perks.None);
            GD.Print($"[Mesure] {piece?.Id ?? "sans rien",-18}" + string.Join("", new[] { 4, 9, 15, 22 }.Select(level =>
            {
                List<Tally> tallies = Species.Where(s => s.Id != "training_dummy").OrderBy(s => System.Math.Abs(s.Level - level)).ThenBy(s => s.Id).Take(3)
                    .Select(s => Fight(level + 1, new() { (s, 0, 1f), (s, 0, 1f) }, 0, kit: Kit.At(level + 1), perks: perks)).ToList();
                return $"  n{level + 1,-2} {tallies.Average(t => t.Won * 100 / BalanceFights),3:0}% {tallies.Average(t => t.HpLeft),3:0}PV {tallies.Average(t => t.Rounds),4:0.0}t";
            })));
        }
    }

    /// <summary>
    /// L'équipement qu'on a d'ordinaire à ce niveau : un ensemble et son arme (voir Tools/generer_equipement.py), deux niveaux
    /// après avoir pu les porter. PV, armure et puissance sont ceux des pièces, bonus de l'ensemble et arme compris.
    /// </summary>
    private sealed record Kit(int CardLevel, int MaxHp, int Armor, int Power)
    {
        public static Kit At(int level) => level switch
        {
            < 5 => new Kit(1 + (level / 3), 5, 0, 0),
            < 10 => new Kit(1 + (level / 3), 14, 1, 1),
            < 16 => new Kit(1 + (level / 3), 28, 3, 3),
            < 20 => new Kit(1 + (level / 3), 54, 3, 5),
            < 26 => new Kit(1 + (level / 3), 74, 4, 7),
            < 34 => new Kit(1 + (level / 3), 72, 4, 9),
            _ => new Kit(1 + (level / 3), 103, 5, 12),
        };
    }

    /// <summary>
    /// « --balance=habits » : le comportement de chaque espèce, seule, à trois, puis à trois contre un petit groupe. On
    /// cherche ce qui sonne faux : ne rien faire à côté de sa proie, garder un coup qu'on pouvait porter, une carte jamais jouée.
    /// </summary>
    private void MeasureHabits(int part)
    {
        foreach (MonsterResource species in Species.OrderBy(s => s.Level).ThenBy(s => s.Id).Where((_, i) => part == 0 || i % 4 == part - 1))
        {
            foreach ((int count, int friends) in new[] { (1, 0), (3, 0), (3, 2) })
            {
                var watch = new Habits();
                int level = System.Math.Max(2, species.Level + (count > 1 && friends == 0 ? 3 : 0));
                Tally tally = Fight(level, Enumerable.Repeat((species, 0, 1f), count).ToList(), 0, geared: true, watch, friends);
                GD.Print($"[Mesure] {species.Id + " ×" + count + (friends > 0 ? " groupe" : ""),-30} n{level,-2} {tally.Won * 100 / BalanceFights,3}% {tally.Rounds,2:0}t  {watch.Report(species.Deck.Select(c => c.ToDefinition()))}");
            }
        }
    }

    /// <summary>Ce qu'une espèce fait de ses tours.</summary>
    private sealed class Habits
    {
        private readonly Dictionary<string, int> _played = new();
        private int _turns;
        private int _held;
        private int _idle;
        private int _restless;
        private int _fled;
        private readonly int[] _struck = new int[2];
        private readonly int[] _missed = new int[2];

        /// <summary>Coups préparés partis dans le vide, d'un côté et de l'autre.</summary>
        public void Watch(CombatSession combat) => combat.Events.Subscribe<PreparedStrikeResolvedEvent>(e =>
        {
            int side = e.Source.Team == Team.Monsters ? 0 : 1;
            _struck[side]++;
            _missed[side] += e.Hit ? 0 : 1;
        });

        /// <summary>Joue le tour comme <see cref="MonsterBrain.PlayTurn"/>, en notant ce qui s'y passe.</summary>
        public void PlayTurn(CombatSession combat, Combatant self)
        {
            _turns++;
            int moves = 0;
            int cards = 0;
            for (int i = 0; i < MonsterBrain.MaxActionsPerTurn && combat.CanAct(self); i++)
            {
                CombatDecision decision = MonsterBrain.Decide(combat, self);
                if (decision.Kind == CombatDecisionKind.EndTurn)
                {
                    // Il s'arrête : lui restait-il un coup à porter, avec les points pour le faire ?
                    bool could = self.Cards.Hand.Any(c => c.Definition.Targeting == CardTargeting.Enemy && c.Definition.Effects.Any(e => e is DamageEffect)
                        && combat.CardCost(self, c) <= self.DecisionPoints && combat.EnemiesOf(self).Any(e => combat.CanTargetFrom(c.Definition, self.Position, e)));
                    _held += could ? 1 : 0;
                    _idle += cards == 0 && moves == 0 ? 1 : 0;
                }

                string? name = decision.Card?.Definition.Id;
                if (!MonsterBrain.Execute(combat, self, decision) || decision.Kind == CombatDecisionKind.EndTurn)
                {
                    break;
                }

                moves += decision.Kind == CombatDecisionKind.Move ? 1 : 0;
                _fled += decision.Kind == CombatDecisionKind.Flee ? 1 : 0;
                if (name is not null)
                {
                    cards++;
                    _played[name] = _played.GetValueOrDefault(name) + 1;
                }
            }

            _restless += moves > 1 ? 1 : 0;
            if (combat.CanAct(self))
            {
                combat.EndTurn(self);
            }
        }

        public string Report(IEnumerable<CardDefinition> deck)
            => $"coup gardé {Share(_held)}  rien fait {Share(_idle)}  va-et-vient {Share(_restless)}  fuites {_fled,3}  préparés dans le vide {_missed[0]}/{_struck[0]} (héros {_missed[1]}/{_struck[1]})  | "
                + string.Join(" ", deck.Select(c => c.Id).Distinct().Select(id => $"{id}:{(100 * _played.GetValueOrDefault(id)) / System.Math.Max(1, _turns)}"));

        private string Share(int count) => $"{100 * count / System.Math.Max(1, _turns),3}%";
    }

    /// <summary>« --ferocity=60 --vigor=80 » : essaie un réglage sans toucher aux données.</summary>
    private static int Dial(string name, int usual)
        => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}=", System.StringComparison.Ordinal)) is { } asked ? asked[(name.Length + 3)..].ToInt() : usual;

    /// <summary>« --way=Silk » : les salles prennent la règle de ce passage d'expédition.</summary>
    private static OutingWay? WayDial()
        => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--way=", System.StringComparison.Ordinal)) is { } asked ? System.Enum.Parse<OutingWay>(asked["--way=".Length..]) : null;

    private Tally Fight(int level, List<(MonsterResource Data, int Bonus, float Toughness)> pack, int power, bool geared = false, Habits? watch = null, int friends = 0, Kit? kit = null, WeaponResource? weapon = null, MasterPlan? master = null, Perks? perks = null, ArenaPlace? ground = null, Mage? mage = null, (MonsterResource Data, int Count)? kin = null, List<CardDefinition>? deck = null, Dictionary<string, int>? plays = null, Team? second = null)
    {
        // « second » : la seconde moitié de la troupe se bat pour ce camp-là (mêlée à trois, ou bande qu'on aide).
        int split = second is null ? pack.Count : pack.Count / 2;
        int facing = second == Team.Players ? split : pack.Count;
        int won = 0;
        double hp = 0;
        double rounds = 0;
        int cardLevel = System.Math.Min(_progress.Rules.CardLevelThresholds.Count + 1, kit?.CardLevel ?? (geared ? 1 + (level / 3) : 1));
        List<CardDefinition> cards = deck ?? (weapon ?? Hero.Weapons[0]).Cards.Where(c => !c.IsStance).Take(Dial("slots", _progress.Rules.DeckSlots(level))).Concat((weapon ?? Hero.Weapons[0]).Cards.Where(c => c.IsStance)).Concat(mage?.Spells ?? Enumerable.Empty<CardResource>()).Select(c => c.ToDefinition(cardLevel)).ToList();
        int gear = geared && level >= 5 ? 1 : 0;
        int maxHp = Dial("frail", 0) + MaxHeroHp + (kit?.MaxHp ?? gear * 10) + _progress.Rules.BonusHp(level) - _progress.BonusHp;
        for (int seed = 0; seed < BalanceFights; seed++)
        {
            var random = new SeededRandom((seed * 7919) + 13);
            // On mesure sur tous les terrains du jeu, tour à tour : une moyenne de plaine ne dirait rien des grottes.
            ArenaPlace place = ground ?? (ArenaPlace)(seed % System.Enum.GetValues<ArenaPlace>().Length);
            int radius = ArenaPlaces.Radius(place, pack.Count + 1, random);
            ArenaStarts spots = ArenaPlaces.Scatter(HexDirection.East, 2, radius, facing, friends + pack.Count - facing, null, false, random);
            (HexCoord heroStart, IReadOnlyList<HexCoord> starts) = (spots.Hero, spots.Monsters.Concat(spots.Allies.Skip(friends)).ToList());
            var hero = new Combatant(0, "Héros", "hero", Team.Players, level, maxHp, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(level) + HeroStats.DecisionPoints, heroStart, cards, random, new AiProfile())
            {
                Pace = Hero.Pace, Mastery = _progress.Rules.Mastery(level), Power = HeroStats.Power + (kit?.Power ?? gear), WeaponPower = weapon?.Power ?? (kit is not null ? (level >= 5 ? 1 : 0) : geared ? gear : Held.Sum(w => w.Power)),
                Armor = HeroStats.Armor + (kit?.Armor ?? gear), CritChance = (weapon?.CritChance ?? Held.Sum(w => w.CritChance)) + Skilled(SkillEffect.Critical), Mana = mage?.Mana ?? (deck is null ? 0 : 40), SpellPower = mage is null ? 0 : (weapon?.SpellPower ?? 0) + mage.Level,
                // « --level=13 --skills=… » : mesure ce que l'arbre de compétences change.
                Perks = perks ?? HeroPerks, KeptDecisionPoints = KeptDecisionPoints,
            };
            var foes = pack.Select((p, i) => new Combatant(i + 1, p.Data.Name, p.Data.Id, i < split ? Team.Monsters : second!.Value, p.Data.Level + p.Bonus, (int)(Veterans.ScaledHp(p.Data.MaxHp, p.Bonus) * p.Toughness * Dial("vigor", 100) / 100f), p.Data.DecisionPoints, starts[i], p.Data.Deck.Select(c => c.ToDefinition()).ToList(), random, watch is null ? p.Data.ToAiProfile() with { FleeHealthRatio = 0f } : p.Data.ToAiProfile())
            {
                Pace = p.Data.Pace, Mastery = Dial("ferocity", Rules.Ferocity), Power = power + Dial("bite", Rules.Bite), Armor = p.Data.Armor, IsHeavy = p.Data.IsHeavy, IsFireproof = p.Data.IsFireproof, WalksWebs = p.Data.WalksWebs, CritChance = p.Data.CritChance,
            }).ToList();
            HexMap arena = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass, place == ArenaPlace.Forest ? HexFeature.Trees : HexFeature.None), new List<HexCell?>(), radius, radius, seed, spots.All.ToList(), place).Extract(HexCoord.Zero, radius);
            var session = new CombatSession(arena, foes.Prepend(hero).Concat(spots.Allies.Take(friends).Select((cell, i) => new Combatant(100 + i, "Compagnon", "friend", Team.Players, level, maxHp * 3 / 4, Hero.DecisionPoints, cell, cards, random, new AiProfile()) { Armor = gear })), Rules.ToRules(), random) { Rule = WayDial() is { } way ? Outings.RuleOf(way) : ArenaPlaces.RuleOf(place), Wind = (HexDirection)(seed % 6), Master = master, GrassBurns = master is null || kin is not null, Waves = kin is { } called ? new[] { (IReadOnlyList<Combatant>)Enumerable.Range(0, called.Count).Select(i => new Combatant(50 + i, called.Data.Name, called.Data.Id, Team.Monsters, called.Data.Level, called.Data.MaxHp, called.Data.DecisionPoints, HexCoord.Zero, called.Data.Deck.Select(c => c.ToDefinition()).ToList(), random, called.Data.ToAiProfile()) { Pace = called.Data.Pace }).ToList() } : System.Array.Empty<IReadOnlyList<Combatant>>() };
            watch?.Watch(session);
            if (plays is not null)
            {
                session.Events.Subscribe<CardPlayedEvent>(e =>
                {
                    if (e.Source == hero)
                    {
                        plays[e.Card.Id] = plays.GetValueOrDefault(e.Card.Id) + 1;
                    }
                });
            }

            session.Start();
            for (int turn = 0; turn < 400 && !session.IsOver && session.Current is { } current; turn++)
            {
                if (watch is not null && current.Team == Team.Monsters)
                {
                    watch.PlayTurn(session, current);
                }
                else
                {
                    MonsterBrain.PlayTurn(session, current);
                }
            }

            won += session.Outcome == CombatOutcome.Victory ? 1 : 0;
            hp += System.Math.Max(0, hero.Hp);
            rounds += session.Round;
        }

        return new Tally(won, hp / BalanceFights, rounds / BalanceFights);
    }
}
