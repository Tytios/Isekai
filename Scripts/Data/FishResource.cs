using System.Linq;
using Godot;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Une sorte de poisson : l'objet qu'on en tire, et quand il mord.</summary>
[GlobalClass]
public partial class FishResource : Resource
{
    [Export]
    public ItemResource Item { get; set; } = null!;

    /// <summary>Fréquence, parmi ceux qui mordent au même moment.</summary>
    [Export]
    public int Weight { get; set; } = 5;

    /// <summary>Saisons où on le trouve ; aucune : toute l'année.</summary>
    [Export]
    public Godot.Collections.Array<Season> Seasons { get; set; } = new();

    /// <summary>Heures où il mord ; « jusqu'à » plus petit que « de » : la nuit.</summary>
    [Export]
    public float From { get; set; }

    [Export]
    public float To { get; set; } = 24f;

    [Export]
    public bool LikesRain { get; set; }

    /// <summary>0,3 : un gardon ; 1 : un brochet.</summary>
    [Export(PropertyHint.Range, "0.1,1.5,0.05")]
    public float Strength { get; set; } = 0.5f;

    /// <summary>Longueur de la barre à remplir : bons gestes pour une bête de taille moyenne.</summary>
    [Export(PropertyHint.Range, "2,16")]
    public int Length { get; set; } = 4;

    /// <summary>Distance du point de départ, en cases, à partir de laquelle on en trouve.</summary>
    [Export]
    public int Near { get; set; }

    /// <summary>Distance au-delà de laquelle on n'en trouve plus (0 : partout).</summary>
    [Export]
    public int Far { get; set; }

    /// <summary>Elle ne vit que dans quelques coins, toujours les mêmes.</summary>
    [Export]
    public bool IsRare { get; set; }

    /// <summary>Longueur, en centimètres.</summary>
    [Export]
    public int MinSize { get; set; } = 15;

    [Export]
    public int MaxSize { get; set; } = 40;

    /// <summary>Ce qui passe par la tête du héros à la première prise.</summary>
    [Export(PropertyHint.MultilineText)]
    public string FirstWords { get; set; } = string.Empty;

    public FishKind ToKind() => new(Item.Id, Weight, Seasons.ToArray(), From, To, Strength, MinSize, MaxSize, LikesRain, Length, Near, Far, IsRare);
}
