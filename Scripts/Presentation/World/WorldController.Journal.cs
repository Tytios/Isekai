using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le journal de partie (demande de l'auteur du 26/12/2026) : il note au fil du jeu, sur cet ordinateur seulement, de quoi
/// régler le rythme sur une vraie partie. Ce qui s'écrit est dans <see cref="PlayJournal"/> ; il se coupe dans les options.
/// </summary>
public partial class WorldController
{
    private readonly List<JournalNote> _journal = new();
    private string? _journalFile;
    private System.Threading.Tasks.Task _journalReport = System.Threading.Tasks.Task.CompletedTask;
    private double _journalBase;
    private ulong _journalStart;
    private bool _journalDirty;

    /// <summary>Où en était le héros à la dernière ligne : ce qui a changé depuis s'écrit tout seul.</summary>
    private int _notedLevel;
    private TutorialStep _notedStep;
    private readonly HashSet<string> _notedGrowth = new();

    /// <summary>Temps passé devant l'écran depuis le début de la partie. L'horloge du monde ne convient pas : dormir la fait sauter.</summary>
    private double JournalTime => _journalBase + ((Time.GetTicksMsec() - _journalStart) / 1000.0);

    private void StartJournal()
    {
        string[] args = OS.GetCmdlineUserArgs();
        // Les vérifications et les captures ne sont pas de vraies parties.
        bool rehearsal = DisplayServer.GetName() == "headless" || args.Any(a => a.StartsWith("--probe", System.StringComparison.Ordinal) || a.StartsWith("--balance", System.StringComparison.Ordinal) || a.StartsWith("--screenshot", System.StringComparison.Ordinal));
        if (rehearsal && !args.Contains("--play-journal"))
        {
            return;
        }

        _journalStart = Time.GetTicksMsec();
        try
        {
            Directory.CreateDirectory(JournalFolder);
            // Un héros, un journal : il le suit d'un monde à l'autre.
            _journalFile = Path.Combine(JournalFolder, $"journal_{_saves.HeroId[..System.Math.Min(8, _saves.HeroId.Length)]}");
            if (File.Exists(_journalFile + ".jsonl"))
            {
                _journal.AddRange(PlayJournal.Read(File.ReadLines(_journalFile + ".jsonl")));
                _journalBase = _journal.Count > 0 ? _journal[^1].At : 0;
            }
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            Log.Warning(LogCategory, $"Journal de partie indisponible : {e.Message}");
            _journalFile = null;
            return;
        }

        _notedLevel = _progress.Level;
        _notedStep = _tutorial.Step;
        _notedGrowth.UnionWith(GrowthNow().Select(g => g.Key));
        Note(NoteKind.Session, PlayJournal.Opened);
    }

    public static string JournalFolder => ProjectSettings.GlobalizePath("user://journal");

    /// <summary>Une ligne de plus. Elle part aussitôt dans le fichier : une fermeture brutale ne perd rien.</summary>
    private void Note(NoteKind kind, string what, FightNote? fight = null)
    {
        if (_journalFile is not { } file || !Game.Instance.Settings.Journal)
        {
            return;
        }

        var note = new JournalNote(System.Math.Round(JournalTime, 1), kind, what, _progress.Level, fight);
        _journal.Add(note);
        _journalDirty = true;
        try
        {
            File.AppendAllText(file + ".jsonl", PlayJournal.Write(note) + "\n");
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            Log.Warning(LogCategory, $"Journal de partie interrompu : {e.Message}");
            _journalFile = null;
        }
    }

    /// <summary>Le résumé suit la sauvegarde : le fichier à lire est toujours à jour. Le détail est à la suite, pour qui veut tout.</summary>
    private void WriteJournalReport()
    {
        NoteGrowth();
        if (!_journalDirty || _journalFile is not { } file)
        {
            return;
        }

        _journalDirty = false;
        // Tout le journal est relu à chaque fois : à côté, pour ne pas arrêter l'image.
        JournalNote[] notes = _journal.ToArray();
        _journalReport = _journalReport.ContinueWith(_ =>
        {
            try
            {
                File.WriteAllText(file + ".txt", $"{PlayJournal.Report(notes)}\n\nLE DÉTAIL, LIGNE PAR LIGNE\n{string.Join("\n", notes.Select(PlayJournal.Write))}\n");
            }
            catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
            {
                Log.Warning(LogCategory, $"Résumé du journal non écrit : {e.Message}");
            }
        }, System.Threading.Tasks.TaskScheduler.Default);
    }

    private IEnumerable<(string Key, string Text)> GrowthNow()
        => _progress.Skills.Select(id => ("s:" + id, $"Compétence : {Catalog.Skills?.Nodes.FirstOrDefault(s => s.Id == id)?.Name ?? id}"))
            .Concat(_progress.Collection.Select(id => ("c:" + id, _cardsById.TryGetValue(id, out Data.CardResource? card) ? $"Carte{(card.Path > 0 ? " transformée" : string.Empty)} : {card.Name}" : $"Carte : {id}")));

    /// <summary>Niveau, compétences et cartes se gagnent à vingt endroits : on regarde ce qui a changé, plutôt que de le demander à chacun.</summary>
    private void NoteGrowth()
    {
        if (_journalFile is null)
        {
            return;
        }

        if (_tutorial.Step != _notedStep && !_tutorial.IsDone)
        {
            Note(NoteKind.Step, $"Formation, étape {(int)_tutorial.Step} : {_tutorial.Step switch { TutorialStep.Spar => "le mannequin", TutorialStep.Report => "revenir la voir", TutorialStep.Gather => "une plante", TutorialStep.Dress => "la tenue", _ => _tutorial.Step.ToString() }}");
        }

        _notedStep = _tutorial.Step;
        if (_progress.Level > _notedLevel)
        {
            Note(NoteKind.Growth, $"Niveau {_progress.Level}");
        }

        _notedLevel = _progress.Level;
        foreach ((string key, string text) in GrowthNow().ToList())
        {
            if (_notedGrowth.Add(key))
            {
                Note(NoteKind.Growth, text);
            }
        }
    }

    /// <summary>L'auteur le lit aussi : pas de noms de code.</summary>
    private static string InFrench(System.Enum what) => what switch
    {
        ArenaPlace.Plain => "plaine", ArenaPlace.Forest => "forêt", ArenaPlace.Rocks => "rochers", ArenaPlace.Hill => "versant", ArenaPlace.Shore => "rive",
        ArenaPlace.Road => "route", ArenaPlace.Ruins => "ruines", ArenaPlace.Cave => "grotte", ArenaPlace.Vault => "salle bâtie", ArenaPlace.Cistern => "citerne", ArenaPlace.Mine => "carrière sans lumière",
        FightGoalKind.Waves => "plusieurs vagues", FightGoalKind.Thief => "rattraper la bourse", FightGoalKind.Hold => "tenir", FightGoalKind.Protect => "protéger quelqu'un", FightGoalKind.Ritual => "empêcher le rituel",
        DenSideKind.Cache => "coffre gardé", DenSideKind.Wounded => "blessé", DenSideKind.Rest => "braises", DenSideKind.Crawl => "fissure",
        DeedKind.QuestDone => "Quête rendue", DeedKind.QuestDropped => "Quête abandonnée", DeedKind.RuinSearched => "Ruine fouillée", DeedKind.FirstVisit => "Première visite", DeedKind.WonBrawl => "Bagarre gagnée",
        DeedKind.Fell => "Tombé face à", DeedKind.HelpedParty => "Groupe soigné", DeedKind.SlewAlpha => "Alpha abattu", DeedKind.SlewVeteran => "Vétéran abattu", DeedKind.SlewBoss => "Grande bête abattue",
        DeedKind.ClearedLair => "Lieu vidé", DeedKind.SpoilReturned => "Arme rendue", DeedKind.Escorted => "Escorte", DeedKind.RobbedWounded => "Blessé dépouillé", DeedKind.TendedWounded => "Blessé secouru", DeedKind.WorkDone => "Bâti au village", DeedKind.FairWon => "Jeu gagné",
        _ => what.ToString(),
    };

    /// <summary>Suit un combat jusqu'à sa fin ; appeler ce qui est renvoyé l'écrit.</summary>
    private System.Action<CombatSession> NoteFight(CombatSession session, Combatant hero, IReadOnlyCollection<WorldMonster> foes, ArenaPlace place)
    {
        var played = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        int swaps = 0, before = hero.Hp;
        ulong start = Time.GetTicksMsec();
        List<string> deck = hero.Cards.DrawPile.Concat(hero.Cards.Stances).Concat(hero.Cards.Hand).Concat(hero.Cards.Discard).Select(c => c.Definition.Name)
            .Concat(hero.Reserve?.Cards.DrawPile.Concat(hero.Reserve.Cards.Hand).Concat(hero.Reserve.Cards.Discard).Select(c => c.Definition.Name) ?? System.Array.Empty<string>())
            .Order(System.StringComparer.Ordinal).ToList();
        string who = string.Join(", ", foes.GroupBy(f => f.Data.Name).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key).Order(System.StringComparer.Ordinal));
        int level = foes.Count == 0 ? 0 : foes.Max(f => f.Level);
        _ = session.Events.Subscribe<CardPlayedEvent>(e =>
        {
            if (e.Source == hero)
            {
                played[e.Card.Name] = played.GetValueOrDefault(e.Card.Name) + 1;
            }
        });
        _ = session.Events.Subscribe<WeaponSwappedEvent>(e => swaps += e.Combatant == hero ? 1 : 0);
        return finished => Note(NoteKind.Fight, who, new FightNote(
            finished.Outcome switch { CombatOutcome.Victory => PlayJournal.Win, CombatOutcome.Fled => PlayJournal.Flight, _ => PlayJournal.Loss },
            InFrench(place), finished.Goal is { } goal ? InFrench(goal.Kind) : null, level, finished.Round, System.Math.Round((Time.GetTicksMsec() - start) / 1000.0, 1), before, System.Math.Max(0, hero.Hp), hero.MaxHp, swaps, played, deck));
    }
}
