using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Réplique écrite à la main, avec ses conditions (voir <see cref="DialogueLine"/>).</summary>
[GlobalClass]
public partial class DialogueLineResource : Resource
{
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Rang minimal du joueur (0 = F … 6 = S).</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int MinRank { get; set; }

    [Export(PropertyHint.Range, "0,99")]
    public int MaxRank { get; set; } = 99;

    /// <summary>Seulement quand l'habitant est à cet endroit (vide : partout).</summary>
    [Export]
    public string Place { get; set; } = string.Empty;

    /// <summary>Seulement quand le joueur mène cette quête (vide : toujours).</summary>
    [Export]
    public string QuestId { get; set; } = string.Empty;

    /// <summary>0 : toujours ; 1 : la nuit ; 2 : le jour.</summary>
    [Export(PropertyHint.Enum, "Toujours,Nuit,Jour")]
    public int When { get; set; }

    /// <summary>Souvenir : seulement une fois ce chantier fini (vide : toujours).</summary>
    [Export]
    public string AfterWork { get; set; } = string.Empty;

    public DialogueLine ToLine() => new(Text, MinRank, MaxRank, Place, QuestId, When switch { 1 => true, 2 => false, _ => null });
}
