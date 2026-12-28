using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Contrôles des bêtes de région et des grandes bêtes rares (§9.3, §9.4).</summary>
public partial class WorldController
{
    /// <summary>« --show=trace:old_root » : devant la première trace de cette bête.</summary>
    private void ShowTraceOf(string id)
    {
        GreatBeastResource great = Catalog.Greats.First(g => g.Beast!.Id == id);
        StandOn(GreatSpot(great));
        TickGreats();
        Node3D view = _traces[GreatSpot(great)];
        _heroView.SnapTo(Grid.OnGround(view.GlobalPosition + new Vector3(1.6f, 0f, 3.8f)));
        _heroView.FaceNow(view.GlobalPosition);
        _engageAllowedAt = double.MaxValue;
        CameraRig.SnapTo(_heroView.GlobalPosition);
        RefreshFog(force: true);
        view.Visible = true;
    }

    /// <summary>Le carnet de collection : chaque page se remplit, se montre une fois, et paie.</summary>
    private async Task ProbeCollection()
    {
        CollectionSave before = _collection;
        Villager keeper = _settlements.Where(s => s.Hamlet is not null || s.Villagers.Count > 0).SelectMany(s => s.Villagers).First(v => v.Data.Id == PageKeeper);
        Probe(!PageChoices(keeper).Any() || PagesToShow.Any(), "on montre une page vide");
        foreach (CollectionPageResource page in Catalog.Collection)
        {
            IReadOnlyList<string> entries = page.ToPage(Catalog.Monsters).Entries;
            Probe(entries.Count > 1 && page.Gifts.Keys.All(_itemsById.ContainsKey) && page.Words.Length > 0, $"{page.Id} : page vide, ou récompense inconnue");
            Probe(page.Kind == CollectionKind.Beasts || entries.All(id => page.Kind == CollectionKind.Fish ? Catalog.Fish.Any(f => f.Item.Id == id) : Catalog.Gathering.Any(g => g.ItemId == id)), $"{page.Id} : quelque chose qu'on ne trouve nulle part");
            foreach (string id in entries)
            {
                switch (page.Kind)
                {
                    case CollectionKind.Beasts: _bestiary.RecordKill(id); break;
                    case CollectionKind.Fish: _fishLog.Best[id] = 30; break;
                    default: _collection = Collection.Find(_collection, id, 1); break;
                }
            }

            int copper = _purse.Copper;
            Probe(PageChoices(keeper).Count() == 1 && PageChoices(keeper).Single().Action()?.Contains(page.Words) == true && _purse.Copper == copper + page.Copper, $"{page.Id} : la page pleine ne se montre pas");
            Probe(!PageChoices(keeper).Any(), $"{page.Id} se montre deux fois");
        }

        HashSet<string> paged = Catalog.Collection.SelectMany(p => p.ToPage(Catalog.Monsters).Entries).ToHashSet();
        Probe(Catalog.Monsters.All(m => paged.Contains(m.Id)) && Catalog.Fish.All(f => paged.Contains(f.Item.Id)) && Catalog.Gathering.All(g => paged.Contains(g.ItemId)), "une bête, un poisson ou une plante n'a pas de page");
        foreach (CollectionKind kind in System.Enum.GetValues<CollectionKind>())
        {
            _bestiaryMenu.Page = kind;
            OpenBestiary();
            await Frames(2);
            Probe(_bestiaryMenu.IsOpen, $"le carnet ne s'ouvre pas sur {kind}");
            _bestiaryMenu.Visible = false;
        }

        _bestiaryMenu.Page = CollectionKind.Beasts;
        _collection = before;
    }

    private async Task ProbeGreats()
    {
        _tutorial.Skip();
        foreach (Settlement town in _settlements.Where(s => s.Data.IsFallen))
        {
            List<MonsterResource> kin = Catalog.Monsters.Where(m => m.Region == town.Data.Id && !m.IsBoss).ToList();
            Probe(kin.Count >= 2 && kin.All(m => _preyLairs.ContainsKey((town.Data.Id, m.Id))), $"{town.Data.Id} : une bête du coin n'a pas de repaire tout près");
            ChunkCoord home = ChunkCoord.Of(town.Cell, ChunkSize);
            Probe(home.Around(1).SelectMany(WildLairs).Any(l => l.Data.Region == town.Data.Id), $"{town.Data.Id} : aucune bête du coin dans les terres sauvages");
            Probe(home.Around(3).SelectMany(WildLairs).All(l => l.Data.Region.Length == 0 || l.Data.Region == town.Data.Id || l.Cell.DistanceTo(town.Cell) > RegionRadius + 2), $"{town.Data.Id} : des bêtes d'une autre région");
            Probe(home.Around(3).SelectMany(WildLairs).All(l => !l.Data.IsBoss || l.Data.Region.Length == 0), $"{town.Data.Id} : une grande bête parmi les repaires");
        }

        foreach (GreatBeastResource great in Catalog.Greats)
        {
            string id = great.Beast!.Id;
            IReadOnlyList<HexCoord> trail = TrailOf(great);
            if (trail.Count == 0 || great.Trace is null || great.MasterCard is null || great.RarePiece is null)
            {
                Probe(false, $"{id} : ni piste, ni trace, ni récompense");
                continue;
            }

            Probe(great.Signs.Length == GreatBeasts.Traces && GreatFacts().Any(r => r.Subject == GreatRumor + id && !r.Text.Contains('{')), $"{id} : une trace n'a rien à dire, ou personne n'en parle");
            for (int i = 0; i < GreatBeasts.Traces; i++)
            {
                StandOn(trail[i]);
                RefreshFog(force: true);
                TickGreats();
                Probe(_traces.TryGetValue(trail[i], out Node3D? trace), $"{id} : la trace {i + 1} n'est pas là");
                Vector3 at = trace!.GlobalPosition;
                Probe(TraceOffer(at) is not null, $"{id} : la trace {i + 1} ne s'examine pas");
                ReadTrace(great, trace);
                Probe(_choiceMenu.IsOpen, $"{id} : la trace {i + 1} ne raconte rien");
                await Frames(1);
                _choiceMenu.Close();
                Probe(TraceOffer(at) is null && GreatFacts().All(r => r.Subject != GreatRumor + id), $"{id} : la trace {i + 1} se relit, ou la rumeur court encore");
                Probe(TrailsOnMap().Any(t => t.Cell == trail[i + 1]), $"{id} : la suite de la piste n'est pas sur la carte");
            }

            StandOn(HexCoord.Range(trail[^1], 8).Where(c => c.DistanceTo(trail[^1]) >= 7 && trail.Take(GreatBeasts.Traces).All(t => t.DistanceTo(c) > 5) && IsLand(c)).OrderBy(c => c.Q).ThenBy(c => c.R).First());
            RefreshFog(force: true);
            TickGreats();
            WorldMonster? beast = _monsters.FirstOrDefault(m => m.Data == great.Beast);
            Probe(beast is { IsMaster: true } && beast.Cell == trail[^1], $"{id} n'est pas au bout de sa piste");
            Probe(trail.All(c => !_traces.ContainsKey(c)), $"{id} : sa dernière trace reste derrière elle");
            if (beast is null)
            {
                continue;
            }

            var pack = new List<WorldMonster> { beast };
            FightPlan plan = PlanFight(pack, beast, 1);
            Probe(plan.Waves.Sum(w => w.Count) == great.KinCount && plan.Goal is null, $"{id} : ceux qu'elle appelle ne sont pas prévus");
            plan.Waves.SelectMany(w => w).ToList().ForEach(m => m.View.QueueFree());

            // Un combat gagné d'avance : seul ce qui suit nous intéresse.
            Combatant hero = new(0, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, System.Array.Empty<Simulation.Cards.CardDefinition>(), new SeededRandom(1), new AiProfile());
            Combatant foe = new(1, beast.DisplayName, id, Team.Monsters, 1, 10, 10, new HexCoord(2, 0), System.Array.Empty<Simulation.Cards.CardDefinition>(), new SeededRandom(1), new AiProfile());
            var arena = new HexMap();
            foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 3))
            {
                arena[cell] = new HexCell(HexTerrain.Grass);
            }

            var session = new CombatSession(arena, new[] { hero, foe }, Rules.ToRules(), new SeededRandom(1));
            session.Start();
            session.DealDamage(hero, foe, 99);
            _monsters.Remove(beast);
            beast.View.QueueFree();
            SettleGreat(session, new Dictionary<Combatant, WorldMonster> { [foe] = beast });
            Probe(_choiceMenu.IsOpen && OwnsItem(great.RarePiece.Id) && !_progress.TryAddToCollection(great.MasterCard.Id), $"{id} : sa pièce ou sa compétence manque");
            _choiceMenu.Close();
            TickGreats();
            Probe(!GreatBeasts.IsAbout(GreatState(great), Today) && _monsters.All(m => m.Data != great.Beast) && TrailsOnMap().All(t => t.Cell != trail[^1]), $"{id} est encore là après sa chute");
            await Frames(1);
        }

        Probe(MissingRares().All(i => Catalog.Greats.All(g => g.RarePiece != i)), "la pièce d'une grande bête peut sortir d'un coffre");
        _greats.Clear();
    }

    /// <summary>La bête qui te bat (§9.4 bis) : elle rôde, elle gagne, elle s'en va ; un jour elle tombe et ne revient pas.</summary>
    private async Task ProbeRival()
    {
        _tutorial.Skip();
        GreatBeastResource rival = Catalog.Rival!;
        string id = rival.Beast!.Id;
        _greats.Remove(id);
        Probe(_wildSpecies.All(m => m.Id != id), "la bête qui te bat a des petits dans les terres sauvages");
        HexCoord? spot = Haunt();
        Probe(spot is { } near && near.DistanceTo(_settlements[0].Cell) is >= GreatBeasts.NearestHaunt and <= GreatBeasts.FarthestHaunt, "elle ne rôde pas près du village");
        _here = _settlements[0];
        Probe(RivalFacts().Count() == 1, "personne n'en parle à la taverne");
        StandOn(HexCoord.Range(spot!.Value, 8).Where(c => c.DistanceTo(spot.Value) >= 7 && IsLand(c) && !InVillage(c)).OrderBy(c => c.Q).ThenBy(c => c.R).First());
        RefreshFog(force: true);
        TickGreats();
        WorldMonster? beast = _monsters.FirstOrDefault(IsRival);
        Probe(beast is { IsMaster: true } && beast.Cell.DistanceTo(spot.Value) <= 1, "elle n'est pas là où elle rôde");
        if (beast is null)
        {
            return;
        }

        (Combatant, CombatSession) Bout(int toHero, int toBeast)
        {
            Combatant hero = new(0, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, System.Array.Empty<Simulation.Cards.CardDefinition>(), new SeededRandom(1), new AiProfile());
            Combatant foe = new(1, beast.DisplayName, id, Team.Monsters, 1, 100, 10, new HexCoord(2, 0), System.Array.Empty<Simulation.Cards.CardDefinition>(), new SeededRandom(1), new AiProfile());
            var arena = new HexMap();
            foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 3))
            {
                arena[cell] = new HexCell(HexTerrain.Grass);
            }

            var session = new CombatSession(arena, new[] { hero, foe }, Rules.ToRules(), new SeededRandom(1));
            session.Start();
            session.DealDamage(hero, foe, toBeast);
            session.DealDamage(foe, hero, toHero);
            return (foe, session);
        }

        (Combatant victor, CombatSession lost) = Bout(99, 30);
        var foes = new Dictionary<Combatant, WorldMonster> { [victor] = beast };
        Probe(SparesHero(lost, foes), "elle achève le héros");
        SettleRival(lost, foes, spared: true);
        Probe(_choiceMenu.IsOpen && GreatState(rival) is { Step: 1, Slain: 0, Best: > 0 } && !_monsters.Any(IsRival), "une défaite contre elle ne laisse rien, ou elle reste là");
        _choiceMenu.Close();
        Probe(!RivalFacts().Any(), "on la présente à qui l'a déjà rencontrée");

        (Combatant beaten, CombatSession won) = Bout(0, 999);
        SettleGreat(won, new Dictionary<Combatant, WorldMonster> { [beaten] = beast });
        Probe(_choiceMenu.IsOpen && OwnsItem(rival.RarePiece!.Id) && !RivalAbout, "une fois battue, elle ne donne rien ou elle est encore là");
        _choiceMenu.Close();
        TickGreats();
        Probe(!_monsters.Any(IsRival), "elle revient après sa chute");
        _greats.Remove(id);
        await Frames(1);
    }
}
