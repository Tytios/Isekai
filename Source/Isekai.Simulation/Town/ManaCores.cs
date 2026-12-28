using System;

namespace Isekai.Simulation.Town;

/// <summary>Un noyau parti pour la capitale, dans une ancienne partie (aujourd'hui, on y va soi-même).</summary>
/// <param name="Species">Bête dont il vient.</param>
/// <param name="Level">Niveau de cette bête.</param>
/// <param name="SentAt">Temps de jeu du départ.</param>
/// <param name="CardId">Carte à graver avec ce noyau (<c>null</c> : il est vendu).</param>
public sealed record CoreShipment(string Species, int Level, double SentAt, string? CardId = null);

/// <summary>
/// Les noyaux de monstres (demande de l'auteur du 25/12/2026). Toute bête de mana vit autour d'un noyau. Le sortir sans le
/// briser demande un savoir que seul possède le maître dépeceur de la capitale : ni le héros, ni un boucher, ni les
/// dépeceurs des villages n'y touchent. On lui porte donc le bloc entier. Le noyau pur qu'il rend est la matière des gravures.
/// </summary>
/// <remarks>
/// Les éclats et les cristaux ramassés après un combat ne sont que ce qui s'en détache. Les petites bêtes ont un noyau
/// trop petit pour valoir le voyage : seuls les chefs, les alphas et les très grandes bêtes en laissent un.
/// </remarks>
public static class ManaCores
{
    /// <summary>Ce que garde le maître, sur le prix d'un noyau.</summary>
    public const double Fee = 0.25;

    /// <summary>Un bloc de chair et d'os autour du noyau, en kilos.</summary>
    public const double BlockKilos = 4;

    private const string Prefix = "core_";

    private const string PurePrefix = "pure_";

    public static string BlockOf(string species) => Prefix + species;

    /// <summary>Espèce d'un bloc (<c>null</c> : cet objet n'en est pas un).</summary>
    public static string? SpeciesOf(string itemId) => itemId.StartsWith(Prefix, StringComparison.Ordinal) ? itemId[Prefix.Length..] : null;

    /// <summary>Le noyau extrait, entier : la matière des gravures.</summary>
    public static string PureOf(string species) => PurePrefix + species;

    /// <summary>Espèce d'un noyau pur (<c>null</c> : cet objet n'en est pas un).</summary>
    public static string? PureSpeciesOf(string itemId) => itemId.StartsWith(PurePrefix, StringComparison.Ordinal) ? itemId[PurePrefix.Length..] : null;

    /// <summary>
    /// Chance (sur 100) qu'un monstre tué laisse son noyau. Rare, et pas à chaque chef : un noyau se mérite
    /// (demande de l'auteur du 25/12/2026). Le plus gros monstre et le chef d'un repaire sont les plus sûrs.
    /// </summary>
    public static int DropPercent(bool isBoss, bool greatCore, int levelBonus) =>
        isBoss ? 45 : greatCore ? 30 : levelBonus > 1 ? 12 : 0;

    /// <summary>Prix d'un noyau intact, en cuivre : il grandit plus vite que la bête.</summary>
    public static int Worth(int level) => (int)Math.Round(8 * Math.Pow(Math.Max(1, level), 1.5));

    /// <summary>Ce que touche le héros.</summary>
    public static int Payment(int level) => Math.Max(1, (int)Math.Floor(Worth(level) * (1 - Fee)));

    /// <summary>
    /// Ce que coûte une extraction : la part que le maître aurait gardée sur la vente. Le garder ou le vendre plus tard
    /// revient donc au même, et graver, c'est renoncer à son prix.
    /// </summary>
    public static int ExtractionFee(int level) => Math.Max(1, Worth(level) - Payment(level));
}
