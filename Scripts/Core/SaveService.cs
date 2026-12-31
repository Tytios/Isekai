using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Saves;

namespace Isekai.Core;

/// <summary>
/// Sauvegarde des parties sur le disque (dossier utilisateur de Godot, <c>user://saves/</c>).
/// Accès : <c>Game.Instance.Saves</c>.
/// </summary>
/// <remarks>
/// <para>
/// Le contenu (<see cref="SaveGame"/>), sa conversion en JSON et les noms d'emplacements vivent dans
/// la simulation ; ce service lit et écrit les fichiers. Trois emplacements ; le premier garde le
/// nom de fichier d'origine (« partie.json ») : les parties d'avant restent donc là.
/// </para>
/// <para>
/// Quand la partie est-elle écrite ? Aux moments forts (fin de combat, camp, marche), toutes les
/// <see cref="AutoSaveSeconds"/> secondes quoi qu'il arrive, quand la fenêtre perd le focus, et quand
/// on quitte. Le monde branche <see cref="Capture"/> ; le service décide quand s'en servir.
/// </para>
/// <para>
/// Contre les plantages : on écrit un fichier temporaire, on le relit, puis on le renomme ; la
/// sauvegarde précédente reste à côté (« .bak ») et prend le relais si la dernière est illisible.
/// En jouant (<see cref="SaveSoon"/>), tout ce qui touche au disque se fait à côté : relire deux fois le fichier arrêtait
/// l'image un dixième de seconde. Qui lit une partie attend d'abord que la dernière écriture soit finie.
/// Un fichier témoin, effacé à la sortie normale, permet de prévenir le joueur après un arrêt brutal.
/// </para>
/// <para>
/// Chez un ami (<see cref="Visit"/>), on ne garde que le personnage : le monde de cette partie reste tel qu'on l'a
/// laissé (<see cref="WorldVisit"/>).
/// </para>
/// <para>
/// Un lancement direct de développement (<c>--start=Exploration</c>) ne touche jamais aux vraies
/// parties, sauf avec <c>--save-slot=nom</c>, qui utilise un fichier de test.
/// </para>
/// </remarks>
public sealed class SaveService : IGameService
{
    /// <summary>Intervalle de la sauvegarde automatique.</summary>
    public const double AutoSaveSeconds = 120;

    private const string LogCategory = "Saves";
    private const string Folder = "user://saves";
    private const string SlotArgumentPrefix = "--save-slot=";
    private const string RunningMark = Folder + "/en_cours";

    private static readonly string[] SlotFiles = { "partie", "partie_2", "partie_3" };

    private string? _testFile;
    private int _slot;
    private string _name = SaveSlots.DefaultName(0);
    private ulong _lastWriteAt;

    /// <summary>Dernière écriture en cours, à côté du jeu.</summary>
    private Task _writing = Task.CompletedTask;

    /// <summary>Pendant une visite : ma partie telle que je l'ai laissée.</summary>
    private SaveGame? _home;

    /// <summary>Vrai quand la partie en cours doit être sauvegardée (choisie depuis le menu).</summary>
    public bool IsActive { get; private set; }

    /// <summary>Identité du personnage joué : le monde d'un ami s'en souvient d'une visite à l'autre.</summary>
    public string HeroId { get; private set; } = NewHeroId();

    /// <summary>Le nom donné à cette partie.</summary>
    public string GameName => _name;

    /// <summary>On joue dans le monde d'un ami.</summary>
    public bool IsVisiting => _home is not null;

    /// <summary>On revoit la formation dans une partie à part : rien n'en est écrit.</summary>
    public bool IsReview { get; private set; }

    /// <summary>La partie à rouvrir une fois la formation revue.</summary>
    public int? AfterReview { get; private set; }

    /// <summary>Sauvegarde à reprendre au prochain chargement du monde (null : nouvelle partie).</summary>
    public SaveGame? PendingLoad { get; private set; }

    /// <summary>Apparence choisie à l'écran de création, pour la nouvelle partie (null : le héros par défaut).</summary>
    public HeroLook? PendingLook { get; set; }

    /// <summary>Photographie de la partie en cours, branchée par le monde tant qu'il est chargé.</summary>
    public Func<SaveGame>? Capture { get; set; }

    /// <summary>Le jeu ne s'était pas fermé normalement la dernière fois.</summary>
    public bool RecoveredFromCrash { get; private set; }

    /// <summary>La sauvegarde périodique vient d'avoir lieu (petit avis à l'écran).</summary>
    public event Action? AutoSaved;

    public void Initialize()
    {
        // Emplacement de test : sauvegarde active d'office, et reprise si le fichier existe.
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(SlotArgumentPrefix, StringComparison.Ordinal)) is { } arg)
        {
            _testFile = arg[SlotArgumentPrefix.Length..];
            IsActive = true;
            PendingLoad = Read(PathOf(0));
            Recognize(PendingLoad);
            Log.Info(LogCategory, $"Emplacement de test « {_testFile} » ({(PendingLoad is null ? "nouvelle partie" : "reprise")}).");
        }

        // Une erreur qui va fermer le jeu : dernière chance d'écrire la partie.
        AppDomain.CurrentDomain.UnhandledException += OnFatalError;
        RecoveredFromCrash = _testFile is null && FileAccess.FileExists(RunningMark);
    }

    public void Update(double delta)
    {
        // En temps réel : ni le ralenti d'un combat ni la pause ne repoussent la sauvegarde.
        if (IsActive && Capture is not null && Time.GetTicksMsec() - _lastWriteAt >= AutoSaveSeconds * 1000 && SaveSoon())
        {
            AutoSaved?.Invoke();
        }
    }

    public void Shutdown()
    {
        SaveNow();
        AppDomain.CurrentDomain.UnhandledException -= OnFatalError;
        RemoveFile(RunningMark, onlyIf: _testFile is null);
    }

    // ───────────────────────────── Emplacements ─────────────────────────────

    /// <summary>Résumé de chaque emplacement (null : libre, ou illisible).</summary>
    public IReadOnlyList<SaveSummary?> Slots()
        => Enumerable.Range(0, SaveSlots.Count).Select(i => Read(PathOf(i)) is { } save ? SaveSummary.Of(save, i) : null).ToList();

    /// <summary>La partie jouée en dernier, celle de « Continuer ».</summary>
    public SaveSummary? Latest => Slots().OfType<SaveSummary>().OrderByDescending(s => s.SavedAtUtc).FirstOrDefault();

    /// <summary>Commence une partie dans cet emplacement ; elle y remplacera l'ancienne.</summary>
    public void StartNewGame(int slot, string? name = null)
    {
        Activate(slot, SaveSlots.CleanName(name, slot));
        PendingLoad = null;
        PendingLook = null;
        HeroId = NewHeroId();
    }

    /// <summary>
    /// Revoit la formation avec l'apparence de ce personnage, sans lire ni écrire sa partie : aucun emplacement n'est actif.
    /// </summary>
    public void BeginReview(int slot)
    {
        PendingLook = Read(PathOf(slot))?.Hero.Look;
        PendingLoad = null;
        IsActive = false;
        IsReview = true;
        AfterReview = slot;
    }

    /// <summary>La formation est revue, ou abandonnée. Rend la partie à rouvrir.</summary>
    public int? EndReview()
    {
        int? slot = AfterReview;
        (IsReview, AfterReview) = (false, null);
        return slot;
    }

    /// <summary>
    /// Part chez un ami avec le personnage choisi : le prochain monde chargé sera le sien. Un personnage tout neuf convient.
    /// </summary>
    /// <param name="world">Son monde.</param>
    /// <param name="memory">Ce qu'il se rappelle de ce personnage.</param>
    /// <param name="at">Où l'on arrive.</param>
    public void Visit(SaveGame world, VisitorSave? memory, HexCoord at)
    {
        _home = PendingLoad ?? new SaveGame { Hero = new HeroSave { Look = PendingLook } };
        PendingLook = null;
        PendingLoad = WorldVisit.Enter(_home, world, memory, at);
        Log.Info(LogCategory, $"Visite chez un ami ({(memory is null ? "première fois" : "déjà venu")}) : seul le personnage sera sauvegardé.");
    }

    /// <summary>Reprend la partie de cet emplacement. Faux si elle est absente ou illisible.</summary>
    public bool ContinueGame(int slot)
    {
        if (Read(PathOf(slot)) is not { } save)
        {
            return false;
        }

        Activate(slot, SaveSlots.CleanName(save.Name, slot));
        PendingLoad = save;
        Recognize(save);
        return true;
    }

    /// <summary>Change le nom d'une partie sauvegardée, sans toucher au reste.</summary>
    public void Rename(int slot, string name)
    {
        if (Read(PathOf(slot)) is { } save)
        {
            Store(PathOf(slot), SaveCodec.ToJson(save with { Name = SaveSlots.CleanName(name, slot) }));
        }
    }

    /// <summary>Efface une partie, copie de secours comprise.</summary>
    public void Delete(int slot)
    {
        Settle();
        foreach (string suffix in new[] { string.Empty, ".bak", ".tmp" })
        {
            RemoveFile(PathOf(slot) + suffix);
        }

        Log.Info(LogCategory, $"Emplacement {slot + 1} effacé.");
    }

    private void Activate(int slot, string name)
    {
        EndReview();
        _slot = slot;
        _name = name;
        IsActive = true;
        _home = null;
        _lastWriteAt = Time.GetTicksMsec();
        if (_testFile is null)
        {
            DirAccess.MakeDirRecursiveAbsolute(Folder);
            using FileAccess? mark = FileAccess.Open(RunningMark, FileAccess.ModeFlags.Write);
            mark?.StoreString(name);
        }
    }

    private static string NewHeroId() => Guid.NewGuid().ToString("N");

    /// <summary>Une partie d'avant n'a pas d'identité : elle garde celle qu'on vient de lui tirer.</summary>
    private void Recognize(SaveGame? save) => HeroId = save?.Hero.Id is { Length: > 0 } known ? known : NewHeroId();

    // ───────────────────────────── Lecture et écriture ─────────────────────────────

    /// <summary>
    /// Sauvegarde reprise par le monde : on la consomme, pour qu'un retour au menu suivi d'un
    /// nouveau chargement relise le fichier (plus récent) et pas cette copie.
    /// </summary>
    public SaveGame? TakePendingLoad()
    {
        SaveGame? save = PendingLoad;
        PendingLoad = null;
        return save;
    }

    /// <summary>Écrit la partie en cours (sans effet s'il n'y en a pas).</summary>
    /// <returns>Vrai si la partie a bien été écrite.</returns>
    public bool SaveNow()
    {
        Settle();
        return Snapshot() is { } json && Store(PathOf(_slot), json);
    }

    /// <summary>Pareil sans arrêter l'image : la partie est photographiée tout de suite, et écrite à côté, chacune son tour.</summary>
    /// <returns>Vrai s'il y a une partie à écrire ; un échec d'écriture est noté au journal.</returns>
    public bool SaveSoon()
    {
        if (Snapshot() is not { } json)
        {
            return false;
        }

        string path = PathOf(_slot);
        _writing = _writing.ContinueWith(_ => Store(path, json), TaskScheduler.Default);
        return true;
    }

    /// <summary>La partie en cours, en texte : après cela, plus rien ne dépend de ce que fait le jeu.</summary>
    private string? Snapshot()
    {
        if (!IsActive || Capture is null)
        {
            return null;
        }

        _lastWriteAt = Time.GetTicksMsec();
        SaveGame save = Capture();
        save = _home is { } home ? WorldVisit.Return(home, save) : save;
        return SaveCodec.ToJson(save with { Hero = save.Hero with { Id = HeroId }, Name = _name, SavedAtUtc = DateTime.UtcNow });
    }

    /// <summary>Attend la fin de l'écriture en cours.</summary>
    private void Settle() => Task.WhenAny(_writing).Wait();

    private void OnFatalError(object sender, UnhandledExceptionEventArgs error)
    {
        Log.Error(LogCategory, $"Erreur fatale, sauvegarde de secours : {error.ExceptionObject}");
        SaveNow();
    }

    private static bool Store(string path, string json)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string temporary = path + ".tmp";
        using (FileAccess? file = FileAccess.Open(temporary, FileAccess.ModeFlags.Write))
        {
            if (file is null)
            {
                Log.Error(LogCategory, $"Écriture impossible ({FileAccess.GetOpenError()}) : {temporary}");
                return false;
            }

            file.StoreString(json);
            file.Flush();
        }

        // Disque plein, coupure : on ne remplace la bonne sauvegarde que par une copie relue en entier.
        if (Parse(temporary) is null)
        {
            Log.Error(LogCategory, $"Sauvegarde incomplète, l'ancienne est gardée : {temporary}");
            return false;
        }

        // Une sauvegarde abîmée ne doit pas prendre la place de la copie de secours.
        if (FileAccess.FileExists(path) && Parse(path) is not null)
        {
            DirAccess.RenameAbsolute(path, path + ".bak");
        }

        Error error = DirAccess.RenameAbsolute(temporary, path);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Échec de la sauvegarde ({error}) : {path}");
            return false;
        }

        Log.Info(LogCategory, "Partie sauvegardée.");
        return true;
    }

    /// <summary>Lit une partie ; si elle est abîmée ou manquante, sa copie de secours.</summary>
    private SaveGame? Read(string path)
    {
        Settle();
        if (Parse(path) is { } save)
        {
            return save;
        }

        bool damaged = FileAccess.FileExists(path);
        SaveGame? backup = Parse(path + ".bak");
        if (damaged || backup is not null)
        {
            Log.Warning(LogCategory, $"Sauvegarde illisible : {path} ({(backup is null ? "aucune copie de secours" : "copie de secours utilisée")}).");
        }

        return backup;
    }

    private static SaveGame? Parse(string path)
    {
        using FileAccess? file = FileAccess.FileExists(path) ? FileAccess.Open(path, FileAccess.ModeFlags.Read) : null;
        return file is null ? null : SaveCodec.FromJson(file.GetAsText());
    }

    private string PathOf(int slot) => $"{Folder}/{(_testFile is null ? SlotFiles[slot] : slot == 0 ? _testFile : $"{_testFile}_{slot + 1}")}.json";

    private static void RemoveFile(string path, bool onlyIf = true)
    {
        if (onlyIf && FileAccess.FileExists(path))
        {
            DirAccess.RemoveAbsolute(path);
        }
    }
}
