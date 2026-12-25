using Godot;

namespace Isekai.Data;

/// <summary>Une réponse possible à une rencontre, son prix et ce qu'elle laisse.</summary>
[GlobalClass]
public partial class EncounterChoiceResource : Resource
{
    [Export]
    public string Label { get; set; } = string.Empty;

    /// <summary>Ce qu'on sait avant de choisir.</summary>
    [Export]
    public string Hint { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Reply { get; set; } = string.Empty;

    /// <summary>Objet à donner (aucun : rien).</summary>
    [Export]
    public ItemResource? Gives { get; set; }

    /// <summary>Objet reçu.</summary>
    [Export]
    public ItemResource? Gets { get; set; }

    [Export(PropertyHint.Range, "1,10")]
    public int GetsCount { get; set; } = 1;

    /// <summary>Cuivre gagné (négatif : payé).</summary>
    [Export]
    public int Copper { get; set; }

    /// <summary>Endurance rendue (négatif : dépensée).</summary>
    [Export(PropertyHint.Range, "-50,50")]
    public int Stamina { get; set; }

    /// <summary>On y apprend quelque chose : une rumeur, notée sur la carte.</summary>
    [Export]
    public bool Rumor { get; set; }
}
