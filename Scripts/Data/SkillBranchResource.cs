using Godot;

namespace Isekai.Data;

/// <summary>Une branche de l'arbre de compétences.</summary>
[GlobalClass]
public partial class SkillBranchResource : Resource
{
    [Export]
    public string Name { get; set; } = string.Empty;

    [Export]
    public string Motto { get; set; } = string.Empty;

    [Export]
    public Color Ink { get; set; } = Colors.White;

    /// <summary>De quel côté du cœur elle pousse (−1 ou 1 sur chaque axe).</summary>
    [Export]
    public Vector2 Way { get; set; }
}
