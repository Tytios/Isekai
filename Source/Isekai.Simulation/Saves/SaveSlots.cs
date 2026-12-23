using System;
using System.Linq;

namespace Isekai.Simulation.Saves;

/// <summary>Règles des emplacements de sauvegarde : combien, et comment ils se nomment.</summary>
public static class SaveSlots
{
    /// <summary>Nombre d'emplacements proposés au menu.</summary>
    public const int Count = 3;

    /// <summary>Longueur maximale d'un nom de partie.</summary>
    public const int MaxNameLength = 24;

    /// <summary>Nom d'une partie que le joueur n'a pas nommée.</summary>
    /// <param name="slot">Emplacement, à partir de 0.</param>
    public static string DefaultName(int slot) => $"Aventure {slot + 1}";

    /// <summary>
    /// Nom retenu pour ce que le joueur a tapé : sans caractères de contrôle ni espaces en trop,
    /// raccourci si besoin ; vide, il redevient le nom par défaut.
    /// </summary>
    public static string CleanName(string? typed, int slot)
    {
        string name = string.Join(' ', new string((typed ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        name = name.Length > MaxNameLength ? name[..MaxNameLength].TrimEnd() : name;
        return name.Length > 0 ? name : DefaultName(slot);
    }
}

/// <summary>Ce que le menu affiche d'une partie sauvegardée.</summary>
/// <param name="Slot">Emplacement, à partir de 0.</param>
/// <param name="Name">Nom de la partie.</param>
/// <param name="Level">Niveau du héros.</param>
/// <param name="PlayTime">Temps de jeu.</param>
/// <param name="SavedAtUtc">Dernier enregistrement.</param>
public sealed record SaveSummary(int Slot, string Name, int Level, TimeSpan PlayTime, DateTime SavedAtUtc)
{
    public static SaveSummary Of(SaveGame save, int slot)
        => new(slot, SaveSlots.CleanName(save.Name, slot), save.Hero.Level, TimeSpan.FromSeconds(Math.Max(0, save.World.PlaySeconds)), save.SavedAtUtc);

    /// <summary>« 3 h 05 » ou « 12 min ».</summary>
    public string PlayTimeText => PlayTime.TotalHours >= 1 ? $"{(int)PlayTime.TotalHours} h {PlayTime.Minutes:00}" : $"{PlayTime.Minutes} min";
}
