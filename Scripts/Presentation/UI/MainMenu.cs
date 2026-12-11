using System.Linq;
using System.Text;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu principal : affiche la plateforme et le joueur, reprend la partie sauvegardée, en
/// commence une nouvelle, affiche les crédits ou quitte.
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
    private Control? _creditsLayer;

    /// <summary>Contenu de l'écran de crédits (<c>Data/credits.tres</c>).</summary>
    [Export]
    public CreditsResource? Credits { get; set; }

    public override void _Ready()
    {
        _continueButton = GetNode<Button>("%ContinueButton");
        _playButton = GetNode<Button>("%PlayButton");
        _quitButton = GetNode<Button>("%QuitButton");
        _playerLabel = GetNode<Label>("%PlayerLabel");

        _continueButton.Pressed += OnContinuePressed;
        _playButton.Pressed += OnPlayPressed;
        _quitButton.Pressed += OnQuitPressed;
        var creditsButton = GetNode<Button>("%CreditsButton");
        creditsButton.Pressed += ShowCredits;
        foreach (Button button in new[] { _continueButton, _playButton, creditsButton, _quitButton })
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

        // Outil de développement : --credits ouvre directement les crédits (captures d'écran).
        if (OS.GetCmdlineUserArgs().Contains("--credits"))
        {
            ShowCredits();
        }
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

    /// <summary>
    /// Fenêtre des crédits, construite à la première ouverture puis simplement réaffichée.
    /// </summary>
    /// <remarks>
    /// Trois parties dans un seul texte défilant : les crédits (<see cref="CreditsResource.Text"/>,
    /// en BBCode), les licences recopiées dans les données (MIT de Steamworks.NET, OFL de la
    /// police), puis la licence de Godot et celles de ses composants tiers, lues dans le moteur
    /// lui-même (elles suivent donc toujours la version utilisée). Ces textes de licence sont
    /// ajoutés sans interprétation BBCode : leurs crochets s'affichent tels quels.
    /// </remarks>
    private void ShowCredits()
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        if (_creditsLayer is not null)
        {
            _creditsLayer.Visible = true;
            return;
        }

        _creditsLayer = new Control();
        _creditsLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0.027f, 0.039f, 0.071f, 0.85f) };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        _creditsLayer.AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _creditsLayer.AddChild(center);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(820, 640) };
        center.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        window.AddChild(box);
        box.AddChild(new Label { Text = "[ CRÉDITS ]", ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center });
        box.AddChild(new HSeparator());

        var text = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollActive = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SelectionEnabled = true,
        };
        text.AppendText(Credits?.Text ?? string.Empty);
        AppendLicenses(text);
        box.AddChild(text);

        var back = new Button { Text = "RETOUR", CustomMinimumSize = new Vector2(220, 48), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        back.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        back.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _creditsLayer.Visible = false;
            _playButton.GrabFocus();
        };
        box.AddChild(back);

        AddChild(_creditsLayer);
        back.GrabFocus();
    }

    /// <summary>Ajoute les textes de licence, en petit et sans BBCode.</summary>
    private void AppendLicenses(RichTextLabel text)
    {
        var licenses = new StringBuilder();
        licenses.Append("\n\n").Append(Credits?.LicenseTexts ?? string.Empty);
        licenses.Append("\n\n═══ Godot Engine ═══\n\n").Append(Engine.GetLicenseText());

        // Composants tiers inclus dans Godot : qui détient quoi, puis le texte de chaque licence.
        licenses.Append("\n\n═══ Composants tiers de Godot ═══\n");
        foreach (Godot.Collections.Dictionary component in Engine.GetCopyrightInfo())
        {
            licenses.Append('\n').Append(component["name"].AsString()).Append('\n');
            foreach (Godot.Collections.Dictionary part in component["parts"].AsGodotArray<Godot.Collections.Dictionary>())
            {
                foreach (string copyright in part["copyright"].AsStringArray())
                {
                    licenses.Append("  © ").Append(copyright).Append('\n');
                }

                licenses.Append("  Licence : ").Append(part["license"].AsString()).Append('\n');
            }
        }

        Godot.Collections.Dictionary licenseTexts = Engine.GetLicenseInfo();
        foreach (Variant name in licenseTexts.Keys.OrderBy(k => k.AsString()))
        {
            licenses.Append("\n═══ ").Append(name.AsString()).Append(" ═══\n\n").Append(licenseTexts[name].AsString()).Append('\n');
        }

        text.PushColor(new Color(0.549f, 0.608f, 0.69f));
        text.PushFontSize(12);
        text.AddText(licenses.ToString());
        text.Pop();
        text.Pop();
    }

    /// <summary>Texte d'état de la plateforme affiché en bas de l'écran.</summary>
    private static string BuildPlatformStatus(Platform.IPlatformService platform) =>
        platform.IsOnline
            ? $"CONNECTÉ  ·  {platform.PlatformName.ToUpperInvariant()}  ·  {platform.PlayerName}"
            : "HORS LIGNE";
}
