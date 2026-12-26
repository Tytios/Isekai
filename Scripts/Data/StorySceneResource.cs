using Godot;

namespace Isekai.Data;

/// <summary>Une scène d'histoire posée dans le monde : le décor et les gens d'une rencontre, à un endroit fixe.</summary>
[GlobalClass]
public partial class StorySceneResource : Resource
{
    /// <summary>Décor, personnages, invite et titre. Ses choix ne servent pas : ce sont ceux de l'étape.</summary>
    [Export]
    public EncounterResource? Stage { get; set; }

    /// <summary>Direction depuis le village de l'histoire, en degrés (0 : l'est, 90 : le sud).</summary>
    [Export(PropertyHint.Range, "0,360")]
    public int Bearing { get; set; }

    /// <summary>Distance au village, en dalles.</summary>
    [Export(PropertyHint.Range, "5,40")]
    public int Distance { get; set; } = 8;
}
