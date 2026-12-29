using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Où en est une ruine.</summary>
public enum RuinState
{
    /// <summary>Personne n'y est entré.</summary>
    Quiet,

    /// <summary>Le héros y a réveillé quelque chose, qui garde le butin.</summary>
    Awake,
    Searched,
}

/// <summary>Le visiteur, au moment d'entrer.</summary>
/// <param name="Level">Niveau du héros.</param>
/// <param name="KnowsPlace">On lui a parlé de ces ruines à la taverne.</param>
/// <param name="HasCompany">Un groupe l'accompagne.</param>
/// <param name="IsWorn">Très fatigué, ou pire.</param>
/// <param name="IsNight">Il fait nuit.</param>
public sealed record RuinVisitor(int Level, bool KnowsPlace, bool HasCompany, bool IsWorn, bool IsNight);

/// <summary>
/// Visiter une ruine (demande de l'auteur du 24/12/2026) : on choisit d'entrer, on lance deux dés. Réussi :
/// le butin, sans un bruit. Raté : l'alpha du coin se réveille, et il faut le battre pour se servir.
/// </summary>
/// <remarks>
/// Un lancer nu serait une loterie : le score et les chances sont donc montrés avant d'entrer, et ce que le
/// joueur a préparé (se renseigner, venir de jour, reposé, accompagné) les améliore. Un échec ne ferme rien :
/// le butin attend derrière l'alpha.
/// </remarks>
public static class RuinVisit
{
    /// <summary>Une ruine tous les tant de pas est plus dangereuse d'un cran.</summary>
    private const int StepsPerDanger = 7;

    public const int MaxDanger = 2;

    /// <summary>Danger des lieux, de 0 à 2 : plus on s'éloigne du départ, plus c'est risqué.</summary>
    public static int DangerOf(HexCoord cell) => Math.Clamp(cell.DistanceTo(HexCoord.Zero) / StepsPerDanger, 0, MaxDanger);

    public static DiceCheck Weigh(Difficulty difficulty, int danger, RuinVisitor visitor)
    {
        var bonuses = new List<DiceBonus>
        {
            new("ton expérience", visitor.Level >= 8 ? 2 : visitor.Level >= 4 ? 1 : 0),
            new("on t'a parlé des lieux", visitor.KnowsPlace ? 1 : 0),
            new("tu as de la compagnie", visitor.HasCompany ? 1 : 0),
            new("tu tombes de fatigue", visitor.IsWorn ? -1 : 0),
            new("on n'y voit rien, la nuit", visitor.IsNight ? -1 : 0),
        };
        return new DiceCheck(difficulty.CheckTarget() + danger, bonuses);
    }

    /// <summary>
    /// L'espèce de l'alpha : celle d'un repaire voisin, parmi ce que le héros a une chance de battre.
    /// </summary>
    /// <param name="ruin">La ruine.</param>
    /// <param name="lairs">Repaires connus : case, espèce, niveau de base.</param>
    /// <param name="maxLevel">Niveau du héros : une espèce née plus forte que lui ne lui laisserait aucune chance.</param>
    public static string? AlphaSpecies(HexCoord ruin, IEnumerable<(HexCoord Cell, string Species, int Level)> lairs, int maxLevel)
        => lairs
            .Where(l => l.Level <= maxLevel)
            .OrderBy(l => l.Cell.DistanceTo(ruin))
            .ThenByDescending(l => l.Level)
            .ThenBy(l => l.Species, StringComparer.Ordinal)
            .Select(l => l.Species)
            .FirstOrDefault();

    public static int AlphaLevel(Difficulty difficulty, int heroLevel, int danger) => Math.Max(2, heroLevel + difficulty.AlphaLead() + (danger > 1 ? 1 : 0));

    /// <summary>
    /// PV de l'alpha, comparés à ceux de son espèce au même niveau. Une espèce à peine plus faible que le héros est déjà
    /// un combat difficile : son alpha n'a pas besoin d'être aussi coriace que celui d'une petite bête.
    /// </summary>
    /// <param name="ahead">Niveaux de l'alpha au-dessus de son espèce.</param>
    /// <param name="company">Quelqu'un dort à ses pieds.</param>
    public static float AlphaToughness(int ahead, bool company) => Math.Clamp(1f + (0.08f * ahead), 1.1f, 1.5f) * (company ? 0.8f : 1f);

    /// <summary>Combien des siens se battent avec l'alpha. Une grosse bête garde sa ruine seule ; une petite, non.</summary>
    public static int Underlings(Difficulty difficulty, int alphaLevel, int speciesLevel)
        => alphaLevel - speciesLevel >= FirstCompany(difficulty) && speciesLevel * 2 <= alphaLevel ? 1 : 0;

    /// <summary>
    /// PV de celui qui accompagne l'alpha. Un adversaire de plus frappe d'emblée comme un grand : il arrive donc chétif, et
    /// s'étoffe niveau après niveau, sinon un seul niveau gagné rendait l'alpha imbattable (mesuré par « --balance=alpha »).
    /// </summary>
    public static float UnderlingToughness(Difficulty difficulty, int ahead) => Math.Clamp(0.4f + (0.15f * (ahead - FirstCompany(difficulty))), 0.4f, 1f);

    private static int FirstCompany(Difficulty difficulty) => difficulty == Difficulty.Harsh ? 3 : 4;
}
