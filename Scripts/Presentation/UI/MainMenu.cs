using Godot;
using Issekai.Core;

namespace Issekai.Presentation.UI;

/// <summary>
/// Menu principal : affiche la plateforme et le joueur, et lance l'exploration ou quitte.
/// </summary>
/// <remarks>
/// Les nœuds sont retrouvés par leur « nom unique » (le <c>%</c> dans l'éditeur) : on peut
/// réorganiser la mise en page sans casser le script, tant que les noms restent les mêmes.
/// Le menu ne fait que demander des changements d'état à <see cref="GameFlow"/> : il ne charge
/// aucune scène lui-même.
/// </remarks>
public partial class MainMenu : Control
{
    private Button _playButton = null!;
    private Button _quitButton = null!;
    private Label _playerLabel = null!;

    public override void _Ready()
    {
        _playButton = GetNode<Button>("%PlayButton");
        _quitButton = GetNode<Button>("%QuitButton");
        _playerLabel = GetNode<Label>("%PlayerLabel");

        _playButton.Pressed += OnPlayPressed;
        _quitButton.Pressed += OnQuitPressed;

        Game game = Game.Instance;
        _playerLabel.Text = $"{game.Platform.PlatformName} — {game.Platform.PlayerName}";
        _playButton.GrabFocus();
    }

    private static void OnPlayPressed() => Game.Instance.Flow.ChangeState(GameStateId.Exploration);

    private static void OnQuitPressed() => Game.Instance.Quit();
}
