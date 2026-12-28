using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une ressource à récolter dans le monde, éditable dans <c>Data/Gathering/*.tres</c>.</summary>
[GlobalClass]
public partial class GatherNodeResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Invite (« ramasser du bois »).</summary>
    [Export]
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Invite tant que le héros ne sait pas la reconnaître (« cueillir une plante inconnue »).</summary>
    [Export]
    public string UnknownPrompt { get; set; } = string.Empty;

    [Export]
    public Profession Profession { get; set; }

    [Export(PropertyHint.Range, "1,6")]
    public int MinLevel { get; set; } = 1;

    [Export]
    public string ItemId { get; set; } = string.Empty;

    /// <summary>Ce qu'on récolte sans la reconnaître (vide : récolte impossible).</summary>
    [Export]
    public string UnknownItemId { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1,10")]
    public int Min { get; set; } = 1;

    [Export(PropertyHint.Range, "1,10")]
    public int Max { get; set; } = 2;

    [Export(PropertyHint.Range, "0,50")]
    public int Xp { get; set; } = 3;

    /// <summary>Décor voisin exigé (aucun : pousse partout).</summary>
    [Export]
    public HexFeature Feature { get; set; }

    /// <summary>Une dalle sur combien.</summary>
    [Export(PropertyHint.Range, "1,100")]
    public int Rarity { get; set; } = 8;

    /// <summary>Temps de jeu (s) avant de repousser.</summary>
    [Export(PropertyHint.Range, "30,7200")]
    public float RegrowSeconds { get; set; } = 600f;

    [ExportGroup("Affichage")]
    [Export]
    public PackedScene? Model { get; set; }

    [Export]
    public float Scale { get; set; } = 1f;

    /// <summary>Outil pris en main le temps de récolter (aucun : à la main, un genou au sol).</summary>
    [Export]
    public PackedScene? Tool { get; set; }

    /// <summary>Geste du héros : « Gather » (un genou au sol), « Work_Pluck » (debout), « Work_Chop » (hache), « Work_Mine » (pioche).</summary>
    [Export]
    public string Gesture { get; set; } = "Gather";

    /// <summary>Couleur des éclats sous l'outil.</summary>
    [Export]
    public Color ChipColor { get; set; } = new(0.55f, 0.42f, 0.28f);

    [Export]
    public Sfx Sound { get; set; } = Sfx.Pluck;

    public GatherNode ToNode() => new(Id, Profession, MinLevel, ItemId, UnknownItemId, Min, Max, Xp, Feature, Rarity);
}
