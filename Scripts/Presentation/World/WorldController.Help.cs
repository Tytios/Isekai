using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Combat;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// S'entraider (§8.1, §10) : un combat commence par une préparation, pendant laquelle on peut le
/// rejoindre. Les groupes voisins proposent leur aide au héros selon le danger, leur caractère et
/// leur humeur ; à l'inverse, le héros peut entrer dans le combat qu'un groupe prépare.
/// </summary>
public partial class WorldController
{
    /// <summary>Distance (en dalles) d'où un groupe voit le combat du héros et peut proposer son aide.</summary>
    private const int HelpRange = 3;

    /// <summary>Temps (s) laissé au héros pour rejoindre le combat d'un groupe.</summary>
    private const double PartyPreparation = 30;

    /// <summary>Distance (m) à laquelle on peut rejoindre un combat en préparation.</summary>
    private const float JoinReach = 11f;

    private readonly Dictionary<string, int> _partyMoods = new();
    private readonly List<PendingFight> _pendingFights = new();

    /// <summary>Opportunistes engagés dans le combat en cours : ils gardent une part du butin.</summary>
    private readonly List<WorldParty> _lootSharers = new();

    /// <summary>Groupe dont le héros a rejoint le combat.</summary>
    private WorldParty? _helped;
    private int _moodDay = -1;

    /// <summary>Un groupe et sa proie face à face, avant l'assaut.</summary>
    private sealed record PendingFight(WorldParty Party, WorldMonster Prey, List<WorldMonster> Pack, double StartsAt, Node3D Sign, Label3D Count);

    private int MoodOf(WorldParty party) => _partyMoods.GetValueOrDefault(party.Data.Name);

    private void ShiftMood(WorldParty party, int change)
    {
        _partyMoods[party.Data.Name] = PartyHelp.Shift(MoodOf(party), change);
        Log.Info(LogCategory, $"Humeur de {party.Data.Name} : {_partyMoods[party.Data.Name]:+0;-0;0}.");
    }

    // ───────────────────────────── Ils proposent leur aide ─────────────────────────────

    /// <summary>Groupes voisins qui décident de proposer leur aide pour ce combat.</summary>
    private List<WorldParty> Helpers(IReadOnlyList<WorldMonster> foes, IReadOnlyList<WorldParty> already)
    {
        if (InDen)
        {
            // Personne n'entend un combat à travers dix pieds de terre.
            return new List<WorldParty>();
        }

        IEnumerable<(int, int)> side = already.SelectMany(p => p.Members).Select(m => (m.Data.Level, m.Hp)).Append((_progress.Level, _heroHp));
        float risk = PartyHelp.Risk(side, foes.Select(f => (f.Level, f.Hp)));
        var helpers = new List<WorldParty>();
        foreach (WorldParty party in _parties.Where(p => p.RemotePeer is null && !p.Busy && !already.Contains(p) && p.Members.Count > 0 && p.Cell.DistanceTo(_heroCell) <= HelpRange))
        {
            float health = party.Members.Sum(m => m.Hp) / (float)party.Members.Sum(m => m.Data.MaxHp);
            float strength = party.Members.Sum(m => PartyHelp.Power(m.Data.Level, m.Hp)) / System.Math.Max(1f, PartyHelp.Power(_progress.Level, _heroHp));
            int chance = PartyHelp.Chance(party.Data.Temper, new HelpSituation(risk, MoodOf(party), health, strength));
            bool comes = _random.Next(0, 100) < (_helpChanceOverride ?? chance);
            Log.Info(LogCategory, $"{party.Data.Name} ({PartyHelp.Describe(party.Data.Temper)}, danger {risk:0.0}) : {chance} % de chances d'aider, {(comes ? "propose son aide" : "passe son chemin")}.");
            if (comes)
            {
                helpers.Add(party);
            }
        }

        return helpers;
    }

    /// <summary>Tests : « --help-chance=100 » force la décision des groupes.</summary>
    private int? _helpChanceOverride;

    private static string OfferText(WorldParty party)
    {
        string who = string.Join(", ", party.Members.Select(m => $"{m.Data.Name} (niv. {m.Data.Level})"));
        string word = party.Data.Temper switch
        {
            PartyTemper.Generous => "« On ne te laisse pas seul là-dedans ! »",
            PartyTemper.Opportunist => "« On t'aide… et on garde la moitié du butin. »",
            _ => "« Pour toi, on veut bien faire une exception. »",
        };
        return $"{who}\n{word}";
    }

    /// <summary>Fait entrer un groupe dans le combat encore en préparation.</summary>
    private List<Combatant> JoinPreparation(WorldParty party, CombatSession session, Combatant hero, HexCoord monsterStart, int radius,
        Dictionary<CardDefinition, CardResource> cardData, Dictionary<Combatant, UnitView> views, Dictionary<Combatant, Texture2D> portraits,
        List<(Combatant Combatant, WorldParty Party, PartyMember Member)> allies)
    {
        var joined = new List<Combatant>();
        HashSet<HexCoord> taken = session.Combatants.Select(c => c.Position).ToHashSet();
        List<HexCoord> free = CombatArenaGenerator.GroupCells(hero.Position, monsterStart, 18, radius).Skip(1).Where(c => session.Arena.IsWalkable(c) && !taken.Contains(c)).ToList();
        foreach ((PartyMember member, HexCoord start) in party.Members.Zip(free))
        {
            Combatant combatant = NewAlly(member, 50 + allies.Count, start, cardData);
            if (!session.TryJoinBeforeStart(combatant, allies.Count > 0 ? allies[^1].Combatant : hero))
            {
                continue;
            }

            views[combatant] = member.View;
            member.View.Visible = true;
            member.View.Armed = true;
            allies.Add((combatant, party, member));
            joined.Add(combatant);
        }

        party.Busy = joined.Count > 0;
        if (party.Data.Temper == PartyTemper.Opportunist && joined.Count > 0)
        {
            _lootSharers.Add(party);
        }

        return joined;
    }

    /// <summary>L'opportuniste se sert : une part de chaque lot quitte le sac.</summary>
    private string? ShareLoot(IReadOnlyDictionary<string, int> loot)
    {
        if (_lootSharers.Count == 0)
        {
            return null;
        }

        var kept = new List<string>();
        foreach ((string id, int count) in loot)
        {
            int share = PartyHelp.LootShare(count);
            if (share > 0 && _inventory.TryRemove(id, share))
            {
                kept.Add($"{ItemName(id)} ×{share}");
            }
        }

        string who = string.Join(", ", _lootSharers.Select(p => p.Data.Name));
        return kept.Count > 0 ? $"Part de {who} : {string.Join(", ", kept)}" : $"{who} : rien à partager cette fois.";
    }

    /// <summary>Se battre ensemble rapproche ; perdre l'un des siens éloigne.</summary>
    private void RememberFight(IEnumerable<WorldParty> parties, HashSet<WorldParty> grieving, bool won)
    {
        foreach (WorldParty party in parties.Where(p => p.RemotePeer is null))
        {
            int change = (won ? party == _helped ? PartyHelp.HeroCameToHelp : PartyHelp.WonTogether : 0) + (grieving.Contains(party) ? PartyHelp.LostSomeone : 0);
            if (change != 0)
            {
                ShiftMood(party, change);
            }
        }

        _helped = null;
    }

    // ───────────────────────────── Rejoindre leur combat ─────────────────────────────

    /// <summary>Le groupe se met en garde : le héros, s'il est tout près, a le temps de les rejoindre.</summary>
    private void PreparePartyHunt(WorldParty party, WorldMonster prey, List<WorldMonster> pack)
    {
        party.Busy = true;
        pack.ForEach(m => m.Busy = true);
        party.Members.ForEach(m =>
        {
            m.View.Armed = true;
            m.View.FaceTowards(prey.View.GlobalPosition);
        });
        pack.ForEach(m => m.View.FaceTowards(party.Members[0].View.GlobalPosition));

        Vector3 middle = (Grid.CellToWorld(party.Cell) + Grid.CellToWorld(prey.Cell)) / 2f;
        Node3D sign = CreateSkirmishMarker(middle) ?? new Node3D();
        if (sign.GetParent() is null)
        {
            Grid.AddChild(sign);
            sign.GlobalPosition = middle + (Vector3.Up * 3f);
        }

        var count = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 72,
            OutlineSize = 20,
            PixelSize = 0.008f,
            Modulate = new Color(1f, 0.784f, 0.341f),
            OutlineModulate = new Color(0.02f, 0.03f, 0.07f),
        };
        Grid.AddChild(count);
        count.GlobalPosition = middle + (Vector3.Up * 5f);
        _pendingFights.Add(new PendingFight(party, prey, pack, _time + PartyPreparation, sign, count));
        Hud.Flash("COMBAT EN PRÉPARATION", $"{party.Data.Name} contre {prey.DisplayName}{(pack.Count > 1 ? $" ×{pack.Count}" : string.Empty)}.\nApproche-toi pour les rejoindre.", 2.6);
        Log.Info(LogCategory, $"{party.Data.Name} prépare son combat contre {prey.DisplayName} ×{pack.Count}.");
    }

    private void ThinkPendingFights()
    {
        int day = (int)(PlaySeconds / Isekai.Simulation.Town.DayClock.DayLengthSeconds);
        if (_moodDay >= 0 && day > _moodDay)
        {
            foreach (string name in _partyMoods.Keys.ToList())
            {
                _partyMoods[name] = PartyHelp.Settle(_partyMoods[name], day - _moodDay);
            }
        }

        _moodDay = day;
        foreach (PendingFight fight in _pendingFights.ToList())
        {
            double left = fight.StartsAt - _time;
            bool seen = _fog.IsVisible(fight.Party.Cell) || _fog.IsVisible(fight.Prey.Cell);
            fight.Sign.Visible = seen;
            fight.Count.Visible = seen;
            fight.Count.Text = $"COMBAT DANS {System.Math.Max(0, System.Math.Ceiling(left)):0} s";
            if (left <= 0)
            {
                Dismiss(fight);
                StartPartyHunt(fight.Party, fight.Prey, fight.Pack);
            }
        }
    }

    private void Dismiss(PendingFight fight)
    {
        _pendingFights.Remove(fight);
        fight.Sign.QueueFree();
        fight.Count.QueueFree();
    }

    private Offer? JoinOffer(Vector3 hero)
    {
        PendingFight? fight = _pendingFights
            .Where(f => Flat2(f.Count.GlobalPosition - hero).Length() <= JoinReach)
            .OrderBy(f => Flat2(f.Count.GlobalPosition - hero).Length())
            .FirstOrDefault();
        return fight is null || !_stamina.CanEngage ? null : new Offer($"rejoindre {fight.Party.Data.Name} contre {fight.Prey.DisplayName}", () => JoinFight(fight), ContourKind.Attack, fight.Pack.Select(m => m.View).ToArray<Node3D>());
    }

    /// <summary>Le héros entre dans le combat du groupe, pour ce qu'il reste de préparation.</summary>
    private void JoinFight(PendingFight fight)
    {
        double left = System.Math.Clamp(fight.StartsAt - _time, 10, PartyPreparation);
        Dismiss(fight);
        fight.Party.Busy = false;
        fight.Pack.ForEach(m => m.Busy = false);
        _helped = fight.Party;
        if (!TryEngage(heroHasInitiative: true, fight.Prey, foes: fight.Pack, preparation: left))
        {
            _helped = null;
            StartPartyHunt(fight.Party, fight.Prey, fight.Pack);
        }
    }
}
