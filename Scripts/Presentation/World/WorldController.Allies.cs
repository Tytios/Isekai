using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les groupes d'aventuriers aux côtés du héros (notes de conception §10, question tranchée
/// ici) : on peut en engager un à la guilde pour qu'il escorte le héros un moment, et les autres
/// proposent leur aide quand le combat est risqué (WorldController.Help.cs).
/// </summary>
/// <remarks>
/// Les alliés sont des combattants de l'équipe du joueur, joués par l'IA des monstres
/// (<c>MonsterBrain</c>) : ils choisissent leurs cibles parmi les ennemis du héros. Le
/// combat se perd quand le héros tombe, même si ses alliés tiennent encore.
/// </remarks>
public partial class WorldController
{
    /// <summary>Distance d'où un groupe engagé (escorte) rejoint le combat.</summary>
    private const int EscortJoinRange = 4;

    /// <summary>Durée d'une escorte payée à la guilde (secondes de jeu).</summary>
    private const double EscortDuration = 600;

    /// <summary>Prix d'une escorte, par membre du groupe.</summary>
    private const int EscortPricePerMember = 60;

    /// <summary>Alliés au début du dernier combat.</summary>
    private int _lastAllies;

    /// <summary>Le groupe escorte le héros (engagé à la guilde) ?</summary>
    private bool Escorts(WorldParty party) => _time < party.EscortUntil;

    /// <summary>
    /// Groupes engagés d'office : l'escorte payée, l'invité de la partie à deux, le groupe dont le héros
    /// rejoint le combat. Les autres proposent leur aide (WorldController.Help.cs).
    /// </summary>
    private List<WorldParty> JoiningParties()
        => _parties
            .Where(p => (!p.Busy || CrewFollows(p) || IsBelow(p)) && p.Members.Count > 0)
            .Where(p => p.RemotePeer is not null ? InDen ? IsBelow(p) : p.Cell.DistanceTo(_heroCell) <= Isekai.Simulation.Network.CoopRules.JoinRange : p == _helped || CrewFollows(p) || (Escorts(p) && p.Cell.DistanceTo(_heroCell) <= EscortJoinRange))
            // L'autre joueur juste après le héros : les deux préparent leur tour ensemble.
            .OrderBy(p => p.RemotePeer is null)
            .ToList();

    /// <summary>
    /// Ajoute les membres des groupes alliés au combat, près du héros. Renvoie de quoi appliquer
    /// le résultat à chacun.
    /// </summary>
    private List<(Combatant Combatant, WorldParty Party, PartyMember Member)> AddAllies(
        List<WorldParty> parties, IReadOnlyList<HexCoord> starts,
        Dictionary<CardDefinition, CardResource> cardData, Dictionary<Combatant, UnitView> views, Dictionary<Combatant, Texture2D> portraits, bool fromShadow)
    {
        var allies = new List<(Combatant, WorldParty, PartyMember)>();
        int id = GuestFighterId;
        foreach (WorldParty party in parties)
        {
            party.Busy = true;
            foreach (PartyMember member in party.Members)
            {
                if (allies.Count >= starts.Count)
                {
                    break;
                }

                HexCoord start = starts[allies.Count];
                Combatant combatant = (party.RemotePeer is not null ? GuestFighter(member, id, start, cardData, fromShadow) : null) ?? NewAlly(member, id, start, cardData, !Escorts(party));
                id++;
                views[combatant] = member.View;
                allies.Add((combatant, party, member));
            }
        }

        if (allies.Count > 0)
        {
            Log.Info(LogCategory, $"Renfort : {string.Join(", ", parties.Select(p => p.Data.Name))} ({allies.Count} aventurier(s)).");
        }

        return allies;
    }

    private Combatant NewAlly(PartyMember member, int id, HexCoord start, Dictionary<CardDefinition, CardResource> cardData, bool ledByOther)
        => new(id, member.Data.Name, member.Data.Id, Team.Players, member.Data.Level, member.Data.MaxHp, member.Data.DecisionPoints, start, ToDeck(member.Data.Deck, cardData), new SeededRandom(_lifeRandom.Next(1, int.MaxValue)), member.Data.ToAiProfile(), member.Hp)
        {
            // Seul un groupe qu'il a engagé prend ses consignes : les autres ont leur meneur.
            FollowsCaptain = ledByOther,
            WeaponPower = member.Data.Weapon?.Power ?? 0,
            SpellPower = member.SpellPower + (member.Data.Weapon?.SpellPower ?? 0),
            Mana = member.Mana,
            CritChance = member.Data.Weapon?.CritChance ?? 0,
        };

    private static int RaisedHp(int maxHp) => System.Math.Max(1, Mathf.CeilToInt(maxHp * RaisedHealth));

    /// <summary>Le combat est joué : l'invité apprend ce qu'il y gagne. Son corps, lui, attend la fin de l'écran de combat.</summary>
    private void TellGuestOutcome(List<(Combatant Combatant, WorldParty Party, PartyMember Member)> allies, CombatSession session)
    {
        if (allies.FirstOrDefault(a => a.Party.RemotePeer is not null) is not { Combatant: { } combatant, Party: { } party, Member: { } member })
        {
            return;
        }

        bool lost = session.Outcome == CombatOutcome.Defeat;
        member.Hp = lost ? 0 : combatant.IsAlive ? combatant.Hp : RaisedHp(member.Data.MaxHp);
        member.Mana = combatant.Mana;
        // Mêmes règles que pour tous ceux qui se battent : l'expérience se partage, le butin se tire au sort.
        CombatRewards? gains = lost ? null : CombatRewards.Compute(session, combatant, _progress.Rules, session.Combatants.Count(c => c.Team == combatant.Team));
        if (session.Outcome == CombatOutcome.Fled && IsBelow(party) && _den is { } below)
        {
            _delver!.At = below.Plan.Entrance;
        }

        string text = session.Outcome switch
        {
            CombatOutcome.Victory when !combatant.IsAlive => $"{Hero.Name} t'a relevé.",
            CombatOutcome.Victory => $"Victoire aux côtés de {Hero.Name}.",
            CombatOutcome.Fled => "Vous avez pris la fuite.",
            _ => "Vous êtes tombés tous les deux.",
        };
        SendReport(party, text, session.Outcome == CombatOutcome.Victory, gains, _guestLoot, session.Outcome == CombatOutcome.Fled);
        _guestLoot = new Dictionary<string, int>();
    }

    /// <summary>Après le combat : blessures, morts, et retour des alliés sur leur dalle.</summary>
    private void ReturnAllies(List<(Combatant Combatant, WorldParty Party, PartyMember Member)> allies, CombatSession session)
    {
        var dead = new List<(WorldParty Party, string Name)>();
        foreach ((Combatant combatant, WorldParty party, PartyMember member) in allies)
        {
            // Le héros de l'invité : on lui raconte le combat (il se réveille au village s'il est tombé).
            if (party.RemotePeer is not null)
            {
                if (session.Outcome == CombatOutcome.Defeat)
                {
                    WakeGuest(party);
                }
                else if (!combatant.IsAlive)
                {
                    RenewGuestView(party);
                }

                member.View.Visible = true;
                member.View.Scale = Vector3.One;
                member.View.SnapTo(IsBelow(party) && _den is { } den ? den.At(_delver!.At) : Grid.CellToWorld(party.Cell) + member.Offset);
                member.View.PlayIdle();
                continue;
            }

            member.Hp = System.Math.Max(1, combatant.Hp);
            if (!combatant.IsAlive)
            {
                party.Members.Remove(member);
                dead.Add((party, member.Data.Name));
                member.View.QueueFree();
                Log.Info(LogCategory, $"{member.Data.Name} est tombé aux côtés du héros.");
                continue;
            }

            member.View.Visible = true;
            member.View.Scale = Vector3.One;
            member.View.SnapTo(CrewSpot(party, member) ?? Grid.CellToWorld(party.Cell) + member.Offset);
            member.View.PlayIdle();
        }

        RememberFight(allies.Select(a => a.Party).Distinct().ToList(), dead, session.Outcome, session.Combatants.Where(c => c.Team == Team.Monsters).MaxBy(c => c.Level)?.Name ?? string.Empty);
        foreach (WorldParty party in allies.Select(a => a.Party).Distinct())
        {
            // Un groupe rencontré sous terre y reste, tant que le héros n'est pas remonté.
            party.Busy = party == _crew || IsBelow(party);
            SheatheWeapons(party);
            party.NextThinkAt = _time + 2.0;
            if (party.RemotePeer is { } peer && _goneInFight == peer)
            {
                _goneInFight = null;
                DropGuest(party);
                continue;
            }

            if (party.Members.Count == 0)
            {
                _parties.Remove(party);
                _crew = party == _crew ? null : _crew;
                _partyRespawns.Add((party.Data, _time + party.Data.RespawnDelay));
                Log.Info(LogCategory, $"{party.Data.Name} a été anéanti.");
            }
        }
    }

    /// <summary>Un groupe qui escorte suit le héros au lieu de chasser pour son compte.</summary>
    private bool ThinkEscort(WorldParty party)
    {
        if (!Escorts(party))
        {
            return false;
        }

        // Une fois près du héros, le groupe marche avec lui, image par image (WalkEscort).
        if (!InFormation(party) && !InVillage(_heroCell))
        {
            party.NextThinkAt = _time + 0.8;
            StepParty(party, _heroCell);
        }

        return true;
    }

    // ───────────────────────────── Guilde : engager un groupe ─────────────────────────────

    /// <summary>Groupes qu'on peut engager à la guilde : nom, membres, prix, escorte en cours.</summary>
    private IReadOnlyList<(string Name, string Members, int Price, bool Escorting)> HireableParties()
        => _parties
            .Where(p => p.Members.Count > 0 && p.RemotePeer is null && BondWith(p.Data.Name) != Affiliation.Rival)
            .Select(p => (p.Data.Name, string.Join(", ", p.Members.Select(m => $"{m.Data.Name} (niv. {m.Data.Level})")), EscortPrice(p), Escorts(p)))
            .ToList();

    /// <summary>Prix d'un voyage ensemble : des alliés ne demandent que leurs frais.</summary>
    private int EscortPrice(WorldParty party) => party.Members.Count * EscortPricePerMember / (BondWith(party.Data.Name) == Affiliation.Allied ? 2 : 1);

    /// <summary>Engage un groupe : il rejoint le héros et l'escorte pendant <see cref="EscortDuration"/> s.</summary>
    private string? HireParty(string partyName)
    {
        WorldParty? party = _parties.FirstOrDefault(p => p.Data.Name == partyName && p.Members.Count > 0);
        if (party is null || Escorts(party) || BondWith(partyName) == Affiliation.Rival || !_purse.TrySpend(EscortPrice(party)))
        {
            return null;
        }

        party.EscortUntil = _time + EscortDuration;
        party.NextThinkAt = _time;
        Log.Info(LogCategory, $"{party.Data.Name} est engagé pour escorter le héros.");
        SaveNow();
        return $"{party.Data.Name} accepte le contrat : le groupe te rejoint et t'escortera pendant {EscortDuration / 60:0} minutes. Il combattra à tes côtés.";
    }
}
