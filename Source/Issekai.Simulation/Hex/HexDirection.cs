namespace Issekai.Simulation.Hex;

/// <summary>
/// Les 6 directions d'une grille hexagonale « pointe en haut », dans le sens antihoraire
/// en partant de l'est. L'ordre correspond aux décalages de <see cref="HexCoord.Direction"/>.
/// </summary>
public enum HexDirection
{
    East = 0,
    NorthEast = 1,
    NorthWest = 2,
    West = 3,
    SouthWest = 4,
    SouthEast = 5,
}
