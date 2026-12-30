using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Comment le dernier gobelin (ou bandit) debout demande grâce, et ce qui trahit celui qui ment.</summary>
[GlobalClass]
public partial class PleaResource : Resource
{
    /// <summary>« goblins » ou « bandits ».</summary>
    [Export]
    public string Clan { get; set; } = string.Empty;

    [Export]
    public PleaKind Kind { get; set; }

    [Export]
    public bool Lie { get; set; }

    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Ce qu'on découvre après l'avoir laissé partir. « {coins} » : la somme.</summary>
    [Export(PropertyHint.MultilineText)]
    public string After { get; set; } = string.Empty;
}
