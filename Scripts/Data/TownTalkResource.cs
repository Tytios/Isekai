using Godot;

namespace Isekai.Data;

/// <summary>Ce qui se dit et se chante dans les villages, à propos du monde et du héros.</summary>
[GlobalClass]
public partial class TownTalkResource : Resource
{
    /// <summary>Rumeur : des ruines encore intactes. {lieu} : la direction.</summary>
    [ExportGroup("Rumeurs")]
    [Export]
    public string[] Ruin { get; set; } = System.Array.Empty<string>();

    /// <summary>Un monstre qui sort du lot. {nom}, {niveau}, {lieu}.</summary>
    [Export]
    public string[] Monster { get; set; } = System.Array.Empty<string>();

    /// <summary>Quelqu'un qui a échappé au héros. {nom}, {marque}, {lieu}.</summary>
    [Export]
    public string[] Fugitive { get; set; } = System.Array.Empty<string>();

    /// <summary>Quelqu'un qui l'a mis à terre. {nom}, {marque}, {lieu}.</summary>
    [Export]
    public string[] Winner { get; set; } = System.Array.Empty<string>();

    /// <summary>Et qui lui a pris une arme. {nom}, {marque}, {lieu}, {arme}.</summary>
    [Export]
    public string[] Robber { get; set; } = System.Array.Empty<string>();

    /// <summary>Un groupe blessé. {nom}, {lieu}.</summary>
    [Export]
    public string[] Party { get; set; } = System.Array.Empty<string>();

    /// <summary>Une nouvelle du pays. {nouvelle}.</summary>
    [Export]
    public string[] News { get; set; } = System.Array.Empty<string>();

    /// <summary>Rien de neuf à raconter.</summary>
    [Export]
    public string[] Nothing { get; set; } = System.Array.Empty<string>();

    /// <summary>Le temps qui vient. {quand} : « d'ici quelques heures ».</summary>
    [ExportGroup("Météo")]
    [Export]
    public string[] RainComing { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] StormComing { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] FogComing { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] SnowComing { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] ClearComing { get; set; } = System.Array.Empty<string>();

    [ExportGroup("Mémoire")]
    [Export]
    public Godot.Collections.Array<DeedLinesResource> Deeds { get; set; } = new();

    /// <summary>Vers que le barde lance en jouant, après une belle victoire du héros. {sujet} : le monstre.</summary>
    [Export]
    public string[] Verses { get; set; } = System.Array.Empty<string>();

    /// <summary>La chanson entière, quand le héros la demande. {sujet} : le monstre.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] Ballads { get; set; } = System.Array.Empty<string>();
}
