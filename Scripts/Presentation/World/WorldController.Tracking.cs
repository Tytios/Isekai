using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.UI;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>La quête suivie : une seule, sous le cadre du héros, et seule à avoir son losange d'or sur la boussole.</summary>
public partial class WorldController
{
    private QuestTracking _tracking = new();
    private QuestPanel? _questPanel;

    /// <summary>Tout ce qu'on a promis : papiers de la guilde, lieux à relever, services.</summary>
    private List<string> OpenQuestIds()
        => _guild.ActiveQuests.OrderByDescending(q => q.Urgent).Select(q => q.Id)
            .Concat(RuinRequests().Select(r => r.Work.Id))
            .Concat(OpenFavours().Select(f => f.Favour.Id)).Distinct().ToList();

    private void RefreshTracking()
    {
        _tracking.Refresh(OpenQuestIds());
        if (_questPanel is null || _tracking.Followed.Count == 0)
        {
            _questPanel?.Show(System.Array.Empty<QuestLine>());
            return;
        }

        Teach(LessonBook.Quest);
        Dictionary<string, JournalEntry> entries = ReadJournal().GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
        if (_tracking.Followed.Any(id => entries.GetValueOrDefault(id)?.Ready == true))
        {
            Teach(LessonBook.QuestReady);
        }

        _questPanel.Show(_tracking.Followed.Select(entries.GetValueOrDefault).OfType<JournalEntry>()
            .Select(e => new QuestLine(e.Id, e.Ready ? e.Next : ShortGoal(e.Paper.Goal), e.Done, e.Count, e.Ready) { Clause = ClauseLine(e.Id).Text, ClauseKept = ClauseLine(e.Id).Kept }).ToList());
    }

    /// <summary>« 2 × Gobelin sorcier » : les hexagones donnent le compte, on ne garde que le nom s'il n'y a qu'une chose à faire.</summary>
    private static string ShortGoal(string goal) => !goal.Contains(',') && goal.Split(" × ", 2) is [var count, var what] && int.TryParse(count, out _) ? what : goal;

    private void TickQuestPanel()
    {
        _voice.Visible = _combat is null && Hud.Visible && (!MenuOpen || _craftMenu.IsOpen || _stage?.IsOpen == true);
        if (_questPanel is not null)
        {
            _questPanel.Visible = _combat is null && !MenuOpen && Hud.Visible && _counterView?.Current != true && Hall?.Board.IsOpen != true;
        }
    }

    /// <summary>Le carnet : suivre cette quête, ou l'ôter de l'écran.</summary>
    private void FollowQuest(string id)
    {
        _tracking.Toggle(id);
        _nextCompassAt = 0;
        RefreshTracking();
        SaveNow();
    }
}
