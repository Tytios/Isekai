using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>Contrôles des contrats à condition et des nuits au bivouac.</summary>
public partial class WorldController
{
    private void ProbeClauses()
    {
        Probe(Catalog.Clauses.Count >= 10 && Catalog.Clauses.All(c => c.Short.Length > 0 && c.Notes.Length > 0) && Catalog.Clauses.Select(c => c.Kind).Distinct().Count() == Catalog.Clauses.Count, "une clause est vide ou en double");
        _guild.ActiveQuests.ToList().ForEach(q => _guild.Abandon(q.Id));
        QuestDefinition hunt = _guild.Quests.First(q => q.Kind == QuestKind.Hunt && q.MinRank == AdventurerRank.F && !q.Urgent);
        ClauseDefinition clean = ClauseRules.First(c => c.Kind == ClauseKind.Untouched);
        Probe(_guild.Accept(hunt.Id, _inventory, PlaySeconds), "la chasse d'essai est refusée");
        Probe(ClauseOf(hunt) is null, "un papier déjà pris gagne une clause");
        _clauses.Take(hunt.Id, clean);
        var slain = new HashSet<string> { hunt.TargetId };
        _facts = new FightFacts { HitsTaken = 2 };
        Probe(JudgeClauses(slain).Count() == 1 && ClauseOf(hunt) is { Kept: false }, "une clause ratée est comptée tenue, ou on n'en dit rien");
        _facts = new FightFacts();
        Probe(JudgeClauses(slain).Count() == 1 && ClauseOf(hunt) is { Kept: true } && ReadPaper(hunt.Id) is { Note.Length: > 0 }, "une clause tenue ne compte pas");
        Probe(new ClauseBook(CaptureSave().Guild.Clauses).Of(hunt.Id) is { Kept: true }, "la clause n'est pas sauvegardée");
        Enumerable.Range(0, _guild.CountOf(hunt)).ToList().ForEach(_ => _guild.RecordKill(hunt.TargetId));
        int before = _purse.Copper, price = _guild.GoldOf(hunt) + _fates.GoldFor(hunt) - hunt.RewardGold;
        Probe(TurnInQuest(hunt.Id) is not null && _purse.Copper == before + price + clean.BonusOn(price) && _clauses.Of(hunt.Id) is null, "la prime d'une clause tenue n'est pas payée");
    }

    private async Task ProbeBivouac()
    {
        async Task Night(bool woken)
        {
            _campMenu.Hide();
            SleepOutside(woken);
            ulong limit = Time.GetTicksMsec() + 15000;
            while (_changingRoom && Time.GetTicksMsec() < limit)
            {
                await Frames(2);
            }
        }

        _choiceMenu.Close();
        if (InHamlet || InGuild)
        {
            return;
        }

        HexCoord wild = _monsters.Where(m => m.Herd is not null && !InVillage(m.Cell)).SelectMany(m => HexCoord.Ring(m.Cell, 3)).Append(_heroCell).First(c => _map.IsWalkable(c) && !InVillage(c));
        StandOn(wild);
        MoveCamp(CampSpotNearHero() ?? _camp);
        _inventory.Add("travel_ration", 1);
        _supper = "travel_ration";
        string blade = _loadout.MainHand!.Id;
        _upkeep.Use(blade, SolidityOf(blade), SolidityOf(blade) / 2);
        int worn = _upkeep.Left(blade, SolidityOf(blade)), rations = _inventory.Count("travel_ration");
        _heroHp = 5;
        _caredAt = -1;
        OpenCamp();
        Probe(ReadBivouac() is { CanCare: true, Care: not null }, "le feu ne propose pas d'entretenir une arme usée");
        CareNow();
        int kept = _upkeep.Left(blade, SolidityOf(blade));
        Probe(kept > worn && !ReadBivouac().CanCare, "entretenir au camp ne fait rien");
        CareNow();
        Probe(_upkeep.Left(blade, SolidityOf(blade)) == kept, "on entretient deux fois dans la même soirée");
        await Night(false);
        Probe(_heroHp == MaxHeroHp && _inventory.Count("travel_ration") == rations - 1 && _upkeep.Left(blade, SolidityOf(blade)) > worn, "une nuit bien nourri ne remet pas d'aplomb");
        Probe(System.Math.Abs(WorldHour - WakeHour) < 0.2 && _campMenu.IsOpen, "on ne se réveille pas au matin, devant le feu");
        _campMenu.Hide();
        if (_combat is not null)
        {
            // Une bête du coin a attaqué dès le réveil (ordinateur chargé) : on la bat d'abord, puis on se recouche.
            _heroHp = MaxHeroHp;
            await PlayFight(40);
            _choiceMenu.Close();
        }

        _supper = string.Empty;
        _heroHp = 5;
        await Night(true);
        Probe(_combat is not null && WorldHour < 5 && _heroHp > 5 && _heroHp < MaxHeroHp, $"la bête qui réveille ne se bat pas ({WorldHour:0.0} h, {_heroHp} PV)");
        _heroHp = MaxHeroHp;
        await PlayFight(40);
        _choiceMenu.Close();
        Hud.HideNotice();
    }
}
