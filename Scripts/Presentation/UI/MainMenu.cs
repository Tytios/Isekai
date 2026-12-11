using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu principal : affiche la plateforme et le joueur, reprend la partie sauvegardée, en
/// commence une nouvelle ou quitte.
/// </summary>
/// <remarks>
/// <para>
/// Les nœuds sont retrouvés par leur « nom unique » (le <c>%</c> dans l'éditeur) : on peut
/// réorganiser la mise en page sans casser le script, tant que les noms restent les mêmes.
/// Le menu ne fait que demander des changements d'état à <see cref="GameFlow"/> : il ne charge
/// aucune scène lui-même.
/// </para>
/// <para>
/// Apparence : thème <c>Assets/UI/isekai_theme.tres</c> et fond animé
/// <c>Assets/UI/menu_background.gdshader</c> (voir <c>Docs/charte-graphique.md</c>), sous une
/// illustration à demi transparente (<c>Assets/Textures/menu_background.png</c>) qui laisse
/// passer l'animation.
/// L'animation d'ouverture suit la charte : le titre et la fenêtre apparaissent en fondu,
/// puis le texte de l'avis s'écrit comme une notification.
/// </para>
/// </remarks>
public partial class MainMenu : Control
{
    private const double FadeDuration = 0.35;
    private const double NoticeDelay = 0.3;
    private const double NoticeTypingDuration = 0.9;

    private Button _continueButton = null!;
    private Button _playButton = null!;
    private Button _quitButton = null!;
    private Label _playerLabel = null!;

    public override void _Ready()
    {
        _continueButton = GetNode<Button>("%ContinueButton");
        _playButton = GetNode<Button>("%PlayButton");
        _quitButton = GetNode<Button>("%QuitButton");
        _playerLabel = GetNode<Label>("%PlayerLabel");

        _continueButton.Pressed += OnContinuePressed;
        _playButton.Pressed += OnPlayPressed;
        _quitButton.Pressed += OnQuitPressed;
        foreach (Button button in new[] { _continueButton, _playButton, _quitButton })
        {
            button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        }

        _playerLabel.Text = BuildPlatformStatus(Game.Instance.Platform);

        // « Continuer » n'apparaît que s'il y a une partie à reprendre ; c'est alors le choix par défaut.
        SaveService saves = Game.Instance.Saves;
        _continueButton.Visible = saves.HasSave;
        if (saves.LastSavedLocal is { } savedAt)
        {
            _continueButton.TooltipText = $"Reprend la partie sauvegardée le {savedAt:dd/MM/yyyy à HH:mm}.";
        }

        PlayOpeningAnimation();
        (_continueButton.Visible ? _continueButton : _playButton).GrabFocus();
    }

    /// <summary>Fondu du titre et de la fenêtre, puis écriture progressive de l'avis.</summary>
    private void PlayOpeningAnimation()
    {
        var title = GetNode<Control>("%Title");
        var tagline = GetNode<Control>("%Tagline");
        var window = GetNode<Control>("%Window");
        var notice = GetNode<Label>("%Notice");

        foreach (Control control in new[] { title, tagline, window })
        {
            control.Modulate = new Color(1, 1, 1, 0);
        }

        notice.VisibleRatio = 0;

        Tween tween = CreateTween().SetParallel();
        tween.TweenProperty(title, "modulate:a", 1.0, FadeDuration * 2);
        tween.TweenProperty(tagline, "modulate:a", 1.0, FadeDuration * 2).SetDelay(FadeDuration * 0.5);
        tween.TweenProperty(window, "modulate:a", 1.0, FadeDuration).SetDelay(FadeDuration * 0.5);
        tween.TweenProperty(notice, "visible_ratio", 1.0, NoticeTypingDuration).SetDelay(NoticeDelay + FadeDuration);
    }

    private static void OnContinuePressed()
    {
        if (!Game.Instance.Saves.ContinueGame())
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        Game.Instance.Flow.ChangeState(GameStateId.Exploration);
    }

    private static void OnPlayPressed()
    {
        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        Game.Instance.Saves.StartNewGame();
        Game.Instance.Flow.ChangeState(GameStateId.Exploration);
    }

    private static void OnQuitPressed() => Game.Instance.Quit();

    /// <summary>Texte d'état de la plateforme affiché en bas de l'écran.</summary>
    private static string BuildPlatformStatus(Platform.IPlatformService platform) =>
        platform.IsOnline
            ? $"CONNECTÉ  ·  {platform.PlatformName.ToUpperInvariant()}  ·  {platform.PlayerName}"
            : "HORS LIGNE";
}
