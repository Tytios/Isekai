using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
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

        string[][] foes = only == "alpha" ? System.Array.Empty<string[]>() : new[]
        {
            new[] { "goblin_raider" }, new[] { "goblin_archer" }, new[] { "goblin_raider", "goblin_raider" }, new[] { "goblin_raider", "goblin_archer" },
            new[] { "iron_fang_wolf" }, new[] { "goblin_shaman", "goblin_raider", "goblin_raider" }, new[] { "iron_fang_wolf", "iron_fang_wolf" }, new[] { "blade_claw_stalker" }, new[] { "shadow_hound" }, new[] { "hobgoblin" },
        };
        foreach (string[] group in foes)
        {
            GD.Print($"[Mesure] {string.Join(" + ", group),-48}" + string.Join("", new[] { 2, 3, 4, 5, 6 }.Select(level => Cell(level, group.Select(id => (Species.First(s => s.Id == id), 0, 1f)).ToList(), 0))));
        }

        foreach (string[] group in foes.Take(5))
        {
            GD.Print($"[Mesure] {"Harsh " + string.Join(" + ", group),-48}" + string.Join("", new[] { 2, 3, 4, 5, 6 }.Select(level => Cell(level, group.Select(id => (Species.First(s => s.Id == id), 0, 1f)).ToList(), Difficulty.Harsh.MonsterPower()))));
        }

        foreach (Difficulty difficulty in only == "foes" ? System.Array.Empty<Difficulty>() : System.Enum.GetValues<Difficulty>())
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
        foreach (DungeonResource site in Catalog.Dungeons.OrderBy(d => d.Level))
        {
            List<(MonsterResource, int, float)> Room(int count, bool master)
            {
                var pack = Enumerable.Range(0, count).Select(i => site.Dwellers[i % site.Dwellers.Count]).Select((d, i) => (d, System.Math.Max(0, site.Level - d.Level), DwellerToughness(site, i))).ToList();
                if (master)
                {
                    pack[0] = (site.Master!, System.Math.Max(0, site.Level + 2 - site.Master!.Level), site.MasterToughness);
                }

                return pack;
            }

            foreach ((string name, List<(MonsterResource, int, float)> pack) in new[] { ("salle", Room(site.Crowd, false)), ("bondée", Room(site.Crowd + 2, false)), ("maître", Room(site.Crowd, true)) })
            {
                GD.Print($"[Mesure] {site.Id + " " + name,-24}" + string.Join("", Enumerable.Range(site.Level - 1, 6).Select(level =>
                {
                    Tally tally = Fight(level, pack, 0, geared: true);
                    return $"  n{level} {tally.Won * 100 / BalanceFights,3}% {tally.HpLeft,3:0}PV {tally.Rounds,2:0}t";
                })));
            }
        }
    }

    private Tally Fight(int level, List<(MonsterResource Data, int Bonus, float Toughness)> pack, int power, bool geared = false)
    {
        int won = 0;
        double hp = 0;
        double rounds = 0;
        var cards = Hero.Weapons[0].Cards.Take(_progress.Rules.DeckSlots(level)).Select(c => c.ToDefinition(geared ? System.Math.Min(5, 1 + (level / 3)) : 1)).ToList();
        int gear = geared && level >= 5 ? 1 : 0;
        int maxHp = MaxHeroHp + (gear * 10) + ((level - _progress.Level) * _progress.Rules.HpPerLevel);
        for (int seed = 0; seed < BalanceFights; seed++)
        {
            var random = new SeededRandom((seed * 7919) + 13);
            // On mesure sur tous les terrains du jeu, tour à tour : une moyenne de plaine ne dirait rien des grottes.
            var place = (ArenaPlace)(seed % System.Enum.GetValues<ArenaPlace>().Length);
            int radius = ArenaPlaces.Radius(place, pack.Count + 1, random);
            ArenaStarts spots = ArenaPlaces.Scatter(HexDirection.East, 2, radius, pack.Count, 0, null, false, random);
            (HexCoord heroStart, IReadOnlyList<HexCoord> starts) = (spots.Hero, spots.Monsters);
            var hero = new Combatant(0, "Héros", "hero", Team.Players, level, maxHp, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(level) + HeroStats.DecisionPoints, heroStart, cards, random, new AiProfile())
            {
                Power = HeroStats.Power + gear, WeaponPower = geared ? gear : Held.Sum(w => w.Power), Armor = HeroStats.Armor + gear, CritChance = Held.Sum(w => w.CritChance), Mana = 0,
            };
            var foes = pack.Select((p, i) => new Combatant(i + 1, p.Data.Name, p.Data.Id, Team.Monsters, p.Data.Level + p.Bonus, (int)(Veterans.ScaledHp(p.Data.MaxHp, p.Bonus) * p.Toughness), p.Data.DecisionPoints, starts[i], p.Data.Deck.Select(c => c.ToDefinition()).ToList(), random, p.Data.ToAiProfile() with { FleeHealthRatio = 0f })
            {
                Power = power, Armor = p.Data.Armor, IsHeavy = p.Data.IsHeavy, IsFireproof = p.Data.IsFireproof, WalksWebs = p.Data.WalksWebs, CritChance = p.Data.CritChance,
            }).ToList();
            HexMap arena = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass, place == ArenaPlace.Forest ? HexFeature.Trees : HexFeature.None), new List<HexCell?>(), radius, radius, seed, spots.All.ToList(), place).Extract(HexCoord.Zero, radius);
            var session = new CombatSession(arena, foes.Prepend(hero), Rules.ToRules(), random) { Wind = (HexDirection)(seed % 6) };
            session.Start();
            for (int turn = 0; turn < 400 && !session.IsOver && session.Current is { } current; turn++)
            {
                MonsterBrain.PlayTurn(session, current);
            }

            won += session.Outcome == CombatOutcome.Victory ? 1 : 0;
            hp += System.Math.Max(0, hero.Hp);
            rounds += session.Round;
        }

        return new Tally(won, hp / BalanceFights, rounds / BalanceFights);
    }
}
