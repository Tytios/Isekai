using Godot;

namespace Isekai.Data;

/// <summary>Ce qu'on lit pendant un chargement : une phrase tirée au hasard à chaque fois.</summary>
[GlobalClass]
public partial class LoadingLinesResource : Resource
{
    [Export]
    public string[] Tips { get; set; } = System.Array.Empty<string>();

    /// <summary>Un jour d'absence où il ne s'est rien passé qui se raconte.</summary>
    [Export]
    public string[] QuietDays { get; set; } = System.Array.Empty<string>();
}
