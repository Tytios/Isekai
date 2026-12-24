using Godot;

namespace Isekai.Data;

/// <summary>Les répliques d'une bagarre de taverne, une tirée au sort à chaque fois.</summary>
[GlobalClass]
public partial class BrawlLinesResource : Resource
{
    /// <summary>Celui qui vient de recevoir un coude et sa chope.</summary>
    [Export]
    public string[] Bumped { get; set; } = System.Array.Empty<string>();

    /// <summary>Le maladroit, qui n'a évidemment rien fait.</summary>
    [Export]
    public string[] Clumsy { get; set; } = System.Array.Empty<string>();

    /// <summary>Le tenancier.</summary>
    [Export]
    public string[] Keeper { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] Sorry { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] Round { get; set; } = System.Array.Empty<string>();
}
