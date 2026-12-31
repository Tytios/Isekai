using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La carrière d'aventurier : la guilde classe le héros d'après les cartes qu'il joue (<see cref="Career"/>), et
/// des groupes cherchent chaque jour une classe précise (<see cref="PartyRequests"/>). Accepté, le héros part avec
/// eux abattre un alpha ; ils restent à ses côtés jusqu'à la fin de la chasse.
/// </summary>
public partial class WorldController
{
    /// <summary>Un alpha est plus grand que les siens.</summary>
    private const float AlphaScale = 1.22f;

    private Career _career = new();
    private GuildCardMenu _cardMenu = null!;
    private GroupRequestsMenu _requestsMenu = null!;
    private GroupHunt? _hunt;
    private WorldParty? _huntParty;
    private string? _lastHunt;
    private int _questsDone;
    private int _groupHunts;
    private double _nextHuntCheckAt;

    private void SetUpCareer()
    {
        _cardMenu = new GuildCardMenu { Name = "GuildCardMenu" };
        AddChild(_cardMenu);
        _requestsMenu = new GroupRequestsMenu { Name = "GroupRequestsMenu" };
        AddChild(_requestsMenu);
        _requestsMenu.Closed += () =>
        {
            RefreshExplorationHud();
            SaveNow();
        };
    }

    private void LoadCareer(SaveGame save)
    {
        (_questsDone, _groupHunts, _lastHunt, _hunt) = (save.Hero.QuestsDone, save.Hero.GroupHunts, save.World.LastHunt, save.World.Hunt);
        _career = new Career(save.Hero.Career);
        if (save.Hero.Career is null)
        {
            // Partie d'avant la carte d'aventurier : on relit ce que le héros a joué jusqu'ici.
            foreach (CardResource card in _progress.Collection.Select(id => _cardsById.GetValueOrDefault(id)).OfType<CardResource>())
            {
                for (int i = Math.Min(40, _progress.Card(card.Id).Uses); i > 0; i--)
                {
                    _career.Record(card.Family, card.ToDefinition());
                }
            }
        }
    }

    private void OpenGuildCard()
    {
        StopWalking();
        _cardMenu.Open(new GuildCardFacts(Hero.Name, Hero.Portrait, _progress.Level, _career, _guild, Species.Sum(m => _bestiary.Kills(m.Id)), _questsDone, _groupHunts, _hunt is null ? null : HuntText()));
    }

    // ───────────────────────────── Panneau des groupes ─────────────────────────────

    private IReadOnlyList<PartyRequest> TodaysRequests()
        => PartyRequests.ForDay(Today, Seed, _progress.Level, Species.Except(Outlaws).Where(m => m.Visual is not null && !m.IsBoss && m.Region.Length == 0).Select(m => new Quarry(m.Id, m.Name, m.Level)).ToList());

    private void OpenRequests()
    {
        StopWalking();
        _requestsMenu.Open(Hall?.Board.Press, _career.Title, ReadRequests, AnswerRequest, LeaveHunt);
    }

    private IReadOnlyList<GroupRequestEntry> ReadRequests()
    {
        var entries = TodaysRequests()
            .Where(r => r.Id != _lastHunt && r.Id != _hunt?.Request.Id)
            .Select(r => new GroupRequestEntry(r.Id, RequestPaper(r), Career.Name(r.Role), GuildCardMenu.RoleColor(r.Role), RequestRefusal(r), false))
            .ToList();
        if (_hunt is { } hunt)
        {
            entries.Insert(0, new GroupRequestEntry(hunt.Request.Id, RequestPaper(hunt.Request), Career.Name(hunt.Request.Role), GuildCardMenu.RoleColor(hunt.Request.Role), null, true));
        }

        return entries.Take(PartyRequests.PerDay).ToList();
    }

    private string? RequestRefusal(PartyRequest request)
        => IsGuest ? "En partie à deux, c'est l'hôte qui forme les groupes."
            : _hunt is not null ? "Tu as déjà un groupe."
            : !_career.IsKnown ? "La guilde ne t'a pas encore assez vu te battre."
            : !_career.LeansTo(request.Role) ? $"Ta carte ne dit pas « {Career.Name(request.Role).ToLowerInvariant()} » ({_career.Share(request.Role) * 100:0} %, il en faut {Career.LeaningShare * 100:0})."
            : null;

    private PaperText RequestPaper(PartyRequest request)
    {
        QuestNotesResource? notes = Hall?.Board.Notes;
        return new PaperText(
            request.Id,
            $"{Career.Name(request.Role)} demandé",
            notes?.RoleAd((int)request.Role, request.Seed) ?? string.Empty,
            $"{request.QuarryName} alpha, niv. {request.Level}",
            $"{Coins.Text(request.Copper)}, {request.Xp} XP",
            notes?.GroupName(request.Seed) ?? "Un groupe",
            request.Seed % 3,
            (AdventurerRank)(int)MonsterRanks.OfLevel(request.Level),
            RequestRefusal(request) is null || request.Id == _hunt?.Request.Id) { Seed = request.Seed };
    }

    private string AnswerRequest(string id)
    {
        if (TodaysRequests().FirstOrDefault(r => r.Id == id) is not { } request || RequestRefusal(request) is not null)
        {
            return "Le groupe est déjà parti.";
        }

        HexCoord spot = HuntSpot(request.Bearing, request.Distance);
        _hunt = new GroupHunt(request, spot.Q, spot.R);
        _lastHunt = request.Id;
        GatherHuntParty();
        Log.Info(LogCategory, $"Chasse en groupe acceptée : {request.QuarryId} alpha en {spot}, classe {request.Role}.");
        SaveNow();
        return $"« Un {Career.Name(request.Role).ToLowerInvariant()}, enfin ! » Ton groupe t'attend devant le hameau. {HuntText()}.";
    }

    private string LeaveHunt()
    {
        if (_hunt is null)
        {
            return string.Empty;
        }

        DisbandHunt();
        SaveNow();
        return "« Dommage. On commençait à retenir ton nom. » Le groupe repart sans toi.";
    }

    // ───────────────────────────── La chasse ─────────────────────────────

    /// <summary>Terre ferme la plus proche du point annoncé, hors des lieux sûrs.</summary>
    private HexCoord HuntSpot(int bearing, int distance)
    {
        Vector2 way = Vector2.Right.Rotated(Mathf.DegToRad(bearing));
        HexCoord aim = Grid.WorldToCell(Grid.CellToWorld(VillageCell) + (new Vector3(way.X, 0f, way.Y) * distance * (Grid.CellToWorld(HexCoord.Zero) - Grid.CellToWorld(HexCoord.Zero.Neighbors().First())).Length()));
        return HexCoord.Range(aim, 5)
            .Where(c => _world.CellAt(c).IsWalkable && !InCampZone(c) && c.DistanceTo(VillageCell) > 4 && !_ruins.Contains(c))
            .OrderBy(c => c.DistanceTo(aim)).ThenBy(c => c.Q).ThenBy(c => c.R)
            .DefaultIfEmpty(aim)
            .First();
    }

    /// <summary>« Loup alpha : au nord-est, à 6 dalles ».</summary>
    private string HuntText()
    {
        if (_hunt is not { } hunt)
        {
            return string.Empty;
        }

        return $"{hunt.Request.QuarryName} alpha : {WayTo(new HexCoord(hunt.Q, hunt.R))}";
    }

    /// <summary>« au nord-est, à 60 m ».</summary>
    private string WayTo(HexCoord spot)
    {
        Vector3 way = Grid.CellToWorld(spot) - Grid.CellToWorld(_heroCell);
        string[] winds = { "à l'est", "au sud-est", "au sud", "au sud-ouest", "à l'ouest", "au nord-ouest", "au nord", "au nord-est" };
        string wind = winds[Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(way.Z, way.X) / (Mathf.Tau / 8f)), 8)];
        int distance = spot.DistanceTo(_heroCell);
        return distance <= 1 ? "tout près d'ici" : $"{wind}, à {Mathf.RoundToInt(distance * Grid.Layout.TileWidth)} m";
    }

    /// <summary>Le groupe se rassemble : des compagnons des classes annoncées, au niveau de la chasse.</summary>
    private void GatherHuntParty()
    {
        if (_hunt is not { } hunt || IsGuest)
        {
            return;
        }

        List<AdventurerResource> templates = Parties.SelectMany(p => p.Members).Concat(Catalog.Companions).Where(m => m.Visual is not null).Distinct().ToList();
        var members = new Godot.Collections.Array<AdventurerResource>();
        foreach (AdventurerRole role in hunt.Request.Companions)
        {
            AdventurerResource? model = templates.Where(t => !members.Any(m => m.Name == t.Name)).OrderBy(t => t.Role == role ? 0 : 1).ThenBy(t => (t.Id + hunt.Request.Seed).Hash() % 97).FirstOrDefault();
            if (model?.Duplicate() is AdventurerResource companion)
            {
                int level = Math.Max(model.Level, hunt.Request.Level - 1);
                companion.MaxHp += (level - model.Level) * 4;
                companion.Level = level;
                members.Add(companion);
            }
        }

        HexCoord start = InHamlet ? VillageCell : _heroCell;
        SpawnParty(new AdventurerPartyResource { Name = Hall?.Board.Notes.GroupName(hunt.Request.Seed) ?? "Ton groupe", Members = members, Start = new Vector2I(start.Q, start.R) });
        _huntParty = _parties.LastOrDefault();
        if (_huntParty is not null)
        {
            _huntParty.EscortUntil = double.PositiveInfinity;
            _huntParty.NextThinkAt = _time;
        }
    }

    /// <summary>L'alpha attend à sa place, même si le monde autour s'est endormi puis rechargé.</summary>
    private void KeepHuntAlive()
    {
        if (_hunt is not { } hunt || _combat is not null || IsGuest || _time < _nextHuntCheckAt)
        {
            return;
        }

        _nextHuntCheckAt = _time + 1.0;
        if (_huntParty is null)
        {
            GatherHuntParty();
        }
        else if (!_parties.Contains(_huntParty))
        {
            // Le groupe entier est tombé : la chasse s'arrête là.
            Hud.Flash("CHASSE PERDUE", "Il ne reste personne de ton groupe. À la guilde, on retourne un papier, sans un mot.", 3.0);
            DisbandHunt();
            return;
        }

        var spot = new HexCoord(hunt.Q, hunt.R);
        if (_map.Contains(spot) && _monsters.All(m => !m.IsQuarry) && spot != _heroCell && Species.FirstOrDefault(m => m.Id == hunt.Request.QuarryId) is { } species)
        {
            SpawnMonster(species, spot);
            WorldMonster alpha = _monsters[^1];
            alpha.IsQuarry = true;
            alpha.LevelBonus = Math.Max(1, hunt.Request.Level - alpha.Data.Level);
            alpha.DisplayName = $"{species.Name} alpha";
            alpha.Hp = alpha.MaxHp;
            alpha.View.Scale *= AlphaScale;
            Log.Info(LogCategory, $"L'alpha de la chasse est en {spot} : {alpha.DisplayName}, niveau {alpha.Level}.");
        }
    }

    /// <summary>L'alpha est tombé : chacun prend sa part, et le groupe se sépare.</summary>
    private void FinishHunt()
    {
        if (_hunt is not { } hunt)
        {
            return;
        }

        PartyRequest request = hunt.Request;
        _purse.Earn(request.Copper);
        _groupHunts++;
        ProgressReport report = _progress.Apply(new CombatRewards(request.Xp, new Dictionary<string, CardReward>()));
        _heroHp = Math.Min(MaxHeroHp, _heroHp + report.HpGained);
        AdventurerRank? rank = _guild.AddRankPoints(request.RankPoints, 1);
        Log.Info(LogCategory, $"Chasse en groupe réussie : +{request.Copper} cuivre, +{request.Xp} XP, +{request.RankPoints} pts.");
        Hud.Flash("CHASSE RÉUSSIE", $"Ta part : {Coins.Text(request.Copper)}, {request.Xp} XP, {request.RankPoints} points de rang."
            + (rank is { } reached ? $"\nL'ÉPREUVE DU RANG {reached} EST OUVERTE : au comptoir de la guilde." : string.Empty)
            + (report.LevelsGained > 0 ? $"\nNIVEAU {_progress.Level} ATTEINT." : string.Empty)
            + "\n« On remettra ça. »", 4.0);
        DisbandHunt();
    }

    private void DisbandHunt()
    {
        _hunt = null;
        foreach (WorldMonster alpha in _monsters.Where(m => m.IsQuarry && !m.Busy).ToList())
        {
            _monsters.Remove(alpha);
            alpha.View.QueueFree();
        }

        if (_huntParty is not null && _parties.Remove(_huntParty))
        {
            _huntParty.Members.ForEach(m => m.View.QueueFree());
        }

        _huntParty = null;
        RefreshExplorationHud();
    }

    /// <summary>« --career[=known|archer|…] », « --groups », « --hunt » : essais et captures.</summary>
    private void ApplyCareerOptions(string[] args)
    {
        if (args.FirstOrDefault(a => a.StartsWith("--career=", StringComparison.Ordinal)) is { } career)
        {
            string wanted = career["--career=".Length..];
            _career = new Career(Career.Roles.ToDictionary(r => r.ToString(), r => string.Equals(r.ToString(), wanted, StringComparison.OrdinalIgnoreCase) ? 60f : 6f + ((int)r * 5f)));
        }

        if (args.Contains("--hunt") && TodaysRequests().FirstOrDefault() is { } request)
        {
            _career = new Career(new Dictionary<string, float> { [request.Role.ToString()] = 80f });
            Log.Info(LogCategory, AnswerRequest(request.Id));
        }

        if (args.Contains("--groups"))
        {
            Callable.From(() =>
            {
                ArriveInHall();
                OpenRequests();
            }).CallDeferred();
        }
        else if (args.Any(a => a.StartsWith("--career", StringComparison.Ordinal)))
        {
            Callable.From(OpenGuildCard).CallDeferred();
        }
    }
}
