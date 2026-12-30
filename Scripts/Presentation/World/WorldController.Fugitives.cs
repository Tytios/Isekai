using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les ennemis qui reviennent (§9.5) : qui s'échappe, qui l'on recroise, et ce qu'il a emporté. Les règles sont dans
/// <see cref="Fugitives"/>. Aucune annonce : on l'apprend à la taverne, ou en tombant dessus.
/// </summary>
public partial class WorldController
{
    /// <summary>Un inconnu qui s'enfuit ne revient pas toujours.</summary>
    private const int ComebackChance = 50;

    private Fugitives _fugitives = new();

    /// <summary>Ce qu'on vient de nous prendre, à dire au réveil.</summary>
    private string? _robbed;

    /// <summary>Victoire ou fuite : ce que deviennent ceux qui comptent. Rend les lignes à lire en fin de combat.</summary>
    private string SettleFugitives(CombatSession session, Dictionary<Combatant, WorldMonster> foes)
    {
        if (IsGuest || _den is not null || session.Outcome == CombatOutcome.Defeat)
        {
            return string.Empty;
        }

        var lines = new List<string>();
        foreach ((Combatant fighter, WorldMonster monster) in foes)
        {
            if (monster.FugitiveId is { } id && _fugitives.Find(id) is { } known)
            {
                if (!fighter.IsAlive && !fighter.HasFled)
                {
                    lines.Add(Fell(known, monster));
                }
                else if (fighter.HasFled)
                {
                    _fugitives.Again(id, Today, won: false);
                    lines.Add($"{known.Name} s'est encore échappé.");
                }
            }
        }

        bool thief = session.Goal?.Kind == FightGoalKind.Thief;
        KeyValuePair<Combatant, WorldMonster>? runaway = foes.Where(f => f.Key.HasFled && f.Value.FugitiveId is null && f.Value != _spared?.Foe && CanComeBack(f.Value))
            .OrderByDescending(f => thief && f.Key.Id == session.Goal!.Who).ThenByDescending(f => f.Value.Level).Select(f => (KeyValuePair<Combatant, WorldMonster>?)f).FirstOrDefault();
        if (runaway is { } gone && ((thief && gone.Key.Id == session.Goal!.Who) || _random.Next(0, 100) < ComebackChance))
        {
            Christen(gone.Value, won: false, null);
        }

        return string.Join("\n", lines);
    }

    private bool CanComeBack(WorldMonster monster) => IsRobber(monster) && !monster.Data.IsBoss && !monster.IsAlpha && !monster.IsGuardian && !monster.IsQuarry && !monster.IsExamBeast;

    private string Fell(Fugitive known, WorldMonster monster)
    {
        _fugitives.Forget(known.Id);
        int purse = 10 + (4 * monster.Level);
        _purse.Earn(purse);
        Log.Info(LogCategory, $"{known.Name} ne reviendra plus.");
        string text = $"{known.Name.ToUpperInvariant()} EST TOMBÉ. Dans ses poches : {Coins.Text(purse)}.";
        if (known.WeaponId is { } id && _weaponsById.TryGetValue(id, out WeaponResource? weapon))
        {
            GainWeapon(weapon);
            text += $"\nTu reprends ce qui est à toi : {weapon.Name}.";
        }

        return text;
    }

    /// <summary>Le héros est à terre. Si c'est un bandit ou un gobelin qui l'a eu, il se sert et disparaît.</summary>
    /// <returns>Vrai si le vainqueur est devenu quelqu'un : il n'est alors pas l'alpha de son territoire.</returns>
    private bool RobHero(List<WorldMonster> winners)
    {
        _robbed = null;
        if (IsGuest || _den is not null
            || winners.Where(m => m.FugitiveId is not null || (CanComeBack(m) && _fugitives.HasRoom)).OrderByDescending(m => m.FugitiveId is not null).ThenByDescending(m => m.Level).FirstOrDefault() is not { } winner)
        {
            return false;
        }

        // Il ne prend qu'une arme de rechange : jamais celle qu'on tient, ni la dernière.
        bool loaded = winner.FugitiveId is { } old && _fugitives.Find(old)?.WeaponId is not null;
        WeaponResource? taken = loaded ? null : _loadout.OwnedWeapons.Where(w => w.Slot == EquipSlot.MainHand && w.Id != _loadout.MainHand?.Id && _loadout.MainHand is not null)
            .OrderByDescending(w => w.Id == _loadout.BackMain?.Id).Select(w => _weaponsById.GetValueOrDefault(w.Id)).FirstOrDefault(w => w?.Look is not null);
        Fugitive? man = winner.FugitiveId is { } id ? _fugitives.Again(id, Today, won: true, taken?.Id) : Christen(winner, won: true, taken?.Id);
        if (man is null)
        {
            return false;
        }

        if (taken is not null)
        {
            Rearm(l =>
            {
                l.Remove(taken.Id);
                return true;
            });
        }

        _robbed = taken is null ? $"Le dernier que tu as vu debout avait l'air content de lui. On l'appelle {man.Name}." : $"Ton arme de rechange a disparu : {taken.Name}. On a vu {man.Name} s'éloigner avec.";
        Log.Info(LogCategory, $"{man.Name} a gagné{(taken is null ? string.Empty : $" et emporte {taken.Id}")}.");
        // Il ne reste pas à côté du corps.
        _monsters.Remove(winner);
        winner.View.QueueFree();
        return true;
    }

    private Fugitive? Christen(WorldMonster monster, bool won, string? weapon)
    {
        LivingWorldResource? living = Catalog.Living;
        Fugitive? man = _fugitives.Remember(monster.Data.Id, monster.Data.Clan == "goblins" ? living?.GoblinNames ?? System.Array.Empty<string>() : living?.BanditNames ?? System.Array.Empty<string>(), living?.Marks ?? System.Array.Empty<string>(), Today, MeetingCell(), won, weapon);
        if (man is not null)
        {
            Log.Info(LogCategory, $"{monster.Data.Name} s'échappe : ce sera {man.Name}, de retour au jour {man.BackOn}.");
        }

        return man;
    }

    /// <summary>Où on le recroisera : là où l'on s'est battu, ou au plus près si l'endroit est sûr.</summary>
    private HexCoord MeetingCell()
        => HexCoord.Range(_heroCell, 9).Where(c => IsLand(c) && !InCampZone(c) && _world.CellAt(c).Feature == HexFeature.None).OrderBy(c => c.DistanceTo(_heroCell)).ThenBy(c => c.Q).ThenBy(c => c.R).FirstOrDefault(_heroCell);

    /// <summary>Ceux qui sont de retour se montrent quand le héros approche, jamais sous ses yeux.</summary>
    private void ShowFugitives()
    {
        if (IsGuest)
        {
            return;
        }

        foreach (Fugitive man in _fugitives.Back(Today).Where(f => _monsters.All(m => m.FugitiveId != f.Id)))
        {
            var cell = new HexCoord(man.Q, man.R);
            if (cell.DistanceTo(_heroCell) is > 2 and <= 9 && !_fog.IsVisible(cell) && _monsters.All(m => m.Cell != cell))
            {
                BringBack(man, cell);
            }
        }
    }

    private WorldMonster? BringBack(Fugitive man, HexCoord cell)
    {
        if (Species.FirstOrDefault(s => s.Id == man.Species) is not { } species)
        {
            return null;
        }

        SpawnMonster(species, cell);
        WorldMonster monster = _monsters[^1];
        monster.FugitiveId = man.Id;
        monster.DisplayName = man.Name;
        monster.LevelBonus = man.Levels;
        monster.Hp = monster.MaxHp;
        if (man.WeaponId is { } id)
        {
            WearSpoil(monster, new Spoil(id, "toi"));
        }

        Log.Info(LogCategory, $"{man.Name} est de retour en {cell} (niveau {monster.Level}).");
        return monster;
    }

    /// <summary>Ce qu'on en dit à la taverne.</summary>
    private IEnumerable<Rumor> FugitiveFacts(TownTalkResource talk)
        => _fugitives.All.Select(f =>
        {
            var cell = new HexCoord(f.Q, f.R);
            string text = (Pick(f.WeaponId is not null ? talk.Robber : f.WonOnce ? talk.Winner : talk.Fugitive) ?? string.Empty)
                .Replace("{lieu}", Heading(cell, Grid.CellToWorld(VillageCell))).Replace("{nom}", f.Name).Replace("{marque}", f.Mark)
                .Replace("{arme}", f.WeaponId is { } id ? WeaponName(id) : string.Empty);
            return new Rumor(RumorKind.Monster, f.Id, text, f.Q, f.R);
        });
}
