using System;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu de pause de l'exploration (Échap) : reprendre, options (<see cref="OptionsPanel"/>), retour au
/// menu principal ou quitter le jeu. On y invite aussi un ami (<see cref="FriendsPanel"/>).
/// </summary>
/// <remarks>
/// Il met l'arbre de scène en pause (<see cref="SceneTree.Paused"/>) : le monde, les monstres et
/// les sauvegardes en marchant s'arrêtent ; lui seul continue (<see cref="Node.ProcessModeEnum.Always"/>).
/// À deux, le jeu ne s'arrête pas : l'autre continue de jouer.
/// Le retour au menu et la sortie passent par la sauvegarde automatique du monde (à sa fermeture).
/// </remarks>
public partial class PauseMenu : CanvasLayer
{
    private ColorRect _dim = null!;
    private Tween? _clearing;
    private Control _main = null!;
    private OptionsPanel _options = null!;
    private FriendsPanel _friends = null!;
    private Control _ask = null!;
    private Label _askText = null!;
    private Label _shortcuts = null!;
    private Button _stay = null!;
    private Button _invite = null!;
    private Button _skills = null!;

    /// <summary>Le joueur a demandé le menu principal (le monde s'occupe du changement d'état).</summary>
    public event Action? MainMenuRequested;

    /// <summary>Le joueur veut voir son arbre de compétences (la manette n'a plus de bouton libre en marchant).</summary>
    public event Action? SkillsRequested;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;

        _dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.75f) };
        _dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_dim);
        Game.Instance.Settings.BrightnessChanged += ShowWorld;

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(560, 0) };
        center.AddChild(window);
        var stack = new VBoxContainer();
        window.AddChild(stack);

        _main = BuildMain();
        _options = new OptionsPanel { Visible = false };
        _options.Closed += () => ShowPage(_main);
        stack.AddChild(_main);
        stack.AddChild(_options);
        _friends = new FriendsPanel(inviting: true) { Visible = false };
        _friends.Closed += () => ShowPage(_main);
        stack.AddChild(_friends);
        _ask = BuildAsk();
        stack.AddChild(_ask);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            if (_options.Visible)
            {
                _options.Back();
            }
            else if (_friends.Visible)
            {
                _friends.Close();
            }
            else
            {
                Close();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        // Un ami peut arriver ou partir pendant que ce menu est ouvert.
        GetTree().Paused = !Game.Instance.Net.HasCompany;
        if (Game.Instance.Net.Invitation is { } visit && !_ask.Visible)
        {
            _askText.Text = $"{visit.Who} t'attend dans son monde.\n\nTa partie sera sauvegardée, et t'attendra telle quelle.";
            ShowPage(_ask);
            _stay.GrabFocus();
        }
    }

    /// <param name="fighting">En combat : rien de ce qui se règle au calme.</param>
    public void Open(bool fighting = false)
    {
        Visible = true;
        _skills.Visible = !fighting;
        _shortcuts.Visible = !fighting;
        // On n'invite personne dans un monde qui n'est pas le sien.
        _invite.Visible = !fighting && Game.Instance.Net.Role != NetRole.Client;
        _shortcuts.Text = $"{InputActions.KeyOf(InputActions.Trades)} : MÉTIERS   ·   {InputActions.KeyOf(InputActions.Bestiary)} : COLLECTION   ·   {InputActions.KeyOf(InputActions.Career)} : RANG   ·   {InputActions.KeyOf(InputActions.Meditate)} : MÉDITER";
        ShowPage(_main);
        GetTree().Paused = !Game.Instance.Net.HasCompany;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
    }

    /// <summary>Ouvre directement la page des options (outil de capture « --pause=options », « --pause=display », « --pause=keys »).</summary>
    public void OpenOptions(OptionsPage page = OptionsPage.General)
    {
        Open();
        ShowPage(_options);
        _options.ShowPage(page);
    }

    /// <summary>Ouvre directement la page des amis (« --pause=friends »).</summary>
    public void OpenFriends()
    {
        Open();
        ShowPage(_friends);
        _friends.Open();
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        // Fermer la question, c'est rester.
        Game.Instance.Net.Invitation = null;
        Visible = false;
        GetTree().Paused = false;
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
    }

    public override void _ExitTree()
    {
        Game.Instance.Settings.BrightnessChanged -= ShowWorld;
        // Ne jamais laisser le jeu en pause derrière soi (changement de scène depuis le menu).
        if (Visible && IsInsideTree())
        {
            GetTree().Paused = false;
        }
    }

    /// <summary>On règle la luminosité : le voile s'efface un moment, pour juger sur le monde lui-même.</summary>
    private void ShowWorld()
    {
        _clearing?.Kill();
        _dim.Modulate = Colors.Transparent;
        _clearing = CreateTween();
        _clearing.TweenProperty(_dim, "modulate", Colors.White, 0.6).SetDelay(3.0);
    }

    private void ShowPage(Control page)
    {
        foreach (Control other in new[] { _main, _options, _friends, _ask })
        {
            other.Visible = other == page;
        }
    }

    /// <summary>On a accepté une invitation en pleine partie : partir maintenant ?</summary>
    private Control BuildAsk()
    {
        var box = new VBoxContainer { Visible = false };
        box.AddThemeConstantOverride("separation", 12);
        box.AddChild(new MenuBanner("banner_pause", "ON T'ATTEND", 120f, 0.6f));
        _askText = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_askText);
        AddButton(box, "REJOINDRE", LeaveToMenu).TooltipText = "Choisir ton personnage, et partir.";
        _stay = AddButton(box, "RESTER", Close);
        return box;
    }

    /// <summary>L'invitation, s'il y en a une, attend au menu principal.</summary>
    private void LeaveToMenu()
    {
        GetTree().Paused = false;
        Visible = false;
        MainMenuRequested?.Invoke();
    }

    private Control BuildMain()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        box.AddChild(new MenuBanner("banner_pause", "PAUSE", 150f, 0.42f));

        AddButton(box, "REPRENDRE", Close);
        _skills = AddButton(box, "COMPÉTENCES", () =>
        {
            Close();
            SkillsRequested?.Invoke();
        });
        _invite = AddButton(box, "INVITER UN AMI", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(_friends);
            _friends.Open();
        });
        AddButton(box, "OPTIONS", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(_options);
        });
        AddButton(box, "MENU PRINCIPAL", LeaveToMenu);
        AddButton(box, "QUITTER", () =>
        {
            GetTree().Paused = false;
            Game.Instance.Quit();
        });
        // Les raccourcis que la barre du bas ne montre plus.
        _shortcuts = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_shortcuts);
        box.AddChild(new Label { Text = "La partie est sauvegardée automatiquement.", ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
        return box;
    }

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 48) }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
