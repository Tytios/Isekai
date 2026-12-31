using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Le héros n'est pas le seul à descendre (demande de l'auteur du 25/12/2026) : parfois, un des groupes du pays est déjà
/// dans le donjon. Il a vidé une salle et souffle un peu ; ou bien il a visé trop haut, et n'a pas dépassé l'entrée.
/// </summary>
/// <remarks>Ce sont les mêmes groupes que dehors : leurs blessures, leur humeur et leurs morts comptent pareil.</remarks>
public partial class WorldController
{
    /// <summary>Niveaux d'écart qu'un groupe ose affronter.</summary>
    private const int CrewDaring = 6;

    /// <summary>Le groupe rencontré dans ce donjon.</summary>
    private WorldParty? _crew;
    private bool _crewJoined;

    /// <summary>Ils ont visé trop haut : ils ne descendront pas plus loin.</summary>
    private bool _crewBeaten;

    /// <summary>Tests et captures : quelqu'un est en bas (vrai), personne (faux), ou le hasard.</summary>
    private bool? _crewOverride;

    private bool CrewFollows(WorldParty party) => InDen && _crewJoined && party == _crew;

    /// <summary>Quelqu'un est-il passé avant le héros ? Décidé avant de peupler les salles.</summary>
    /// <returns>La salle où ils se reposent (−1 : l'entrée).</returns>
    /// <summary>Personne d'autre ne descend jusque-là.</summary>
    private int NoCrew()
    {
        _crew = null;
        _crewJoined = false;
        return -1;
    }

    private int SendCrewAhead(DungeonSite site, Delve land, Depths depths)
    {
        _crew = null;
        _crewJoined = false;
        int day = DayClock.Day(PlaySeconds);
        if (!(_crewOverride ?? depths.HasCrew(land, day)) || depths.StateOf(land.Id).EmptyAt is not null)
        {
            return -1;
        }

        List<WorldParty> near = _parties.Where(p => p.RemotePeer is null && !p.Busy && !p.IsMoving && !Escorts(p) && p.Members.Count > 0 && !_fog.IsVisible(p.Cell)).ToList();
        if (near.Count == 0)
        {
            return -1;
        }

        SeededRandom random = Draw.For(Seed, "crew-who-" + land.Id, day);
        _crew = near[random.Next(0, near.Count)];
        _crew.Busy = true;
        _crewBeaten = site.Data.Level > _crew.Members.Max(m => m.Data.Level) + CrewDaring;
        foreach (PartyMember member in _crew.Members)
        {
            member.Hp = System.Math.Clamp(member.Data.MaxHp * random.Next(_crewBeaten ? 20 : 55, _crewBeaten ? 45 : 95) / 100, 1, member.Hp);
        }

        int room = depths.MeetCrew(land, day, PlaySeconds, strong: !_crewBeaten);
        Log.Info(LogCategory, $"{_crew.Data.Name} est déjà dans {land.Id} ({(_crewBeaten ? "à l'entrée" : $"salle {room + 1}")}).");
        return room;
    }

    private void RestCrew(DenView den, int room)
    {
        if (_crew is not { } crew)
        {
            return;
        }

        Vec2 center = room >= 0 ? den.Plan.Rooms[room].Center : Vec2.Zero;
        foreach ((PartyMember member, int i) in crew.Members.Select((m, i) => (m, i)))
        {
            float angle = (Mathf.Tau * i / crew.Members.Count) + 0.9f;
            Vec2 at = den.Plan.Step(center, new Vec2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.7f);
            member.View.Visible = true;
            member.View.SnapTo(den.At(at));
            member.View.FaceNow(den.At(center));
            if (i % 2 == 0)
            {
                den.Seat(at);
                member.View.Posture = "Sit_Drink";
            }
        }
    }

    /// <summary>Où un membre du groupe se tient après un combat sous terre.</summary>
    private Vector3? CrewSpot(WorldParty party, PartyMember member)
        => party == _crew && _den is { } den ? den.At(den.Plan.Step(den.On(_foughtFrom), new Vec2(member.Offset.X, member.Offset.Z) * 1.5f)) : null;

    /// <summary>Ils suivent le héros, chacun à sa place.</summary>
    private void WalkCrew(DenView den, float delta)
    {
        if (!_crewJoined || _crew is not { } crew)
        {
            return;
        }

        for (int i = 0; i < crew.Members.Count; i++)
        {
            UnitView view = crew.Members[i].View;
            Vec2 at = den.On(view.GlobalPosition);
            Vec2 way = den.On(_heroView.GlobalPosition) - at;
            float distance = way.Length();
            // Un couloir est étroit : ils marchent en file, le dernier un peu plus loin.
            float gap = 1.6f + (0.9f * i);
            if (distance < gap + (HeroMoving ? 0.1f : 0.8f))
            {
                continue;
            }

            float speed = Mathf.Min((distance - gap) * 2.4f, Mathf.Max(WalkSpeed, HeroSpeed) * 1.3f);
            Vec2 next = den.Plan.Step(at, way / distance * speed * delta);
            if (Vec2.Distance(at, next) > 1e-3f)
            {
                view.GlobalPosition = den.At(next);
                view.FaceTowards(den.At(next + way));
            }
        }
    }

    private Offer? CrewOffer(Vector3 hero)
        => _crew is { } crew && !_crewJoined && crew.Members.Any(m => Flat2(m.View.GlobalPosition - hero).Length() <= TalkReach)
            ? new Offer($"parler à {crew.Data.Name}", () => OpenCrewMenu(crew), ContourKind.Use, crew.Members.Select(m => m.View).ToArray<Node3D>())
            : null;

    private void OpenCrewMenu(WorldParty crew)
    {
        StopWalking();
        crew.Members.ForEach(m => m.View.FaceTowards(_heroView.GlobalPosition));
        string members = string.Join(", ", crew.Members.Select(m => $"{m.Data.Name} (niv. {m.Data.Level})"));
        string scene = _crewBeaten
            ? "« On s'est trompés de porte. Ça arrive. Pas à ce point, d'habitude. »"
            : "Ils se partagent une pomme. « Cette salle est vidée. On soufflait un peu. »";
        _choiceMenu.Open(crew.Data.Name, $"{members}\n{scene}", () =>
        {
            var choices = new List<MenuChoice>();
            if (!_crewBeaten)
            {
                choices.Add(new MenuChoice("ENSEMBLE", () => JoinCrew(crew), !_crewJoined,
                    _crewJoined ? "Ils descendent déjà avec toi." : "Ils se battront à tes côtés jusqu'à la sortie. Le butin se tire au sort entre tous."));
            }

            choices.Add(new MenuChoice("NOUVELLES", CrewNews, true, "Leur demander ce qu'ils ont vu plus loin."));
            if (IsHurt(crew))
            {
                bool dressing = _itemsById.Values.Any(i => i.IsDressing && _inventory.Count(i.Id) > 0);
                choices.Add(new MenuChoice("SOIGNER  ·  1 BANDAGE", () => TendParty(crew), dressing, dressing ? "Ils se battront mieux, et se souviendront de toi." : "Il te faudrait un bandage."));
            }

            return choices;
        });
    }

    private string JoinCrew(WorldParty crew)
    {
        _crewJoined = true;
        crew.Members.ForEach(m => m.View.Posture = null);
        Log.Info(LogCategory, $"{crew.Data.Name} descend avec le héros.");
        return crew.Data.Temper switch
        {
            PartyTemper.Generous => "« Avec plaisir. À partir de maintenant, on fait semblant de ne pas avoir peur. »",
            PartyTemper.Opportunist => "« D'accord. Le butin au tirage, comme tout le monde. On était là avant. »",
            _ => "« Si tu passes devant. »",
        };
    }

    private string CrewNews()
    {
        if (_dungeon is not { } site || _den is not { } den || den.Plan.Rooms.FirstOrDefault(r => _guards.Any(g => g.Room == r)) is not { } next)
        {
            return "« Rien. C'est ça qui est bizarre. »";
        }

        return next.Lair
            ? $"« Il n'y a plus que le fond. On a entendu quelqu'un l'appeler {site.Data.MasterName}. On n'a pas insisté. »"
            : $"« Dans la salle d'après, on en a compté {_guards.Count(g => g.Room == next)}. En tout, une {(_guards.Count > 9 ? "bonne douzaine, facile" : "poignée")}. Au fond, il y a {site.Data.MasterName}. On n'est pas allés vérifier. »";
    }

    /// <summary>Le héros remonte : ils sortent avec lui, et reprennent leur route.</summary>
    private void BringCrewUp()
    {
        if (_crew is not { } crew)
        {
            return;
        }

        crew.Cell = Simulation.Hex.HexCoord.Range(_dungeon?.Cell ?? _heroCell, 2)
            .Where(c => _map.IsWalkable(c) && c != _heroCell && PartyAt(c) is null && _monsters.All(m => m.Cell != c))
            .OrderBy(c => c.DistanceTo(_heroCell)).ThenBy(c => c.Q).ThenBy(c => c.R)
            .DefaultIfEmpty(crew.Cell)
            .First();
        foreach (PartyMember member in crew.Members)
        {
            member.View.Posture = null;
            member.View.SnapTo(Grid.OnGround(Grid.CellToWorld(crew.Cell) + member.Offset));
            member.View.PlayIdle();
        }

        crew.Busy = false;
        crew.NextThinkAt = _time + 6.0;
        _crew = null;
        _crewJoined = false;
        RefreshWorldLifeVisibility();
    }
}
