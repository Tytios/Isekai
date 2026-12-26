using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le monde se souvient du héros (<see cref="Chronicle"/>) : les habitants commentent ses exploits et ses
/// défaites, et le barde en fait des chansons.
/// </summary>
public partial class WorldController
{
    private Chronicle _chronicle = new();

    private void RememberDeed(DeedKind kind, string subject)
    {
        _chronicle.Record(kind, subject, Today);
        Note(NoteKind.Deed, $"{InFrench(kind)} : {subject}");
        Log.Info(LogCategory, $"On en parlera : {kind}, {subject}.");
    }

    /// <summary>Ce qu'un combat laisse dans les mémoires. Un loup de plus ou de moins n'intéresse personne.</summary>
    private void RememberFight(CombatSession session, Dictionary<Combatant, WorldMonster> foes)
    {
        foreach ((Combatant combatant, WorldMonster monster) in foes.Where(f => !f.Key.IsAlive && !f.Key.HasFled))
        {
            _rumors.Prune(Today, r => r.Kind == RumorKind.Monster && r.Subject == monster.LairKey);
            if (monster.Data.IsBoss || monster.IsQuarry || monster.IsAlpha || monster.IsExamBeast)
            {
                HangTrophy(monster.Data, monster.DisplayName, monster.Level);
            }

            if (monster.Data.IsBoss)
            {
                RememberDeed(DeedKind.SlewBoss, monster.DisplayName);
            }
            else if (monster.IsQuarry || (monster.IsGuardian && monster.LevelBonus > 0))
            {
                RememberDeed(DeedKind.SlewAlpha, monster.DisplayName);
            }
            else if (monster.IsAlpha)
            {
                RememberDeed(DeedKind.SlewVeteran, monster.DisplayName);
            }
        }

        if (session.Outcome == CombatOutcome.Defeat && foes.FirstOrDefault(f => f.Key.IsAlive).Value is { } victor)
        {
            RememberDeed(DeedKind.Fell, victor.DisplayName);
        }
    }

    /// <summary>Un habitant commente ce que le héros a fait depuis la dernière fois, s'il y a de quoi.</summary>
    private string? Remark(Villager villager)
    {
        int day = Today;
        if (Catalog.Talk is not { } talk || _chronicle.Mention(villager.Data.Id, day) is not { } deed
            || talk.Deeds.FirstOrDefault(d => d.Kind == deed.Kind) is not { Lines.Length: > 0 } about)
        {
            return null;
        }

        // Chacun a sa façon de le dire : deux habitants croisés de suite ne répètent pas la même phrase.
        string line = about.Lines[(villager.Index + deed.Id) % about.Lines.Length];
        return Fill(line, deed, day);
    }

    private static string Fill(string line, Deed deed, int day)
    {
        string text = line.Replace("{sujet}", deed.Subject).Replace("{quand}", Chronicle.When(deed, day));
        return char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];
    }

    /// <summary>Un vers sur la dernière belle victoire, ou rien.</summary>
    private string? Verse() => Sing(Catalog.Talk?.Verses);

    /// <summary>La chanson entière.</summary>
    private string? Ballad() => Sing(Catalog.Talk?.Ballads);

    private string? Sing(string[]? songs)
        => songs is { Length: > 0 } && _chronicle.Ballad is { } deed ? Fill(songs[_talkRandom.Next(0, songs.Length)], deed, Today) : null;
}
