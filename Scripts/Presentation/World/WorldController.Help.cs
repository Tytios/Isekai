using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Combat;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Living;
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

    /// <summary>
    /// Attente d'un groupe qui vient d'attaquer : le héros a ce temps pour s'approcher et le rejoindre (demande de
    /// l'auteur du 25/12/2026). Le groupe a ouvert le combat à une aide extérieure.
    /// </summary>
    private const double PartyStandby = 45;

    /// <summary>Préparation dans l'arène, pour le héros et le groupe, une fois qu'il a rejoint. Pleine, pas ce qui reste.</summary>
    private const double PartyPreparation = 30;

    /// <summary>Distance (m) à laquelle on peut rejoindre un combat en préparation.</summary>
    private const float JoinReach = 11f;

    private readonly Dictionary<string, int> _partyMoods = new();
    private readonly List<PendingFight> _pendingFights = new();

    /// <summary>Groupe dont le héros a rejoint le combat.</summary>
    private WorldParty? _helped;
    private int _moodDay = -1;

    /// <summary>Un groupe et sa proie face à face, avant l'assaut.</summary>
    private sealed record PendingFight(WorldParty Party, WorldMonster Prey, List<WorldMonster> Pack, double StartsAt, Vector3 At);

    /// <summary>
    /// Ce qu'ils pensent du héros en ce moment : l'humeur, qui passe en quelques jours, posée sur la réputation, qui reste.
    /// </summary>
    private int MoodOf(WorldParty party) => PartyHelp.Shift(_partyMoods.GetValueOrDefault(party.Data.Name), _living?.Companies.ReputationOf(party.Data.Name) ?? 0);

    private Affiliation BondWith(string company) => _living?.Companies.BondWith(company) ?? Affiliation.Neutral;

    private void ShiftMood(WorldParty party, int change)
    {
        _partyMoods[party.Data.Name] = PartyHelp.Shift(_partyMoods.GetValueOrDefault(party.Data.Name), change);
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
            PartyTemper.Generous => "« On ne t'abandonne pas là-dedans ! »",
            PartyTemper.Opportunist => "« On t'aide. Et au partage, chacun tente sa chance. »",
            _ => "« Pour toi, on veut bien faire une exception. »",
        };
        return $"{who}\n{word}\nExpérience et butin seront partagés.";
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

        return joined;
    }

    /// <summary>
    /// Ceux qui ont droit au butin : les joueurs, même tombés, et chaque allié encore debout. La part de l'autre joueur lui est
    /// envoyée avec le récit du combat (<c>TellGuestOutcome</c>). Qui a fui un combat gagné sans lui n'a rien.
    /// </summary>
    private static List<Combatant> Sharers(CombatSession session, Combatant hero)
        => Comrades(session, hero).Where(c => c.IsActive || c.Ai is null).Prepend(hero).Where(c => session.Outcome != CombatOutcome.Victory || !c.HasFled).ToList();

    /// <summary>
    /// Parts d'expérience : tous ceux qui se sont battus, même tombés. Sinon, laisser mourir un allié rapporterait plus.
    /// </summary>
    private static int XpShares(CombatSession session, Combatant hero) => 1 + Comrades(session, hero).Count();

    private static IEnumerable<Combatant> Comrades(CombatSession session, Combatant hero) => session.Combatants.Where(c => c != hero && c.Team == hero.Team);

    /// <summary>Le butin d'un combat, tiré objet par objet entre tous ceux qui se sont battus. Renvoie la part du héros.</summary>
    private IReadOnlyDictionary<string, int> ShareLoot(CombatSession session, Combatant hero, IReadOnlyDictionary<string, int> loot, List<string> lines)
    {
        List<Combatant> sharers = Sharers(session, hero);
        IReadOnlyList<SortedDictionary<string, int>> shares = LootSplit.Among(loot, sharers.Count, _random);
        string List(IReadOnlyDictionary<string, int> share) => share.Count == 0 ? "rien" : string.Join(", ", share.Select(kv => $"{ItemName(kv.Key)} ×{kv.Value}"));
        // Le héros est toujours le premier, sauf s'il a laissé l'autre joueur gagner seul.
        IReadOnlyDictionary<string, int> mine = sharers[0] == hero ? shares[0] : new Dictionary<string, int>();
        foreach ((string id, int count) in mine)
        {
            _inventory.Add(id, count);
        }

        _guestLoot = sharers.Zip(shares).Where(s => s.First.DefinitionId == GuestId).Select(s => new Dictionary<string, int>(s.Second)).FirstOrDefault() ?? new Dictionary<string, int>();
        lines.Add(sharers.Count == 1 ? $"BUTIN : {List(mine)}" : $"TA PART DU BUTIN : {List(mine)}");
        if (sharers.Count > 1)
        {
            lines.Add(string.Join("  ·  ", sharers.Zip(shares).Where(s => s.First != hero).Select(s => $"{s.First.Name} : {List(s.Second)}")));
        }

        Log.Info(LogCategory, $"Butin : {string.Join(" | ", sharers.Zip(shares).Select(s => $"{s.First.Name} {string.Join(", ", s.Second.Select(kv => $"{kv.Key} x{kv.Value}"))}"))}.");
        return mine;
    }

    /// <summary>Se battre ensemble rapproche ; perdre l'un des siens éloigne.</summary>
    private void RememberFight(IEnumerable<WorldParty> parties, IReadOnlyCollection<(WorldParty Party, string Name)> dead, CombatOutcome outcome, string foe)
    {
        bool won = outcome == CombatOutcome.Victory;
        foreach (WorldParty party in parties.Where(p => p.RemotePeer is null))
        {
            int change = (won ? party == _helped ? PartyHelp.HeroCameToHelp : PartyHelp.WonTogether : 0) + (dead.Any(d => d.Party == party) ? PartyHelp.LostSomeone : 0);
            if (change != 0)
            {
                ShiftMood(party, change);
            }

            if (_living?.Companies is not { } companies)
            {
                continue;
            }

            string name = party.Data.Name;
            companies.Count(name, party.Members.Count);
            foreach ((WorldParty _, string fallen) in dead.Where(d => d.Party == party))
            {
                companies.Live(name, CompanyDeed.LostOne, Today, fallen);
            }

            if (won)
            {
                companies.Live(name, party == _helped ? CompanyDeed.CameToHelp : CompanyDeed.FoughtTogether, Today, foe);
            }
            else if (outcome == CombatOutcome.Fled && party == _helped)
            {
                companies.Live(name, CompanyDeed.Abandoned, Today, foe);
            }
        }

        _helped = null;
    }

    /// <summary>Page « Rencontres » du carnet : seulement les compagnies qui comptent.</summary>
    private IReadOnlyList<UI.CompanyEntry> ReadCompanies()
        => (_living?.Companies.Bonded ?? System.Array.Empty<CompanyState>()).Select(c =>
        {
            WorldParty? party = _parties.FirstOrDefault(p => p.Data.Name == c.Name && p.RemotePeer is null && p.Members.Count > 0);
            return new UI.CompanyEntry(
                c,
                party?.Members.Select(m => $"{m.Data.Name} (niv. {m.Data.Level})").ToList() ?? new List<string>(),
                party is null ? string.Empty : PartyHelp.Describe(party.Data.Temper),
                party is not null && Escorts(party));
        }).ToList();

    /// <summary>Outil de développement (« --journal=met ») : un carnet où chaque lien a son exemple.</summary>
    private void DemoCompanies()
    {
        if (_living?.Companies is not { } companies)
        {
            return;
        }

        int now = Today;
        List<string> names = _parties.Select(p => p.Data.Name).Concat(companies.All.Select(c => c.Name)).Distinct().ToList();
        Tell(names[0], (CompanyDeed.CameToHelp, "Loup alpha"), (CompanyDeed.LostOne, "Brann"), (CompanyDeed.CameToHelp, "Tisseuse géante"), (CompanyDeed.CameToHelp, "Gobelins"), (CompanyDeed.CameToHelp, "Hobgobelin"), (CompanyDeed.CameToHelp, "Loup"), (CompanyDeed.CameToHelp, "Molosse d'ombre"));
        Tell(names[1], (CompanyDeed.CameToHelp, "Hobgobelin"), (CompanyDeed.Tended, string.Empty));
        Tell(names[2], (CompanyDeed.LostOne, "Ysa la Rôdeuse"), (CompanyDeed.Abandoned, "Chevalier déchu"));
        Tell(names[3], (CompanyDeed.CameToHelp, "Loup alpha"), (CompanyDeed.CameToHelp, "Yéti"));
        companies.Perish(names[3], now);

        void Tell(string name, params (CompanyDeed Deed, string Subject)[] deeds)
        {
            foreach (((CompanyDeed deed, string subject), int i) in deeds.Select((d, i) => (d, i)))
            {
                companies.Live(name, deed, now - deeds.Length + i, subject);
            }
        }
    }

    // ───────────────────────────── Rejoindre leur combat ─────────────────────────────

    /// <summary>Le groupe se met en garde : le héros, s'il les voit, a le temps de les rejoindre. L'icône suffit à le dire.</summary>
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
        _pendingFights.Add(new PendingFight(party, prey, pack, _time + PartyStandby, middle));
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
            // En quarante-cinq secondes, la région a pu se vider : on ne garde que les bêtes encore là.
            fight.Pack.RemoveAll(m => !_monsters.Contains(m));
            if (fight.StartsAt <= _time || !fight.Pack.Contains(fight.Prey) || !_parties.Contains(fight.Party))
            {
                _pendingFights.Remove(fight);
                StartPartyHunt(fight.Party, fight.Pack.FirstOrDefault() ?? fight.Prey, fight.Pack);
            }
        }
    }

    // ───────────────────────────── Les icônes ─────────────────────────────

    /// <summary>Hauteur de l'icône au-dessus du sol, en mètres.</summary>
    private const float SignHeight = 4.2f;

    /// <summary>Mêlées en cours : on les voit, on n'y entre plus.</summary>
    private readonly List<Brawl> _brawls = new();

    private UI.FightSigns _fightSigns = null!;

    /// <summary>Une mêlée déjà lancée.</summary>
    /// <param name="At">Au sol, entre les deux camps.</param>
    /// <param name="Beasts">Entre monstres seulement.</param>
    private sealed record Brawl(Vector3 At, bool Beasts)
    {
        public List<WorldMonster> SideA { get; init; } = new();

        public List<WorldMonster> SideB { get; init; } = new();

        /// <summary>Le héros y est entré : le résultat calculé d'avance ne compte plus.</summary>
        public bool Joined { get; set; }

        /// <summary>Part des PV déjà perdue par chacun.</summary>
        public float Wear { get; set; }

        public bool Joinable => !Joined && SideA.Count > 0 && SideB.Count > 0;
    }

    private FightAccess AccessTo(PendingFight fight, Vector3 hero)
        => FightDoor.Of(started: false, MoodOf(fight.Party), _stamina.CanEngage, Flat2(fight.At - hero).Length(), JoinReach);

    /// <summary>Une icône par combat en vue, tant que le héros se promène.</summary>
    private void RefreshFightSigns()
    {
        var signs = new List<UI.FightSign>();
        if (_combat is null && !MenuOpen && !InHamlet && !InDen && !Indoors)
        {
            foreach (PendingFight fight in _pendingFights.Where(f => _fog.IsVisible(f.Party.Cell) || _fog.IsVisible(f.Prey.Cell)))
            {
                double left = System.Math.Max(0, fight.StartsAt - _time);
                AddSign(fight.At, AccessTo(fight, _heroView.GlobalPosition), (float)(left / PartyStandby), (int)System.Math.Ceiling(left), beasts: false);
            }

            foreach (Brawl brawl in _brawls.Where(b => _fog.IsVisible(Grid.WorldToCell(b.At))))
            {
                AddSign(brawl.At, brawl.Joinable && !WithFriend ? FightDoor.Of(started: false, mood: 0, _stamina.CanEngage, Flat2(brawl.At - _heroView.GlobalPosition).Length(), JoinReach) : FightAccess.Engaged, 0f, 0, brawl.Beasts);
            }
        }

        _fightSigns.Show(signs);

        void AddSign(Vector3 ground, FightAccess access, float left, int seconds, bool beasts)
        {
            Vector3 at = ground + (Vector3.Up * SignHeight);
            if (!Camera.IsPositionBehind(at))
            {
                signs.Add(new UI.FightSign(Camera.UnprojectPosition(at), access, left, seconds, beasts));
            }
        }
    }

    private Offer? JoinOffer(Vector3 hero)
    {
        PendingFight? fight = _pendingFights.Where(f => AccessTo(f, hero) == FightAccess.Open).MinBy(f => Flat2(f.At - hero).Length());
        return fight is null ? null : new Offer($"rejoindre {fight.Party.Data.Name} contre {fight.Prey.DisplayName}  ·  gains partagés", () => JoinFight(fight), ContourKind.Attack, fight.Pack.Select(m => m.View).ToArray<Node3D>()) { Detail = $"contre {fight.Prey.DisplayName}  ·  gains partagés" };
    }

    /// <summary>Le héros entre dans le combat du groupe, avec la préparation complète de l'arène.</summary>
    private void JoinFight(PendingFight fight)
    {
        _pendingFights.Remove(fight);
        fight.Party.Busy = false;
        fight.Pack.ForEach(m => m.Busy = false);
        _helped = fight.Party;
        if (!TryEngage(heroHasInitiative: true, fight.Prey, foes: fight.Pack, preparation: PartyPreparation))
        {
            _helped = null;
            StartPartyHunt(fight.Party, fight.Prey, fight.Pack);
        }
    }
}
