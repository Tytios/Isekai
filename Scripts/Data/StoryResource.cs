using Godot;

namespace Isekai.Data;

/// <summary>Une histoire racontée en planches dessinées (<c>Data/Story/*.tres</c>).</summary>
[GlobalClass]
public partial class StoryResource : Resource
{
    [Export]
    public Godot.Collections.Array<StoryPageResource> Pages { get; set; } = new();
}
