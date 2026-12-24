using Godot;

namespace Isekai.Data;

/// <summary>Une planche : ses cases, dans l'ordre de lecture.</summary>
[GlobalClass]
public partial class StoryPageResource : Resource
{
    [Export]
    public Godot.Collections.Array<StoryPanelResource> Panels { get; set; } = new();
}
