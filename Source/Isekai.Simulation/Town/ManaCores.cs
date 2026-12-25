using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Un noyau parti pour la capitale (sauvegardé tel quel).</summary>
/// <param name="Species">Bête dont il vient.</param>
/// <param name="Level">Niveau de cette bête.</param>
/// <param name="SentAt">Temps de jeu du départ.</param>
/// <param name="CardId">Carte à graver avec ce noyau (<c>null</c> : il est vendu).</param>
public sealed record CoreShipment(string Species, int Level, double SentAt, string? CardId = null);

/// <summary>
/// Les noyaux de monstres (demande de l'auteur du 25/12/2026). Toute bête de mana vit autour d'un noyau. Le sortir sans le
/// briser demande un savoir que seuls possèdent les dépeceurs de la guilde de la capitale : ni le héros, ni un boucher,
/// ni la guilde du village n'y touchent. On rapporte donc le bloc entier au comptoir, qui l'expédie.
/// </summary>
/// <remarks>
/// Les éclats et les cristaux ramassés après un combat ne sont que ce qui s'en détache. Les petites bêtes ont un noyau
/// trop petit pour valoir le voyage : seuls les chefs, les alphas et les très grandes bêtes en laissent un.
/// </remarks>
public static class ManaCores
{
    /// <summary>Aller, travail et retour.</summary>
    public const double Days = 3;

    /// <summary>Ce que gardent les dépeceurs de la capitale.</summary>
    public const double Fee = 0.25;

    /// <summary>Un bloc de chair et d'os autour du noyau, en kilos.</summary>
    public const double BlockKilos = 4;

    private const string Prefix = "core_";

    public static string BlockOf(string species) => Prefix + species;

    /// <summary>Espèce d'un bloc (<c>null</c> : cet objet n'en est pas un).</summary>
    public static string? SpeciesOf(string itemId) => itemId.StartsWith(Prefix, StringComparison.Ordinal) ? itemId[Prefix.Length..] : null;

    /// <summary>Prix d'un noyau intact, en cuivre : il grandit plus vite que la bête.</summary>
    /// <summary>
    /// Chance (sur 100) qu'un monstre tué laisse son noyau. Rare, et pas à chaque chef : un noyau se mérite
    /// (demande de l'auteur du 25/12/2026). Le plus gros monstre et le chef d'un repaire sont les plus sûrs.
    /// </summary>
    public static int DropPercent(bool isBoss, bool greatCore, int levelBonus) =>
        isBoss ? 45 : greatCore ? 30 : levelBonus > 1 ? 12 : 0;

    public static int Worth(int level) => (int)Math.Round(8 * Math.Pow(Math.Max(1, level), 1.5));

    /// <summary>Ce que touche le héros.</summary>
    public static int Payment(int level) => Math.Max(1, (int)Math.Floor(Worth(level) * (1 - Fee)));

    /// <summary>
    /// Ce que coûte une gravure. C'est la part que les dépeceurs auraient gardée sur la vente : le noyau, lui, disparaît
    /// dans la carte. Graver, c'est donc renoncer à son prix.
    /// </summary>
    public static int EngravingFee(int level) => Math.Max(1, Worth(level) - Payment(level));

    /// <summary>Les noyaux dont on a des nouvelles.</summary>
    /// <param name="sent">Tout ce qui est parti.</param>
    /// <param name="now">Temps de jeu.</param>
    /// <param name="dayLength">Durée d'un jour, en secondes de jeu.</param>
    public static List<CoreShipment> Back(IEnumerable<CoreShipment> sent, double now, double dayLength)
        => sent.Where(s => s.SentAt + (Days * dayLength) <= now).ToList();

    /// <summary>Jours entiers à attendre encore, au moins un.</summary>
    public static int DaysLeft(CoreShipment shipment, double now, double dayLength)
        => Math.Max(1, (int)Math.Ceiling(Days - ((now - shipment.SentAt) / dayLength)));
}
