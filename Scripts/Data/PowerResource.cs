using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Ce qu'on lit d'un pouvoir (§6.2 bis). Fabriqué par <c>Tools/generer_competences.py</c>.</summary>
[GlobalClass]
public partial class PowerResource : Resource
{
    [Export]
    public HeroPower Power { get; set; }

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Ce que ça change, en une phrase.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Un mot du monde.</summary>
    [Export]
    public string Word { get; set; } = string.Empty;

    [Export]
    public Texture2D? Icon { get; set; }

    [Export]
    public Color Ink { get; set; } = Colors.White;
}
