using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Isekai.Data;
using Isekai.Simulation.Hex;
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
        StoryLog kept = _stories;
        Probe(Catalog.Stories.Count >= 3, "il manque des histoires");
        foreach (TaleResource story in Catalog.Stories)
        {
            foreach (string problem in story.Plan.Problems())
            {
                Probe(false, $"{story.Id}, {problem}");
            }

            Settlement village = _settlements.First(s => s.Data.Id == story.Village);
            bool Lives(string id) => village.Data.Villagers.Any(v => v.Id == id && v.Post != "desk");
            Probe(story.Steps[0].Villager.Length > 0 && story.Whispers.Length > 0, $"{story.Id} : personne pour la commencer");
            Probe(story.Steps.All(s => s.Scene is null ? Lives(s.Villager) && s.Topic.Length > 0 : s.Scene.Stage is not null), $"{story.Id} : une étape sans personne ni endroit");
            Probe(story.Steps.All(s => s.Goal.Length > 0 && s.Text.Length > 0 && (s.Prey is null || s.Waiting.Length > 0) && s.Choices.All(c => c.Reply.Length > 0 && c.Note.Length > 0)), $"{story.Id} : un texte manque");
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
            await ProbeStoryScenes(story);
        }

        _stories = kept;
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

            while (_stories.PreyLeft(story.Plan, _guild.Rank) > 0)
            {
                Probe(_stories.Options(story.Plan, _guild.Rank).Count == 0, $"{story.Id} : la chasse ne sert à rien");
                _stories.Slay(Stories.Select(s => s.Plan), step.Prey!.Id);
            }

            _stamina.RestFully();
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
        foreach (StoryEchoResource echo in Echoes(story).Where(e => e.Scene is not null))
        {
            await ProbeScene(story, echo.Scene!);
        }
    }

    /// <summary>Outil de développement : une histoire avancée jusque-là, le héros devant la scène.</summary>
    private void DemoStory(string[] parts)
    {
        _tutorial.Skip();
        TaleResource story = Catalog.Stories.First(s => s.Id == parts[0]);
        Replay(story, parts.Length > 1 ? parts[1].Split(',', System.StringSplitOptions.RemoveEmptyEntries) : System.Array.Empty<string>());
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
