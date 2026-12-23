using Godot;

namespace Isekai.Data;

/// <summary>Un sort enseigné par un maître.</summary>
[GlobalClass]
public partial class SpellLessonResource : Resource
{
    [Export]
    public CardResource? Card { get; set; }

    /// <summary>Prix, en cuivre.</summary>
    [Export(PropertyHint.Range, "0,10000000")]
    public int Price { get; set; } = 500;

    /// <summary>Niveau de magie demandé.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int MinLevel { get; set; } = 3;
}
