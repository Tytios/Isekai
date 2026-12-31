using System.Linq;
using System.Text;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu principal : affiche la plateforme et le joueur, reprend la dernière partie, ouvre les
/// emplacements de sauvegarde, affiche les crédits ou quitte.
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
/// illustration à demi transparente (<c>Assets/Textures/Menus/menu_background.png</c>) qui laisse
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
    private OptionsPanel? _options;
    private SaveSlotsPanel? _slots;
    private ColorRect? _friendsLayer;
    private Isekai.Simulation.Saves.SaveSummary? _latest;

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
        // Partie à deux (§12) : ici on rejoint ; on invite depuis sa partie, dans le menu pause.
        var coopButton = new Button { Text = "REJOINDRE UN AMI", ThemeTypeVariation = _playButton.ThemeTypeVariation, CustomMinimumSize = _playButton.CustomMinimumSize, SizeFlagsHorizontal = _playButton.SizeFlagsHorizontal }.WithGlyph();
        coopButton.Pressed += ShowFriends;
        creditsButton.AddSibling(coopButton);
        creditsButton.GetParent().MoveChild(coopButton, creditsButton.GetIndex());
        var optionsButton = new Button { Text = "OPTIONS", ThemeTypeVariation = _playButton.ThemeTypeVariation, CustomMinimumSize = _playButton.CustomMinimumSize, SizeFlagsHorizontal = _playButton.SizeFlagsHorizontal }.WithGlyph();
        creditsButton.GetParent().AddChild(optionsButton);
        creditsButton.GetParent().MoveChild(optionsButton, creditsButton.GetIndex());
        optionsButton.Pressed += ShowOptions;
        foreach (Button button in new[] { _continueButton, _playButton, coopButton, optionsButton, creditsButton, _quitButton })
        {
            button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        }

        _playerLabel.Text = BuildPlatformStatus(Game.Instance.Platform);

        // Le monde se lit déjà pendant que le joueur regarde le menu.
        Game.Instance.Scenes.Prepare(ScenePaths.World);

        // « Continuer » n'apparaît que s'il y a une partie à reprendre ; c'est alors le choix par défaut.
        SaveService saves = Game.Instance.Saves;
        _latest = saves.Latest;
        _continueButton.Visible = _latest is not null;
        _playButton.Text = _latest is null ? "NOUVELLE PARTIE" : "PARTIES";
        if (_latest is { } last)
        {
            _continueButton.TooltipText = $"Reprend « {last.Name} » (niveau {last.Level}), sauvegardée le {last.SavedAtUtc.ToLocalTime():dd/MM/yyyy à HH:mm}.";
            if (saves.RecoveredFromCrash)
            {
                GetNode<Label>("%Notice").Text = $"Le jeu s'est fermé brutalement la dernière fois.\n« {last.Name} » a été retrouvée, telle qu'à {last.SavedAtUtc.ToLocalTime():HH:mm}.";
            }
        }

        if (saves.EndReview() is not null && Game.Instance.Settings.TrainingSeen >= Tutorial.Version)
        {
            // La formation est revue : sa partie reprend d'elle-même, une fois l'autre monde refermé.
            Callable.From(OnContinuePressed).CallDeferred();
        }

        if (OS.GetCmdlineUserArgs().Contains("--probe=review") && Game.Instance.Settings.TrainingSeen < Tutorial.Version)
        {
            Callable.From(OnContinuePressed).CallDeferred();
        }

        // De retour ici : un départ chez un ami abandonné en route ne doit pas resurgir plus tard.
        Game.Instance.Net.NextVisit = null;
        if (Game.Instance.Net.Farewell is { } farewell)
        {
            GetNode<Label>("%Notice").Text = farewell;
            Game.Instance.Net.Farewell = null;
        }

        WindowDressing.Dress(GetNode<PanelContainer>("%Window"));
        if (Cameras.FilmCamera.HidesInterface)
        {
            // Carte de titre d'une vidéo : le nom du jeu et le décor, rien d'autre.
            foreach (string name in new[] { "Center/Layout/Window", "PlayerLabel", "VersionLabel" })
            {
                GetNode<Control>(name).Visible = false;
            }
        }

        PlayOpeningAnimation();
        // Clavier et souris : la fenêtre garde toujours un bouton sélectionné, sauf sous une autre fenêtre.
        (_continueButton.Visible ? _continueButton : _playButton).GrabFocus();

        // Outil de développement : --credits ouvre directement les crédits (captures d'écran).
        if (OS.GetCmdlineUserArgs().Contains("--credits"))
        {
            ShowCredits();
        }

        // « --slots » : ouvre les emplacements de sauvegarde (captures d'écran).
        if (OS.GetCmdlineUserArgs().Contains("--slots"))
        {
            OnPlayPressed();
        }

        // « --play=secondes » : lance la partie comme si l'on avait cliqué (mesure du chargement depuis le menu).
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--play=", System.StringComparison.Ordinal)) is { } play)
        {
            GetTree().CreateTimer(play["--play=".Length..].ToFloat()).Timeout += () => Game.Instance.Flow.ChangeState(GameStateId.Exploration);
        }

        // « --quit=secondes » : quitte depuis le menu, au milieu de la lecture du monde.
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--quit=", System.StringComparison.Ordinal)) is { } quit)
        {
            GetTree().CreateTimer(quit["--quit=".Length..].ToFloat()).Timeout += () => Game.Instance.Quit();
        }

        // « --coop » : ouvre la fenêtre des amis à rejoindre (captures d'écran).
        if (OS.GetCmdlineUserArgs().Contains("--coop"))
        {
            ShowFriends();
        }
    }

    /// <summary>Fondu du titre et de la fenêtre, puis écriture progressive de l'avis.</summary>
    private void PlayOpeningAnimation()
    {
        var title = GetNode<Control>("%Title");
        var notice = GetNode<Label>("%Notice");

        title.Modulate = new Color(1, 1, 1, 0);
        notice.VisibleRatio = 0;

        Tween tween = CreateTween().SetParallel();
        tween.TweenProperty(title, "modulate:a", 1.0, FadeDuration * 2);

        // Le paysage avance très lentement : l'écran n'est jamais tout à fait immobile.
        var art = GetNode<Control>("Illustration");
        art.PivotOffset = GetViewportRect().Size * new Vector2(0.5f, 0.6f);
        Tween drift = CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine);
        drift.TweenProperty(art, "scale", Vector2.One * 1.06f, 24.0);
        drift.TweenProperty(art, "scale", Vector2.One, 24.0);
        tween.TweenProperty(notice, "visible_ratio", 1.0, NoticeTypingDuration).SetDelay(NoticeDelay + FadeDuration);
    }

    /// <summary>Options, dont les touches : réglables avant même de lancer une partie.</summary>
    private void ShowOptions()
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        var shade = new ColorRect { Color = new Color(0.01f, 0.02f, 0.05f, 0.94f) };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        shade.AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow" };
        center.AddChild(window);
        _options = new OptionsPanel();
        window.AddChild(_options);
        WindowDressing.Dress(window);
        shade.AddChild(new MenuFocus(window));
        _options.Closed += () =>
        {
            _options = null;
            shade.QueueFree();
            _playButton.GrabFocus();
        };
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!inputEvent.IsActionPressed(InputActions.Cancel) || (_options is null && _slots is null && _friendsLayer is null))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (_options is not null)
        {
            _options.Back();
        }
        else if (_friendsLayer is not null)
        {
            CloseFriends();
        }
        else
        {
            _slots!.Close();
        }
    }

    /// <summary>Les amis dont la porte est ouverte, et l'adresse IP.</summary>
    private void ShowFriends()
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        _friendsLayer = new ColorRect { Color = new Color(0.01f, 0.02f, 0.05f, 0.94f) };
        _friendsLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_friendsLayer);
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _friendsLayer.AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(700, 0) };
        center.AddChild(window);
        var friends = new FriendsPanel(inviting: false);
        window.AddChild(friends);
        WindowDressing.Dress(window);
        _friendsLayer.AddChild(new MenuFocus(window));
        friends.Closed += CloseFriends;
        friends.VisitChosen += visit => Game.Instance.Net.Invitation = visit;
    }

    private void CloseFriends()
    {
        _friendsLayer?.QueueFree();
        _friendsLayer = null;
        _playButton.GrabFocus();
    }

    /// <summary>Un ami nous attend (invitation acceptée, ou choisi dans la liste) : avec quel personnage y aller ?</summary>
    public override void _Process(double delta)
    {
        if (Game.Instance.Net.Invitation is { } visit && _slots is null)
        {
            CloseFriends();
            ShowSlots(visit);
        }
    }

    private void OnContinuePressed()
    {
        if (_latest is { } played && OS.GetCmdlineUserArgs().Contains(World.WorldController.ReviewArgument) && Game.Instance.Settings.TrainingSeen < Tutorial.Version)
        {
            // La copie de l'auteur : la formation a changé, il la revoit dans une partie à part avant de retrouver la sienne.
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            Game.Instance.Saves.BeginReview(played.Slot);
            Game.Instance.Flow.ChangeState(GameStateId.Exploration);
            return;
        }

        if (_latest is not { } last || !Game.Instance.Saves.ContinueGame(last.Slot))
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        Game.Instance.Flow.ChangeState(GameStateId.Exploration);
    }

    /// <summary>Les trois emplacements : commencer, reprendre, renommer, effacer.</summary>
    private void OnPlayPressed()
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        ShowSlots(null);
    }

    private void ShowSlots(Visit? visit)
    {
        _slots = new SaveSlotsPanel { Visit = visit };
        _slots.GameChosen += () =>
        {
            Game.Instance.Net.Invitation = null;
            Game.Instance.Net.NextVisit = visit;
            // Un ami attend déjà : on crée son héros, l'histoire se lira en solo.
            GameStateId beginning = visit is null ? GameStateId.Prologue : GameStateId.HeroCreation;
            Game.Instance.Flow.ChangeState(Game.Instance.Saves.PendingLoad is null ? beginning : GameStateId.Exploration);
        };
        _slots.Closed += () =>
        {
            Game.Instance.Net.Invitation = null;
            _slots = null;
            _latest = Game.Instance.Saves.Latest;
            _continueButton.Visible = _latest is not null;
            _playButton.GrabFocus();
        };
        AddChild(_slots);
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
        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.85f) };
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
        box.AddChild(new MenuBanner("menu_background", "CRÉDITS", 104f, 0.6f));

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

        var back = new Button { Text = "RETOUR", CustomMinimumSize = new Vector2(220, 48), SizeFlagsHorizontal = SizeFlags.ShrinkCenter }.WithGlyph();
        back.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        back.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _creditsLayer.Visible = false;
            _playButton.GrabFocus();
        };
        box.AddChild(back);
        WindowDressing.Dress(window);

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
