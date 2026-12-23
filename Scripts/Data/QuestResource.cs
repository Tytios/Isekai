using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>
/// Une quête du tableau de la guilde (notes de conception §10), éditable dans <c>Data/Quests/*.tres</c>.
/// Chasse : renseigner <see cref="Monster"/> ; collecte : renseigner <see cref="Item"/>.
/// </summary>
[GlobalClass]
public partial class QuestResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Title { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Qui a écrit l'annonce (signature au bas du papier).</summary>
    [Export]
    public string Author { get; set; } = "La guilde";

    /// <summary>Écriture : 0 greffière, 1 main lente, 2 main pressée.</summary>
    [Export(PropertyHint.Range, "0,2")]
    public int Hand { get; set; }

    [Export]
    public QuestKind Kind { get; set; } = QuestKind.Hunt;

    /// <summary>Espèce à chasser (quête de chasse).</summary>
    [Export]
    public MonsterResource? Monster { get; set; }

    /// <summary>Objet à rapporter (quête de collecte).</summary>
    [Export]
    public ItemResource? Item { get; set; }

    [Export(PropertyHint.Range, "1,50")]
    public int Count { get; set; } = 1;

    [Export]
    public AdventurerRank MinRank { get; set; } = AdventurerRank.F;

    /// <summary>Couronnes versées en rendant la quête.</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int RewardGold { get; set; } = 10;

    /// <summary>XP de personnage gagnée en rendant la quête.</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int RewardXp { get; set; } = 10;

    [Export(PropertyHint.Range, "0,1000")]
    public int RankPoints { get; set; } = 10;

    /// <summary>Temps de jeu (s) avant que la quête revienne au tableau une fois rendue.</summary>
    [Export(PropertyHint.Range, "0,36000")]
    public float RenewSeconds { get; set; } = 180f;

    /// <summary>Identifiant de la cible : espèce de monstre ou objet.</summary>
    public string TargetId => Kind == QuestKind.Hunt ? Monster?.Id ?? string.Empty : Item?.Id ?? string.Empty;

    public QuestDefinition ToDefinition() => new(Id, Title, Description, Kind, TargetId, Count, MinRank, RewardGold, RewardXp, RankPoints, RenewSeconds);
}
