namespace Isekai.Core;

/// <summary>
/// Chemins des scènes principales, regroupés ici pour ne jamais écrire un chemin en dur ailleurs.
/// Déplacer une scène = modifier une seule ligne.
/// </summary>
public static class ScenePaths
{
    public const string Boot = "res://Scenes/Boot.tscn";
    public const string MainMenu = "res://Scenes/UI/MainMenu.tscn";
    public const string Prologue = "res://Scenes/Story/Prologue.tscn";
    public const string HeroCreation = "res://Scenes/Story/HeroCreation.tscn";
    public const string World = "res://Scenes/World/World.tscn";
}
