using Godot;

namespace Isekai.Data;

/// <summary>Décor et outils des gestes vus à la première personne (<c>Data/gestures.tres</c>).</summary>
[GlobalClass]
public partial class GesturesResource : Resource
{
    [Export]
    public HandsResource Hands { get; set; } = null!;

    [Export]
    public PackedScene Hammer { get; set; } = null!;

    /// <summary>Enclume de la forge (dessus à 0).</summary>
    /// <summary>Maillet de pierre, pour le travail à froid loin de toute forge.</summary>
    [Export]
    public PackedScene FieldHammer { get; set; } = null!;

    [Export]
    public PackedScene Mortar { get; set; } = null!;

    [Export]
    public PackedScene Pestle { get; set; } = null!;

    [Export]
    public PackedScene Anvil { get; set; } = null!;

    /// <summary>Foyer de la forge, en arrière-plan.</summary>
    [Export]
    public PackedScene Hearth { get; set; } = null!;

    /// <summary>Pierre plate du travail à froid (dessus à 0).</summary>
    [Export]
    public PackedScene Stone { get; set; } = null!;

    [Export]
    public PackedScene Tongs { get; set; } = null!;

    /// <summary>Le couteau à dépecer, tenu devant une carcasse.</summary>
    [Export]
    public PackedScene? Knife { get; set; }

    [Export]
    public PackedScene BandageRoll { get; set; } = null!;

    [Export]
    public Shader PieceShader { get; set; } = null!;
}
