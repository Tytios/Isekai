using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une étape d'un service : ce qu'on demande, et ce qu'on répond une fois fait.</summary>
[GlobalClass]
public partial class FavourStepResource : Resource
{
    [Export(PropertyHint.MultilineText)]
    public string Ask { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Thanks { get; set; } = string.Empty;

    [Export]
    public Godot.Collections.Dictionary<string, int> Materials { get; set; } = new();

    [Export]
    public MonsterResource? Prey { get; set; }

    [Export]
    public int Kills { get; set; }

    [Export]
    public Godot.Collections.Dictionary<string, int> Gifts { get; set; } = new();

    [Export]
    public int RewardXp { get; set; }

    public FavourStep ToStep() => new(Materials.ToDictionary(m => m.Key, m => m.Value), Prey?.Id ?? string.Empty, Kills);
}
