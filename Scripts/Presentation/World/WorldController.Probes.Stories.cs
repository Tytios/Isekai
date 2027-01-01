using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Sondes des histoires : tous les chemins sont joués jusqu'au bout, scènes et gens compris.</summary>
public partial class WorldController
{
    private async Task ProbeWeather()
    {
        LeaveRoom();
        StandOn(HexCoord.Zero);
        foreach (WeatherKind kind in System.Enum.GetValues<WeatherKind>())
        {
            _weatherOverride = new Weather(kind, kind == WeatherKind.Clear ? 0f : 1f, Season.Spring);
            TickWeather(0.1f);
            await Frames(2);
            Probe((WeatherText().Length > 0) == (kind != WeatherKind.Clear) && VillageHudText().Contains(WeatherText(), System.StringComparison.Ordinal), $"{kind} : l'écran ne dit pas ce que le temps change");
            Probe(Weather.DampsFire == (kind is WeatherKind.Rain or WeatherKind.Storm or WeatherKind.Snow), $"{kind} : le feu ne s'y comporte pas comme prévu");
            Probe(kind != WeatherKind.Fog || Weather.Sight < 0.7f, "le brouillard ne cache pas le héros");
        }

        _weatherOverride = null;
        // L'annonce d'un habitant doit tomber juste.
        for (int hours = 0; hours < 24 * 30; hours += 6)
        {
            double now = PlaySeconds + (hours / 24.0 * DayClock.DayLengthSeconds);
            Probe(WeatherClock.Next(Seed, now) is not { } next || WeatherClock.At(Seed, now + ((next.Hours + 1) / 24.0 * DayClock.DayLengthSeconds)).Kind == next.Kind, $"dans {hours} h, on annonce un temps qui ne vient pas");
        }
    }

    /// <summary>Les sons du monde suivent le lieu et l'heure, et un silence prévient d'une bête.</summary>
    private async Task ProbeNature()
    {
        double? kept = _hourOverride;
        _weatherOverride = new Weather(WeatherKind.Clear, 0f, Season.Spring);
        _hourOverride = 7;
        TickNature(0.1f);
        await Frames(2);
        Probe(_nature.Heard.Birds > 0.2f || HushAround(_heroView.GlobalPosition) > 0f, "aucun oiseau à sept heures du matin");
        _hourOverride = 0;
        TickNature(0.1f);
        Probe(_nature.Heard is { Birds: 0f, Crickets: > 0.1f } || HushAround(_heroView.GlobalPosition) > 0f, "la nuit n'a pas ses grillons");
        if (_monsters.FirstOrDefault(m => m.Data.Temperament == Isekai.Simulation.World.Temperament.Aggressive) is { } beast)
        {
            Probe(HushAround(beast.View.GlobalPosition) == 1f, $"les oiseaux chantent à côté de : {beast.Data.Name}");
        }

        HexCoord? shore = HexCoord.Range(HexCoord.Zero, 30).Where(c => _world.CellAt(c).IsWalkable && c.Neighbors().Any(n => _world.CellAt(n).Terrain == HexTerrain.Water)).Select(c => (HexCoord?)c).FirstOrDefault();
        if (shore is { } bank)
        {
            StandOn(bank);
            TickNature(0.1f);
            Probe(_nature.Heard.Water > 0.5f, "on n'entend pas l'eau depuis la rive");
        }

        int before = _nature.Calls;
        for (int i = 0; i < 1200; i++)
        {
            TickNature(0.1f);
        }

        Probe(_nature.Calls > before, "aucune voix isolée en deux minutes");
        _hourOverride = kept;
        _weatherOverride = null;
        StandOn(HexCoord.Zero);
    }

    private async Task ProbeStories()
    {
        _tutorial.Skip();
        await ProbeChapter();
        (Erasures alive, _erasures) = (_erasures, new Erasures(new[] { Erasures.First }));
        StoryLog kept = _stories;
        int purse = _purse.Copper;
        Probe(Catalog.Stories.Count >= 3, "il manque des histoires");
        foreach (TaleResource story in Catalog.Stories)
        {
            foreach (string problem in story.Plan.Problems())
            {
                Probe(false, $"{story.Id}, {problem}");
            }

            Settlement village = _settlements.First(s => s.Data.Id == story.Village);
            bool Lives(string id, string? where = null) => id == HildaId || _settlements.Any(s => s.Data.Id == (where is { Length: > 0 } ? where : story.Village) && s.Data.Villagers.Any(v => v.Id == id && v.Post != "desk"));
            bool IsAsked(StoryStepResource s) => s.Topic.Length > 0 && (s.Villager.Length > 0 ? Lives(s.Villager, s.Village) : s.Choices.Count > 0 && s.Choices.All(c => Lives(c.With, s.Village) && c.Pitch.Length > 0));
            bool IsThere(string spot) => _settlements.SelectMany(s => s.Houses).Any(h => spot.StartsWith(h.Place + "/", System.StringComparison.Ordinal) && h.Describe(spot[(h.Place.Length + 1)..]).Length > 0);
            Probe(story.Steps[0].Villager.Length > 0 && story.Whispers.Length > 0, $"{story.Id} : personne pour la commencer");
            Probe(story.Steps.All(s => s.Dungeon.Length > 0 ? SiteOf(s.Dungeon) is not null && s.Prompt.Length > 0 : s.Spot.Length > 0 ? IsThere(s.Spot) : s.Scene is null ? IsAsked(s) : s.Scene.Stage is not null), $"{story.Id} : une étape sans personne ni endroit");
            Probe(story.Steps.SelectMany(s => s.Leads).All(l => l.Goal.Length > 0 && l.Text.Length > 0 && l.Note.Length > 0 && (l.Scene is { Stage: not null } || (Lives(l.Villager) && l.Topic.Length > 0))), $"{story.Id} : une piste sans personne ni endroit");
            Probe(!story.IsPosted || _guild.Quests.Any(q => q.Kind == QuestKind.Inquiry && q.TargetId == story.Id && q.Once), $"{story.Id} : une enquête sans contrat au tableau");
            Probe(story.Steps.All(s => s.Goal.Length > 0 && s.Text.Length > 0 && ((s.Prey is null && s.Enough == 0) || s.Waiting.Length > 0) && s.Choices.All(c => c.Reply.Length > 0 && c.Note.Length > 0)), $"{story.Id} : un texte manque");
            HashSet<string> ids = story.Steps.SelectMany(s => s.Choices).Select(c => c.Id).ToHashSet();
            Probe(story.Echoes.All(e => ids.Contains(e.Choice) && (e.Scene is not null || (Lives(e.Villager) && e.Lines.Length > 0))), $"{story.Id} : une suite ne mène à personne");
            Probe(story.Steps.SelectMany(s => s.Choices).Where(c => c.Next.Length == 0).All(c => story.Echoes.Any(e => e.Choice == c.Id)), $"{story.Id} : une fin ne laisse aucune trace");
            int paths = 0;
            var tried = new HashSet<string>();
            var todo = new Queue<List<string>>();
            todo.Enqueue(new List<string>());
            while (todo.TryDequeue(out List<string>? path))
            {
                Replay(story, path);
                IReadOnlyList<StoryChoicePlan> options = _stories.Options(story.Plan, AdventurerRank.S);
                if (options.Count == 0)
                {
                    paths++;
                    Probe(_stories.IsOver(story.Id), $"{story.Id} : bloqué après {string.Join(", ", path)}");
                    Probe(Echoes(story).Any(), $"{story.Id} : {string.Join(", ", path)} ne laisse rien");
                }

                foreach (StoryChoicePlan option in options)
                {
                    tried.Add(option.Id);
                    todo.Enqueue(path.Append(option.Id).ToList());
                }
            }

            Probe(tried.SetEquals(ids) && paths >= 4, $"{story.Id} : des choix que personne ne verra jamais");
            TakeContract(story);
            await ProbeStoryScenes(story);
        }

        (_stories, _erasures) = (kept, alive);
        _purse.TrySpend(System.Math.Max(0, _purse.Copper - purse));
        StandOn(HexCoord.Zero);
        TickStories();
    }

    /// <summary>Rejoue une suite de choix depuis le début, chasses comprises.</summary>
    private void Replay(TaleResource story, IEnumerable<string> path)
    {
        _stories = new StoryLog();
        foreach (string choice in path)
        {
            Probe(_stories.Choose(story.Plan, AdventurerRank.S, choice), $"{story.Id} : « {choice} » est refusé");
            foreach (StoryLeadPlan lead in Enumerable.Range(0, 9).SelectMany(_ => _stories.Leads(story.Plan, AdventurerRank.S)))
            {
                _stories.Follow(story.Plan, AdventurerRank.S, lead.Id);
            }

            while (_stories.PreyLeft(story.Plan, AdventurerRank.S) > 0)
            {
                _stories.Slay(new[] { story.Plan }, _stories.StepOf(story.Plan, AdventurerRank.S)!.Prey);
            }
        }
    }

    /// <summary>L'histoire jouée pour de vrai, premier choix partout : on y va, on parle, on paie, et ce qui reste est là.</summary>
    private async Task ProbeStoryScenes(TaleResource story)
    {
        Probe(_guild.Rank >= story.MinRank, $"{story.Id} : le héros de la sonde n'a pas le rang");
        _stories = new StoryLog();
        for (int guard = 0; guard < 12 && CurrentStep(story) is { } step; guard++)
        {
            if (step.Scene is { } scene)
            {
                await ProbeScene(story, scene);
            }

            if (step.IsTrial)
            {
                Probe(Trial is { } trial && trial.Step == step && ChapterText().Contains(trial.Rule.Short, System.StringComparison.Ordinal) && !IsInAnOrder, $"{story.Id} : {step.Id} ne dit pas comment se battre");
            }
            else if (step.Dungeon.Length > 0)
            {
                await ProbeDungeonStep(story, step);
            }

            if (step.Leads.Count > 0)
            {
                await ProbeLeads(story, step);
            }

            while (_stories.PreyLeft(story.Plan, _guild.Rank) > 0)
            {
                Probe(_stories.Options(story.Plan, _guild.Rank).Count == 0, $"{story.Id} : la chasse ne sert à rien");
                _stories.Slay(Stories.Select(s => s.Plan), step.Prey!.Id);
            }

            _stamina.RestFully();
            if (step.Choices.FirstOrDefault(c => c.Branch is not null)?.Branch is { } branch)
            {
                TrainBranch(branch.Family);
            }

            StoryChoiceResource choice = step.Choices.First(c => _stories.Options(story.Plan, _guild.Rank).Any(o => o.Id == c.Id));
            if (choice.Gives is { } gift)
            {
                Probe(!CanDecide(choice) || _inventory.Count(gift.Id) >= choice.GivesCount, $"{story.Id} : « {choice.Id} » se fait les mains vides");
                _inventory.Add(gift.Id, choice.GivesCount);
            }

            int copper = _purse.Copper;
            Probe(Decide(story, choice) is { Length: > 0 }, $"{story.Id} : « {choice.Id} » ne marche pas");
            Probe(_purse.Copper == copper + choice.Copper && Decide(story, choice) is null, $"{story.Id} : « {choice.Id} » se paie mal ou se répète");
            Probe(CaptureSave().World.Stories[story.Id].Path.Contains(choice.Id), $"{story.Id} : le choix n'est pas sauvegardé");
            Probe(ReadStories().Any(e => e.Title == story.Title && e.Notes.Count > 0 && (e.Goal.Length > 0) != _stories.IsOver(story.Id)), $"{story.Id} : le carnet n'en dit rien");
        }

        Probe(_stories.IsOver(story.Id), $"{story.Id} ne finit pas");
        if (story.IsPosted)
        {
            QuestDefinition contract = _guild.ActiveQuests.First(q => q.TargetId == story.Id);
            Probe(StatusNow(contract) == QuestStatus.Ready, $"{story.Id} : nommé quelqu'un, et le contrat n'est pas rempli");
            _guild.Abandon(contract.Id);
        }

        if (story.Ending is not null)
        {
            await ProbeEnding(story);
        }

        foreach (StoryEchoResource echo in Echoes(story).Where(e => e.Scene is not null))
        {
            await ProbeScene(story, echo.Scene!);
        }
    }

    /// <summary>Le contrat en poche, quitte à faire de la place.</summary>
    private void TakeContract(TaleResource story)
    {
        if (!story.IsPosted || HoldsContract(story))
        {
            return;
        }

        Probe(CurrentStep(story) is null, $"{story.Id} : l'enquête avance sans contrat");
        QuestDefinition contract = _guild.Quests.First(q => q.Kind == QuestKind.Inquiry && q.TargetId == story.Id);
        _guild.ActiveQuests.ToList().ForEach(q => _guild.Abandon(q.Id));
        while (!QuestBoard.IsNear(_guild.Rank, contract.MinRank) && _guild.Rank < contract.MinRank)
        {
            _guild.AddRankPoints(1000, Guild.QuestsPerRank);
            _guild.BeginExam(HexCoord.Zero);
            _guild.PassExam();
            _guild.Promote();
        }

        Probe(_guild.Accept(contract.Id, _inventory, PlaySeconds) || HoldsContract(story), $"{story.Id} : contrat refusé au rang {_guild.Rank}");
    }

    /// <summary>On ne conclut pas trop tôt, chaque piste se suit pour de vrai et se retrouve dans le carnet.</summary>
    private async Task ProbeLeads(TaleResource story, StoryStepResource step)
    {
        Probe(_stories.Options(story.Plan, _guild.Rank).Count == 0, $"{story.Id} : on accuse sans avoir rien vu");
        while (Leads(story).FirstOrDefault(l => !IsFollowed(story, l)) is { } lead)
        {
            Probe(PlaceOf(story) is not null && ReadStories().First(e => e.Title == story.Title).Leads.Count > 0, $"{story.Id} : le carnet ne dit pas où chercher");
            if (lead.Scene is { } scene)
            {
                await ProbeScene(story, scene);
            }

            Probe(FollowLead(story, lead).StartsWith(lead.Text, System.StringComparison.Ordinal) && IsFollowed(story, lead) && FollowLead(story, lead) == lead.Text, $"{story.Id} : la piste {lead.Id} se perd");
            Probe(CaptureSave().World.Stories[story.Id].Seen.Contains(lead.Id) && ReadStories().First(e => e.Title == story.Title).Notes.Contains(lead.Note), $"{story.Id} : la piste {lead.Id} n'est pas notée");
        }

        Probe(step.Leads.All(l => IsFollowed(story, l)) && _stories.Options(story.Plan, _guild.Rank).Count == step.Choices.Count, $"{story.Id} : tout vu, et tous les noms ne se proposent pas");
    }

    /// <summary>L'étape ne se lit qu'une fois le maître battu, à l'entrée de son donjon.</summary>
    private async Task ProbeDungeonStep(TaleResource story, StoryStepResource step)
    {
        DungeonSite site = SiteOf(step.Dungeon)!;
        (TrophyRoom trophies, OutingRecord record) = (_trophies, RecordOf(site));
        _trophies = new TrophyRoom();
        _outingRecords[step.Dungeon] = new OutingRecord();
        StandOn(site.Cell);
        await Frames(2);
        Probe(!IsUnlocked(step) && StoryOffer(_heroView.GlobalPosition) is null, $"{story.Id} : {step.Id} se lit avant d'avoir vidé le donjon");
        Probe(StoriesOnMap().Any(p => p.Cell == site.Cell) || !_stories.IsStarted(story.Id), $"{story.Id} : {step.Dungeon} n'est pas marqué sur la carte");
        KeepMemento(site);
        _outingRecords[step.Dungeon] = new OutingRecord(1, 3);
        Probe(IsUnlocked(step) && ChapterText().Length > 0, $"{story.Id} : {step.Id} reste fermé");
        if (IsInstanceValid(site.View))
        {
            _heroView.SnapTo(site.View!.GlobalPosition);
            Probe(StoryOffer(_heroView.GlobalPosition) is not null, $"{story.Id} : rien à lire à l'entrée de {step.Dungeon}");
        }

        _trophies = trophies;
        _outingRecords[step.Dungeon] = record;
    }

    /// <summary>Les planches de fin se lisent, la page se tourne, et la partie reprend.</summary>
    private async Task ProbeEnding(TaleResource story)
    {
        Probe(_ending == story, $"{story.Id} : la fin ne vient pas");
        _choiceMenu.Close();
        _ = PlayEnding(story);
        for (int i = 0; i < 600 && FindChild("ChapterScreen", true, false) is null; i++)
        {
            await Frames(1);
        }

        var screen = FindChild("ChapterScreen", true, false) as UI.ChapterScreen;
        Probe(screen is not null && UI.StoryPlayer.DurationOf(story.Ending!) < 40f, $"{story.Id} : la fin ne se joue pas, ou elle traîne");
        screen?.Hurry();
        for (int i = 0; i < 900 && _changingRoom; i++)
        {
            await Frames(1);
        }

        Probe(!_changingRoom && _ending is null, $"{story.Id} : la partie ne reprend pas après la fin");
    }

    /// <summary>Outil de développement : une histoire avancée jusque-là, le héros devant la scène.</summary>
    private void DemoStory(string[] parts)
    {
        _tutorial.Skip();
        TaleResource story = Catalog.Stories.First(s => s.Id == parts[0]);
        Replay(story, parts.Length > 1 ? parts[1].Split(',', System.StringSplitOptions.RemoveEmptyEntries) : System.Array.Empty<string>());
        TakeContract(story);
        if (story.IsChapter && !IsOtherHilda)
        {
            _firstDays = new FirstDays(Days(), "done");
            Erase();
        }

        if (parts.Contains("end"))
        {
            _ = PlayEnding(story);
            return;
        }

        if (StoryScenes().LastOrDefault(s => s.Story == story).Scene is { } scene)
        {
            HexCoord cell = StoryCell(story, scene);
            StandOn(cell);
            TickStories();
            _heroView.SnapTo(Grid.OnGround(Grid.CellToWorld(cell) + new Godot.Vector3(1.2f, 0f, 3.6f)));
            RefreshFog(force: true);
            if (parts.Contains("open") && _storyViews.TryGetValue(scene, out Godot.Node3D? view))
            {
                VisitStory(story, scene, view);
            }
        }

        if (parts.Contains("talk") || parts.Contains("sell"))
        {
            StandOn(_settlements.First(s => s.Data.Id == story.Village).Cell);
        }

        // « talk » : toutes les pistes suivies, on revient en parler ; « sell » : un contrat rempli que quelqu'un d'autre convoite.
        if (parts.Contains("talk") && CurrentStep(story) is { Villager: HildaId })
        {
            TalkToInstructor();
        }
        else if (parts.Contains("talk") && CurrentStep(story) is { Villager.Length: > 0 } step)
        {
            Villager asker = Villagers.First(v => v.Data.Id == step.Villager);
            _heroView.SnapTo(asker.View.GlobalPosition + new Godot.Vector3(1.2f, 0f, 1.2f));
            StoryChoices(asker.Data.Id, asker.Data.Name).First(c => c.Label == step.Topic.ToUpperInvariant()).Action();
        }

        if (parts.Contains("sell"))
        {
            QuestDefinition pelts = _guild.Quests.First(q => QuestSource(q.Id) is { Bidder.Length: > 0 } && q.Kind == QuestKind.Gather);
            _guild.Accept(pelts.Id, _inventory, PlaySeconds);
            _inventory.Add(pelts.TargetId, pelts.Count);
            OpenCounter(Villagers.First(v => v.Data.Post == "desk"));
        }

        if (parts.Contains("journal"))
        {
            OpenJournal(UI.JournalPage.Stories);
        }
    }

    private async Task ProbeScene(TaleResource story, StorySceneResource scene)
    {
        // On s'éloigne d'abord : la scène d'avant s'en va hors de vue.
        StandOn(HexCoord.Zero);
        TickStories();
        HexCoord cell = StoryCell(story, scene);
        Probe(!InCampZone(cell) && IsLand(cell) && !OnAnyRoad(cell), $"{story.Id} : une scène mal placée, en {cell}");
        StandOn(cell);
        await Frames(2);
        RefreshFog(force: true);
        TickStories();
        TickStories();
        Probe(_storyViews.TryGetValue(scene, out Godot.Node3D? view) && StoryOffer(view.GlobalPosition) is not null, $"{story.Id} : rien à voir en {cell}");
    }
}
