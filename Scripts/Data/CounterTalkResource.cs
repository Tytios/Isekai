using Godot;

namespace Isekai.Data;

/// <summary>
/// Ce que dit la réceptionniste de la guilde selon le moment. Le conseil propre à chaque quête est
/// écrit avec la quête (<see cref="QuestResource.Advice"/>) ; ici, tout le reste.
/// </summary>
[GlobalClass]
public partial class CounterTalkResource : Resource
{
    /// <summary>Le héros arrive avec un papier à valider.</summary>
    [Export]
    public string[] Paper { get; set; } = System.Array.Empty<string>();

    /// <summary>Le héros arrive avec une quête remplie.</summary>
    [Export]
    public string[] Ready { get; set; } = System.Array.Empty<string>();

    /// <summary>Le héros arrive blessé.</summary>
    [Export]
    public string[] Hurt { get; set; } = System.Array.Empty<string>();

    /// <summary>Le héros vient de perdre une quête et un combat.</summary>
    [Export]
    public string[] Fallen { get; set; } = System.Array.Empty<string>();

    /// <summary>Il passe seulement dire bonjour, le jour.</summary>
    [Export]
    public string[] Day { get; set; } = System.Array.Empty<string>();

    /// <summary>Il passe seulement dire bonjour, tard.</summary>
    [Export]
    public string[] Night { get; set; } = System.Array.Empty<string>();

    /// <summary>Elle demande quel papier rendre au tableau.</summary>
    [Export]
    public string[] AskWithdraw { get; set; } = System.Array.Empty<string>();

    /// <summary>Le papier retourne au tableau.</summary>
    [Export]
    public string[] Withdrawn { get; set; } = System.Array.Empty<string>();

    /// <summary>Elle encaisse une quête réussie.</summary>
    [Export]
    public string[] TurnedIn { get; set; } = System.Array.Empty<string>();

    /// <summary>Conseil pour une chasse qui n'en a pas de propre (annonces du monde).</summary>
    [Export]
    public string[] HuntAdvice { get; set; } = System.Array.Empty<string>();

    /// <summary>Conseil pour une collecte qui n'en a pas de propre.</summary>
    [Export]
    public string[] GatherAdvice { get; set; } = System.Array.Empty<string>();
}
