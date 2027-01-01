using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Ce qu'un choix change pour de bon chez les gens.</summary>
public enum StoryPerk
{
    None,

    /// <summary>La maison s'est réchauffée : la soupe d'Ysane rend tous les PV.</summary>
    WarmHome,

    /// <summary>Reçu dans un ordre : la bibliothèque du roi s'ouvre.</summary>
    OrderMember,
}

/// <summary>Une décision dans une histoire : sa réponse, son prix, ce qu'elle laisse, et où elle mène.</summary>
[GlobalClass]
public partial class StoryChoiceResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Label { get; set; } = string.Empty;

    /// <summary>Ce qu'on sait avant de choisir.</summary>
    [Export]
    public string Hint { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Reply { get; set; } = string.Empty;

    /// <summary>Ce que le héros note dans son carnet.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Note { get; set; } = string.Empty;

    /// <summary>Étape suivante (vide : fin de l'histoire).</summary>
    [Export]
    public string Next { get; set; } = string.Empty;

    /// <summary>Ne se propose qu'après l'un de ces choix.</summary>
    [Export]
    public string[] After { get; set; } = System.Array.Empty<string>();

    /// <summary>Ne se propose qu'auprès de cet habitant, quand une étape en réunit plusieurs (vide : partout).</summary>
    [ExportGroup("Ordres")]
    [Export]
    public string With { get; set; } = string.Empty;

    /// <summary>Ce que dit cet habitant-là, à la place du texte de l'étape.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Pitch { get; set; } = string.Empty;

    /// <summary>Le choix inscrit le héros dans cette branche : il faut déjà savoir s'y battre.</summary>
    [Export]
    public BranchResource? Branch { get; set; }

    [ExportGroup("Prix et gains")]
    [Export]
    public ItemResource? Gives { get; set; }

    [Export(PropertyHint.Range, "1,20")]
    public int GivesCount { get; set; } = 1;

    [Export]
    public ItemResource? Gets { get; set; }

    [Export(PropertyHint.Range, "1,20")]
    public int GetsCount { get; set; } = 1;

    [Export]
    public WeaponResource? GetsWeapon { get; set; }

    /// <summary>Cuivre gagné (négatif : payé).</summary>
    [Export]
    public int Copper { get; set; }

    [Export(PropertyHint.Range, "0,5000")]
    public int Xp { get; set; }

    /// <summary>Endurance dépensée.</summary>
    [Export(PropertyHint.Range, "0,50")]
    public int Effort { get; set; }

    /// <summary>Le village de l'histoire voit le héros autrement (en bien ou en mal) : ses prix suivent.</summary>
    [Export(PropertyHint.Range, "-6,6")]
    public int Standing { get; set; }

    [Export]
    public StoryPerk Perk { get; set; }

    public StoryChoicePlan ToPlan() => new(Id, Next, After.ToList()) { Costs = Gives is not null || Copper < 0 || Effort > 0 };
}
