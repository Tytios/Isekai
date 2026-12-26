using Godot;

namespace Isekai.Data;

/// <summary>Ce qui reste d'un choix : une phrase d'un habitant, ou un endroit qui a changé.</summary>
[GlobalClass]
public partial class StoryEchoResource : Resource
{
    /// <summary>Le choix dont c'est la suite. L'histoire doit être finie.</summary>
    [Export]
    public string Choice { get; set; } = string.Empty;

    [Export]
    public string Villager { get; set; } = string.Empty;

    [Export]
    public string[] Lines { get; set; } = System.Array.Empty<string>();

    /// <summary>Ce qu'on trouve désormais sur place.</summary>
    [Export]
    public StorySceneResource? Scene { get; set; }
}
