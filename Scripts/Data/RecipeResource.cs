using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une recette de métier, éditable dans <c>Data/Recipes/*.tres</c>. Son résultat est un objet ou une arme.</summary>
[GlobalClass]
public partial class RecipeResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public Profession Profession { get; set; }

    [Export(PropertyHint.Range, "1,6")]
    public int MinLevel { get; set; } = 1;

    /// <summary>Objets consommés : identifiant → quantité.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, int> Ingredients { get; set; } = new();

    /// <summary>Objet ou arme produit.</summary>
    [Export]
    public string ResultId { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1,20")]
    public int Count { get; set; } = 1;

    [Export(PropertyHint.Range, "0,100")]
    public int Xp { get; set; } = 5;

    [Export]
    public CraftStation Station { get; set; }

    [Export]
    public bool IsWeapon { get; set; }

    /// <summary>Travail au feu : réservé à l'élève du maître (voir <see cref="CatalogResource.Trials"/>).</summary>
    [Export]
    public bool NeedsMaster { get; set; }

    /// <summary>Recette secrète : il faut la mériter, la trouver ou l'apprendre d'un maître.</summary>
    [ExportGroup("Secret")]
    [Export]
    public bool Secret { get; set; }

    /// <summary>Niveau de métier où on la découvre seul (0 : jamais).</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int MeritLevel { get; set; }

    /// <summary>Niveau demandé par le maître de l'atelier (0 : aucun maître ne l'enseigne).</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int ApprenticeLevel { get; set; }

    [Export(PropertyHint.Range, "0,1000000")]
    public int ApprenticePrice { get; set; }

    /// <summary>Pièce que l'on martèle (vide : pas de geste). Voir <c>HandsStage</c>.</summary>
    [ExportGroup("Geste")]
    [Export]
    public PackedScene? Piece { get; set; }

    /// <summary>Pli de départ, redressé coup après coup (0 : droite).</summary>
    [Export(PropertyHint.Range, "0,1.5")]
    public float Bend { get; set; }

    /// <summary>Décalage de la pièce sur l'enclume, vers la droite.</summary>
    [Export]
    public float PieceOffset { get; set; }

    /// <summary>Où la main (ou la pince) tient la pièce, le long d'elle.</summary>
    [Export]
    public float GripAt { get; set; } = -0.2f;

    public Recipe ToRecipe() => new(Id, Profession, MinLevel, Ingredients.ToDictionary(kv => kv.Key, kv => kv.Value), ResultId, Count, Xp, Station, Secret, MeritLevel, IsWeapon, NeedsMaster);

    /// <summary>Elle se martèle ou se pile à la main (voir <c>HandsStage</c>).</summary>
    public bool HasHandGame => Profession == Profession.Alchemist || Piece is not null;
}
