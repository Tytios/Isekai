using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>
/// Un aventurier non joueur (chevalier, barbare, rôdeur…) : caractéristiques, cartes et apparence.
/// Il ne se joue pas : ses combats sont calculés par l'IA (voir <c>WorldLife</c>).
/// </summary>
[GlobalClass]
public partial class AdventurerResource : Resource
{
    [ExportGroup("Identité")]
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "1,100")]
    public int Level { get; set; } = 3;

    [Export(PropertyHint.Range, "1,999")]
    public int MaxHp { get; set; } = 40;

    [Export(PropertyHint.Range, "1,30")]
    public int DecisionPoints { get; set; } = 10;

    [Export]
    public Godot.Collections.Array<CardResource> Deck { get; set; } = new();

    /// <summary>Sous cette part de PV, l'aventurier quitte le combat (0 = jamais).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float FleeHealthRatio { get; set; } = 0.2f;

    /// <summary>Soigneur : s'il est proche quand le héros tombe, il peut choisir de l'aider.</summary>
    [Export]
    public bool IsHealer { get; set; }

    [ExportGroup("Affichage")]
    [Export]
    public UnitVisualResource? Visual { get; set; }

    public AiProfile ToAiProfile() => new() { FleeHealthRatio = FleeHealthRatio };
}
