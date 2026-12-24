using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Directeur du monde (demande de l'auteur du 14/12/2026) : il recense les monstres, fait grandir
/// les meutes, affiche à la guilde des quêtes d'abattage ou de pénurie, tient le marché, et forme
/// de nouveaux groupes d'aventuriers quand d'autres ont péri. Les décisions sont dans
/// <see cref="WorldDirector"/> (simulation) ; ce fichier applique au monde ce qu'il décide.
/// </summary>
public partial class WorldController
{
    /// <summary>Temps de jeu (s) entre deux revues du directeur.</summary>
    [ExportGroup("Directeur du monde")]
    [Export]
    public float DirectorInterval { get; set; } = 30f;

    /// <summary>Chance (sur 100) qu'une espèce qui a de la place fasse un petit, à chaque revue.</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int BreedChance { get; set; } = 35;

    /// <summary>Nombre de groupes d'aventuriers que la guilde cherche à maintenir.</summary>
    [Export(PropertyHint.Range, "0,8")]
    public int WantedParties { get; set; } = 3;

    /// <summary>Délai (s) avant qu'un nouveau groupe se forme après la perte d'un autre.</summary>
    [Export]
    public float PartyFormingDelay { get; set; } = 120f;

    private int _questsReviewedDay = -1;
    private double _nextDirectorAt = 8;
    private double _marketRelaxedAt;
    private double _nextPartyAt = 60;

    /// <summary>Repaires connus (zone faite à la main et chunks chargés) et leur espèce d'origine.</summary>
    private readonly Dictionary<HexCoord, MonsterResource> _activeLairs = new();

    /// <summary>Groupes d'aventuriers qui ont péri (noms) : ils ne reviennent plus.</summary>
    private readonly HashSet<string> _deadParties = new();

    /// <summary>Groupes formés en cours de partie (sauvegardés).</summary>
    private readonly List<RecruitedPartySave> _recruited = new();

    Market IVillageHost.Market => Market;

    private void ThinkDirector()
    {
        if (_time < _nextDirectorAt)
        {
            return;
        }

        _nextDirectorAt = _time + DirectorInterval;
        _settlements.ForEach(s => s.Market.Relax(_time - _marketRelaxedAt));
        _marketRelaxedAt = _time;

        List<SpeciesCensus> census = Census();
        Breed(census);
        if (_questsReviewedDay != DayClock.Day(PlaySeconds))
        {
            // La guilde affiche le matin, pas toutes les trente secondes.
            _questsReviewedDay = DayClock.Day(PlaySeconds);
            ReviewQuests(census);
        }

        FormParty();
    }

    /// <summary>Recensement : monstres vivants et repaires connus, par espèce (évolutions comprises).</summary>
    private List<SpeciesCensus> Census()
    {
        var lairs = _activeLairs.GroupBy(kv => LairSpecies(kv.Value, kv.Key)).ToDictionary(g => g.Key, g => g.Count());
        var species = lairs.Keys.Concat(_monsters.Select(m => m.Data)).Distinct();
        return species
            .Select(s => new SpeciesCensus(s.Id, s.Plural, _monsters.Count(m => m.Data == s), lairs.GetValueOrDefault(s), s.Level))
            .OrderBy(s => s.Id, System.StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Les meutes qui ont de la place font des petits, hors de la vue du héros.</summary>
    private void Breed(List<SpeciesCensus> census)
    {
        foreach (SpeciesCensus species in census.Where(WorldDirector.ShouldBreed))
        {
            // Les gros solitaires territoriaux (loup alpha) ne vivent pas en meute.
            if (_monsters.FirstOrDefault(m => m.Data.Id == species.Id)?.Data.TerritoryRadius > 0 || _activeLairs.Values.Any(d => d.Id == species.Id && d.TerritoryRadius > 0))
            {
                continue;
            }

            if (_lifeRandom.Next(0, 100) >= BreedChance)
            {
                continue;
            }

            // Un repaire chargé, habité, et une dalle libre à côté.
            var candidates = _activeLairs
                .Where(kv => LairSpecies(kv.Value, kv.Key).Id == species.Id && _map.Contains(kv.Key) && !_fog.IsVisible(kv.Key))
                .Where(kv => _monsters.Any(m => m.Home == kv.Key && !m.Busy))
                .Select(kv => kv.Key)
                .ToList();
            if (candidates.Count == 0)
            {
                continue;
            }

            HexCoord lair = candidates[_lifeRandom.Next(0, candidates.Count)];
            HexCoord? spot = lair.Neighbors().Where(c => _map.IsWalkable(c) && c != _heroCell && _monsters.All(m => m.Cell != c) && PartyAt(c) is null && !_fog.IsVisible(c)).Cast<HexCoord?>().FirstOrDefault();
            if (spot is { } cell)
            {
                SpawnMonster(LairSpecies(_activeLairs[lair], lair), lair, cell, offspring: true);
                Log.Info(LogCategory, $"Naissance : un petit au repaire {lair} ({species.Name}, {species.Population + 1} recensés).");
            }
        }
    }

    /// <summary>Le directeur met à jour les quêtes urgentes de la guilde (espèce trop nombreuse, pénurie).</summary>
    private void ReviewQuests(List<SpeciesCensus> census)
    {
        var goods = _itemsById.Values
            .Where(i => i.Price > 0)
            .Select(i => new GoodsCensus(i.Id, i.Name, i.Price, Market.Scarcity(i.Id)))
            .ToList();
        var posted = _guild.Quests.Where(q => _guild.IsPosted(q.Id)).ToList();
        var inProgress = _guild.ActiveQuests.Select(q => q.Id).ToHashSet();
        DirectorReview review = WorldDirector.Review(census, goods, posted, inProgress);

        foreach (string id in review.Withdraw)
        {
            _guild.Withdraw(id);
            OwnerOf(id)?.Board.Remove(id);
            Log.Info(LogCategory, $"Directeur : annonce retirée ({id}).");
        }

        foreach (QuestDefinition quest in review.Post)
        {
            bool fresh = posted.All(p => p.Id != quest.Id);
            if (_guild.Post(quest) && fresh)
            {
                // Sans un mot au milieu des bois : on découvre le papier rouge en passant à la guilde.
                OwnerOf(quest.Id)?.Board.Pin(quest.Id);
                Log.Info(LogCategory, $"Directeur : nouvelle annonce « {quest.Title} ».");
            }
        }
    }

    /// <summary>Un groupe d'aventuriers a péri : il ne reviendra pas, la guilde en recrutera un autre.</summary>
    private void PartyPerished(string name)
    {
        _deadParties.Add(name);
        _recruited.RemoveAll(p => p.Name == name);
        _nextPartyAt = System.Math.Max(_nextPartyAt, _time + PartyFormingDelay);
        Log.Info(LogCategory, $"{name} a péri. La guilde cherchera de nouvelles recrues.");
        _rumors.Spread($"{name} n'est jamais revenu de la chasse. On a gardé leur table, au cas où.");
    }

    /// <summary>Quand il manque des groupes, la guilde en forme un nouveau au village.</summary>
    private void FormParty()
    {
        if (Village is null || _time < _nextPartyAt || !WorldDirector.ShouldFormParty(_parties.Count(p => p.RemotePeer is null), WantedParties))
        {
            return;
        }

        List<AdventurerResource> templates = Parties.SelectMany(p => p.Members).Where(m => m.Visual is not null).Distinct().ToList();
        if (templates.Count == 0)
        {
            return;
        }

        var taken = _parties.Select(p => p.Data.Name).Concat(_deadParties).ToList();
        var names = _parties.SelectMany(p => p.Members.Select(m => m.Data.Name)).ToList();
        int size = _lifeRandom.Next(2, 4);
        var recruits = new List<RecruitSave>();
        for (int i = 0; i < size; i++)
        {
            // Des métiers variés tant qu'il en reste.
            List<AdventurerResource> pool = templates.Where(t => recruits.All(r => r.TemplateId != t.Id)).DefaultIfEmpty(templates[0]).ToList();
            AdventurerResource template = pool[_lifeRandom.Next(0, pool.Count)];
            string name = AdventurerNames.Recruit(_lifeRandom, TradeOf(template), names);
            names.Add(name);
            recruits.Add(new RecruitSave(template.Id, name, System.Math.Max(1, template.Level + _lifeRandom.Next(-1, 2))));
        }

        var party = new RecruitedPartySave(AdventurerNames.Company(_lifeRandom, taken), recruits);
        _recruited.Add(party);
        SpawnRecruitedParty(party);
        _nextPartyAt = _time + PartyFormingDelay;
        Log.Info(LogCategory, $"La guilde forme {party.Name} ({string.Join(", ", recruits.Select(r => r.Name))}).");
        _rumors.Spread($"Un nouveau groupe s'est formé : {party.Name}. Il y a {string.Join(", ", recruits.Select(r => r.Name))}.");
    }

    /// <summary>Le métier d'un modèle d'aventurier : « Brann le Barbare » → « le Barbare ».</summary>
    private static string TradeOf(AdventurerResource template)
    {
        int space = template.Name.IndexOf(' ');
        return space > 0 ? template.Name[(space + 1)..] : template.Name;
    }

    /// <summary>Recrée au village un groupe formé en cours de partie (nouveau ou chargé).</summary>
    private void SpawnRecruitedParty(RecruitedPartySave saved)
    {
        var templates = Parties.SelectMany(p => p.Members).GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First());
        var data = new AdventurerPartyResource { Name = saved.Name, Start = new Vector2I(VillageCell.Q, VillageCell.R), Temper = (PartyTemper)(saved.Name.Sum(c => c) % 3) };
        foreach (RecruitSave recruit in saved.Members)
        {
            if (!templates.TryGetValue(recruit.TemplateId, out AdventurerResource? template))
            {
                continue;
            }

            // Une recrue reprend le métier (cartes, apparence) de son modèle, avec son nom et son niveau.
            var member = (AdventurerResource)template.Duplicate();
            member.Name = recruit.Name;
            int gap = recruit.Level - template.Level;
            member.Level = recruit.Level;
            member.MaxHp = System.Math.Max(10, template.MaxHp + gap * 4);
            data.Members.Add(member);
        }

        if (data.Members.Count > 0)
        {
            SpawnParty(data);
        }
    }

    /// <summary>Un groupe qui a vaincu des monstres revend leur butin : l'offre augmente au marché.</summary>
    private void SellPartyLoot(List<WorldMonster> pack)
    {
        foreach (WorldMonster dead in pack.Where(m => !_monsters.Contains(m)))
        {
            foreach (LootEntryResource entry in dead.Data.Loot)
            {
                if (entry.Item is { Price: > 0 } item && _lifeRandom.Next(0, 100) < entry.Chance * 100)
                {
                    Market.Sold(item.Id, System.Math.Max(1, entry.Min));
                }
            }
        }
    }

    /// <summary>Le monde a tourné pendant l'absence du joueur : quelques revues du directeur d'un coup.</summary>
    private void CatchUpDirector()
    {
        if (IsGuest)
        {
            return;
        }

        int reviews = System.Math.Min(10, (int)(_catchUpSeconds / DirectorInterval));
        for (int i = 0; i < reviews; i++)
        {
            _nextDirectorAt = 0;
            _nextPartyAt = 0;
            ThinkDirector();
        }

        _settlements.ForEach(s => s.Market.Relax(_catchUpSeconds));
        _nextDirectorAt = _time + DirectorInterval;
    }
}
