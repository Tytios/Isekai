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

    /// <summary>L'affaire à élucider (enquête).</summary>
    [Export]
    public TaleResource? Tale { get; set; }

    [Export(PropertyHint.Range, "1,50")]
    public int Count { get; set; } = 1;

    [Export]
    public AdventurerRank MinRank { get; set; } = AdventurerRank.F;

    /// <summary>Couronnes versées en rendant la quête.</summary>
    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int RewardGold { get; set; } = 10;

    /// <summary>XP de personnage gagnée en rendant la quête.</summary>
    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int RewardXp { get; set; } = 10;

    [Export(PropertyHint.Range, "0,1000")]
    public int RankPoints { get; set; } = 10;

    /// <summary>Temps de jeu (s) avant que la quête revienne au tableau une fois rendue.</summary>
    [Export(PropertyHint.Range, "0,36000")]
    public float RenewSeconds { get; set; } = 180f;

    /// <summary>Contrat unique : une fois rendu, il ne revient jamais, et personne d'autre ne le prend.</summary>
    [Export]
    public bool Once { get; set; }

    /// <summary>Combien il y en a vraiment, quand l'annonce ment ou compte mal (0 : elle dit vrai).</summary>
    [ExportGroup("Mensonge")]
    [Export(PropertyHint.Range, "0,50")]
    public int TrueCount { get; set; }

    /// <summary>Ce que le héros découvre une fois le compte annoncé atteint.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Reveal { get; set; } = string.Empty;

    /// <summary>Conseil de la réceptionniste quand on le lui demande.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Advice { get; set; } = string.Empty;

    /// <summary>Ce que l'auteur répond quand on lui rend sa quête.</summary>
    [ExportGroup("Réponse")]
    [Export(PropertyHint.MultilineText)]
    public string Thanks { get; set; } = string.Empty;

    /// <summary>Quelqu'un d'autre en veut : son offre, faite au comptoir quand le travail est fini (vide : personne).</summary>
    [ExportGroup("Autre preneur")]
    [Export]
    public string Bidder { get; set; } = string.Empty;

    /// <summary>Ce qu'il propose, en une phrase.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Bid { get; set; } = string.Empty;

    /// <summary>Ce qu'il en fait, et ce que l'auteur de l'annonce en dit.</summary>
    [Export(PropertyHint.MultilineText)]
    public string BidThanks { get; set; } = string.Empty;

    /// <summary>Sa part, comparée à la prime.</summary>
    [Export(PropertyHint.Range, "0,4,0.1")]
    public float BidShare { get; set; } = 1.6f;

    /// <summary>Ce que le village en pense (négatif : du mal).</summary>
    [Export(PropertyHint.Range, "-6,6")]
    public int BidStanding { get; set; } = -2;

    /// <summary>Identifiant de la cible : espèce de monstre ou objet.</summary>
    public string TargetId => Kind switch
    {
        QuestKind.Hunt => Monster?.Id ?? string.Empty,
        QuestKind.Inquiry => Tale?.Id ?? string.Empty,
        _ => Item?.Id ?? string.Empty,
    };

    public QuestDefinition ToDefinition() => new(Id, Title, Description, Kind, TargetId, Count, MinRank, RewardGold, RewardXp, RankPoints, RenewSeconds) { Once = Once, TrueCount = TrueCount, Reveal = Reveal };
}
