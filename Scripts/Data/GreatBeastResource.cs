using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Une grande bête rare (§9.4) : sa piste, son combat, et ce que nul autre ne donne.</summary>
[GlobalClass]
public partial class GreatBeastResource : Resource
{
    /// <summary>L'espèce. Sa région dit autour de quel village elle rôde.</summary>
    [Export]
    public MonsterResource? Beast { get; set; }

    /// <summary>Ce qu'elle laisse derrière elle.</summary>
    [ExportGroup("Piste")]
    [Export]
    public PackedScene? Trace { get; set; }

    [Export]
    public string Prompt { get; set; } = string.Empty;

    [Export]
    public string Title { get; set; } = string.Empty;

    /// <summary>Ce qu'on lit dans chaque trace. {lieu} : la direction de la suite.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] Signs { get; set; } = System.Array.Empty<string>();

    /// <summary>Ce qu'on en raconte à la taverne. {lieu} : la direction.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Hearsay { get; set; } = string.Empty;

    /// <summary>Ce qui reste, une fois le combat fini.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Story { get; set; } = string.Empty;

    [ExportGroup("Grand coup")]
    [Export]
    public string BlowName { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "0,99")]
    public int BlowDamage { get; set; } = 10;

    [Export]
    public GroundKind BlowGround { get; set; } = GroundKind.Rubble;

    [Export]
    public BlowShape BlowShape { get; set; }

    [Export(PropertyHint.Range, "0,3")]
    public int BlowReach { get; set; } = 1;

    [Export]
    public BlowShape AngryShape { get; set; }

    [Export(PropertyHint.Range, "0,3")]
    public int AngryReach { get; set; } = 1;

    [Export(PropertyHint.Range, "0,20")]
    public int Rage { get; set; } = 1;

    [Export]
    public string AngryCry { get; set; } = string.Empty;

    /// <summary>En colère, elle fait pleuvoir.</summary>
    [Export]
    public bool CallsRain { get; set; }

    /// <summary>En colère, elle appelle ceux-là.</summary>
    [Export]
    public MonsterResource? Kin { get; set; }

    [Export(PropertyHint.Range, "0,4")]
    public int KinCount { get; set; }

    /// <summary>Son geste, que nul autre n'enseigne.</summary>
    [ExportGroup("Trésors")]
    [Export]
    public CardResource? MasterCard { get; set; }

    [Export]
    public ItemResource? RarePiece { get; set; }

    public MasterPlan PlanFor(int who) => new(who, BlowName, BlowDamage, BlowGround, BlowShape, BlowReach, AngryShape, AngryReach, Rage, AngryCry, Kin is not null && KinCount > 0, CallsRain);
}
