using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Texts;

namespace Isekai.Core;

/// <summary>Langue des textes affichés.</summary>
public enum GameLanguage
{
    French,
    English,
}

/// <summary>
/// La traduction donnée à Godot : chaque étiquette, bouton ou bulle d'aide lui montre son texte français
/// au moment de s'afficher, et change tout seul quand la langue change (voir <see cref="Phrasebook"/>).
/// </summary>
/// <remarks>
/// Les textes viennent de <c>Locale/en.po</c>, le format habituel des traducteurs (Poedit l'ouvre). Les
/// textes dessinés à la main dans un <c>_Draw</c> passent par <see cref="Say"/>.
/// </remarks>
public sealed partial class GameTranslation : Translation
{
    private const string EnglishPath = "res://Locale/en.po";

    private static GameTranslation? _english;

    private readonly Phrasebook _book;

    /// <summary>Constructeur demandé par Godot ; le jeu passe par <see cref="Apply"/>.</summary>
    public GameTranslation()
        : this(new Phrasebook(new Dictionary<string, string>()))
    {
    }

    private GameTranslation(Phrasebook book)
    {
        _book = book;
        Locale = "en";
    }

    /// <summary>Premier lancement : le français pour un ordinateur en français, l'anglais pour les autres.</summary>
    public static GameLanguage Suggested => OS.GetLocaleLanguage() == "fr" ? GameLanguage.French : GameLanguage.English;

    public static void Apply(GameLanguage language)
    {
        // Le français est la langue du code : sans traduction posée, tout s'affiche tel quel.
        if (_english is not null)
        {
            TranslationServer.RemoveTranslation(_english);
        }

        if (language == GameLanguage.English)
        {
            _english ??= new GameTranslation(new Phrasebook(Read(EnglishPath)));
            TranslationServer.AddTranslation(_english);
        }

        TranslationServer.SetLocale(language == GameLanguage.English ? "en" : "fr");
    }

    /// <summary>Pour un texte dessiné directement à l'écran, que Godot ne traduit pas de lui-même.</summary>
    public static string Say(string text) => TranslationServer.Translate(text);

    /// <summary>Oublié à la fermeture : Godot n'aime pas qu'une ressource lui survive.</summary>
    public static void Release()
    {
        if (_english is not null)
        {
            NoteMissing(_english._book);
            TranslationServer.RemoveTranslation(_english);
            _english = null;
        }
    }

    /// <summary>« --missing-texts=fichier » : écrit à la fermeture ce qui s'est affiché sans traduction connue.</summary>
    private static void NoteMissing(Phrasebook book)
    {
        const string prefix = "--missing-texts=";
        if (System.Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith(prefix, System.StringComparison.Ordinal)) is { } argument)
        {
            System.IO.File.WriteAllLines(argument[prefix.Length..], book.Missing.Select(t => t.Replace("\n", "\\n")).Order(System.StringComparer.Ordinal));
        }
    }

    public override StringName _GetMessage(StringName srcMessage, StringName context) => _book.Translate(srcMessage.ToString());

    private static IEnumerable<KeyValuePair<string, string>> Read(string path)
    {
        if (GD.Load<Translation>(path) is not { } file)
        {
            Log.Warning("Langue", $"Traduction introuvable : {path}.");
            yield break;
        }

        foreach (string source in file.GetMessageList())
        {
            yield return new(source, file.GetMessage(source));
        }
    }
}
