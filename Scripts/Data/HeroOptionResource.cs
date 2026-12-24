using Godot;

namespace Isekai.Data;

/// <summary>Un choix de l'écran de création : une coiffure, une couleur de peau, une cicatrice…</summary>
[GlobalClass]
public partial class HeroOptionResource : Resource
{
    /// <summary>Identifiant gardé dans la sauvegarde : ne plus le changer. Vide : « aucune ».</summary>
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Label { get; set; } = string.Empty;

    /// <summary>Maillage du modèle à montrer (coiffures, barbes, cicatrices).</summary>
    [Export]
    public string Part { get; set; } = string.Empty;

    /// <summary>Couleur (peau, cheveux, yeux).</summary>
    [Export]
    public Color Color { get; set; } = Colors.White;
}
