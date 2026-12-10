using Godot;

namespace Isekai.Data;

/// <summary>Un monstre placé dans le monde : son espèce et sa case de départ (son repaire).</summary>
[GlobalClass]
public partial class MonsterSpawnResource : Resource
{
    [Export]
    public MonsterResource? Monster { get; set; }

    /// <summary>Case de départ, en coordonnées axiales (X = Q, Y = R).</summary>
    [Export]
    public Vector2I Cell { get; set; }
}
