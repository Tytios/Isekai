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
/// Les groupes d'aventuriers que la guilde forme quand d'autres ont péri, et ce qu'ils vendent. Le reste de
/// ce qui tient le monde en équilibre est dans <see cref="Simulation.Living.LivingWorld"/>, montré par
/// <c>WorldController.Living.cs</c>.
/// </summary>
public partial class WorldController
{
    /// <summary>Nombre de groupes d'aventuriers que la guilde cherche à maintenir.</summary>
    [ExportGroup("Directeur du monde")]
    [Export(PropertyHint.Range, "0,8")]
    public int WantedParties { get; set; } = 3;

    /// <summary>Délai (s) avant qu'un nouveau groupe se forme après la perte d'un autre.</summary>
    [Export]
    public float PartyFormingDelay { get; set; } = 120f;

    private double _nextPartyAt = 60;

    /// <summary>Repaires connus (zone faite à la main et chunks chargés) et leur espèce d'origine.</summary>
    private readonly Dictionary<HexCoord, MonsterResource> _activeLairs = new();

    /// <summary>Groupes d'aventuriers qui ont péri (noms) : ils ne reviennent plus.</summary>
    private readonly HashSet<string> _deadParties = new();

    /// <summary>Groupes formés en cours de partie (sauvegardés).</summary>
    private readonly List<RecruitedPartySave> _recruited = new();

    Market IVillageHost.Market => Market;

    /// <summary>Un groupe d'aventuriers a péri : il ne reviendra pas, la guilde en recrutera un autre.</summary>
    private void PartyPerished(string name)
    {
        _deadParties.Add(name);
        _recruited.RemoveAll(p => p.Name == name);
        _living?.Companies.Perish(name, Today);
        _nextPartyAt = System.Math.Max(_nextPartyAt, _time + PartyFormingDelay);
        Log.Info(LogCategory, $"{name} a péri. La guilde cherchera de nouvelles recrues.");
        _rumors.Spread($"{name} : on ne les a jamais revus de la chasse. On a gardé leur table, au cas où.");
    }

    /// <summary>Quand il manque des groupes, la guilde en forme un nouveau au village.</summary>
    private void FormParty()
    {
        if (Village is null || _time < _nextPartyAt || _parties.Count(p => p.RemotePeer is null) >= WantedParties)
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
        _living?.Companies.Adopt(saved.Name, saved.Members.Count);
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

    /// <summary>Un groupe qui a vaincu des monstres revend leur butin, puis s'équipe avec l'argent.</summary>
    private void SellPartyLoot(string party, List<WorldMonster> pack)
    {
        List<WorldMonster> dead = pack.Where(m => !_monsters.Contains(m)).ToList();
        if (_living is not { } living || dead.Count == 0 || living.TownNear(dead[0].Home) is not { } town)
        {
            return;
        }

        dead.ForEach(m => living.SellLoot(party, living.Towns[town], m.Data.Id, 1, _lifeRandom));
        living.BuyGear(party, living.Towns[town], _lifeRandom);
    }
}
