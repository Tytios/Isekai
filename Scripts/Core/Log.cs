using Godot;

namespace Issekai.Core;

/// <summary>
/// Journalisation centralisée, avec une catégorie par système (« Scenes », « Steam »…).
/// </summary>
/// <remarks>
/// Passer par cette classe plutôt que par <c>GD.Print</c> directement permet de filtrer,
/// de rediriger vers un fichier ou de couper les logs en build final, en un seul endroit.
/// </remarks>
public static class Log
{
    /// <summary>Affiche les messages de niveau Debug (désactivable en build final).</summary>
    public static bool DebugEnabled { get; set; } = OS.IsDebugBuild();

    public static void Debug(string category, string message)
    {
        if (DebugEnabled)
        {
            GD.Print($"[{category}] {message}");
        }
    }

    public static void Info(string category, string message) => GD.Print($"[{category}] {message}");

    public static void Warning(string category, string message) => GD.PushWarning($"[{category}] {message}");

    public static void Error(string category, string message) => GD.PushError($"[{category}] {message}");
}
