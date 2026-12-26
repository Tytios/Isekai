using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Une compétence de l'arbre (§6.2). Les données sont fabriquées par <c>Tools/generer_competences.py</c>.</summary>
[GlobalClass]
public partial class SkillNodeResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export]
    public int Branch { get; set; }

    [Export(PropertyHint.Range, "1,5")]
    public int Cost { get; set; } = 1;

    /// <summary>Il en faut au moins une ; vide : au pied de la branche.</summary>
    [Export]
    public string[] Requires { get; set; } = System.Array.Empty<string>();

    [Export]
    public SkillEffect Effect { get; set; }

    [Export]
    public int Amount { get; set; } = 1;

    /// <summary>Ce que ça fait, chiffres compris.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Une phrase du monde.</summary>
    [Export]
    public string Word { get; set; } = string.Empty;

    [Export]
    public Texture2D? Icon { get; set; }

    /// <summary>Place sur l'arbre, depuis son cœur, en pixels d'interface.</summary>
    [Export]
    public Vector2 Spot { get; set; }

    /// <summary>Le sommet de la branche, dessiné plus grand.</summary>
    [Export]
    public bool IsCrown { get; set; }

    public SkillNode ToNode() => new(Id, Branch, Cost, Requires, Effect, Amount);
}
