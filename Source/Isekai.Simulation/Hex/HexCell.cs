namespace Isekai.Simulation.Hex;

/// <summary>Sol d'une case.</summary>
public enum HexTerrain
{
    Grass,
    Water,

    /// <summary>Terre battue ou dallage : on y marche, rien n'y brûle. Seulement sur les cartes de combat.</summary>
    Path,
}

/// <summary>Élément posé sur une case, qui peut gêner le passage ou la vue.</summary>
public enum HexFeature
{
    None,

    /// <summary>Arbres : bloquent le passage et la ligne de vue.</summary>
    Trees,

    /// <summary>Rocher : bloque le passage, pas la vue.</summary>
    Rock,

    /// <summary>Colline boisée : bloque le passage et la vue.</summary>
    Hill,

    /// <summary>Souche : bloque le passage, pas la vue. Seulement sur les cartes de combat.</summary>
    Stump,

    /// <summary>Pan de mur : bloque le passage et la vue. Seulement sur les cartes de combat.</summary>
    Wall,

    /// <summary>Caisse : bloque le passage, pas la vue, et brûle. Seulement sur les cartes de combat.</summary>
    Crate,

    /// <summary>Brasero : bloque le passage, pas la vue ; un héros l'allume en passant. Seulement dans les salles sans lumière.</summary>
    Brazier,
}

/// <summary>Contenu d'une case de la carte : son sol et ce qui est posé dessus.</summary>
/// <param name="Terrain">Sol.</param>
/// <param name="Feature">Ce qui est posé dessus.</param>
/// <param name="Height">Niveau de hauteur (0 : plat ; 1, 2 : butte), §7.5.</param>
public readonly record struct HexCell(HexTerrain Terrain, HexFeature Feature = HexFeature.None, int Height = 0)
{
    /// <summary>Un personnage peut-il se tenir sur cette case ?</summary>
    public bool IsWalkable => Terrain != HexTerrain.Water && Feature == HexFeature.None;

    /// <summary>La case arrête-t-elle les attaques à distance (notes de conception §7.5) ?</summary>
    public bool BlocksSight => Feature is HexFeature.Trees or HexFeature.Hill or HexFeature.Wall;
}
