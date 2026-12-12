using Godot;

namespace Isekai.Data;

/// <summary>Une ligne de butin d'un monstre : l'objet, sa chance et la quantité tirée.</summary>
[GlobalClass]
public partial class LootEntryResource : Resource
{
    [Export]
    public ItemResource? Item { get; set; }

    /// <summary>Chance que l'objet tombe quand le monstre est tué (0,5 = 50 %).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float Chance { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "1,20")]
    public int Min { get; set; } = 1;

    [Export(PropertyHint.Range, "1,20")]
    public int Max { get; set; } = 1;
}
