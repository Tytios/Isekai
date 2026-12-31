using System;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Base des fenêtres simples du jeu : voile, parchemin, bandeau, Échap ou la touche de la fenêtre pour
/// fermer. Chaque fenêtre n'écrit que son contenu.
/// </summary>
public abstract partial class MenuWindow : CanvasLayer
{
    private string _action = string.Empty;

    public event Action? Closed;

    public bool IsOpen => Visible;

    /// <summary>Colonne où la fenêtre range son contenu.</summary>
    protected VBoxContainer Box { get; private set; } = null!;

    protected Button CloseButton { get; private set; } = null!;

    /// <summary>Monte la fenêtre (à appeler depuis <c>_Ready</c>).</summary>
    /// <param name="banner">Image du bandeau.</param>
    /// <param name="title">Titre.</param>
    /// <param name="action">Commande qui l'ouvre, et la referme.</param>
    /// <param name="size">Taille minimale.</param>
    /// <param name="focus">Hauteur visée dans l'image du bandeau.</param>
    protected void SetUp(string banner, string title, string action, Vector2 size, float focus = 0.55f)
    {
        _action = action;
        Layer = 5;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.6f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = size };
        center.AddChild(window);
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 10);
        window.AddChild(outer);
        outer.AddChild(new MenuBanner(banner, title, 84f, focus));
        Box = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Box.AddThemeConstantOverride("separation", 10);
        outer.AddChild(Box);
        CloseButton = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }.WithGlyph();
        CloseButton.Pressed += Close;
        outer.AddChild(CloseButton);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && (inputEvent.IsActionPressed(InputActions.Cancel) || (_action.Length > 0 && inputEvent.IsActionPressed(_action))))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    protected void Show(Sfx sound = Sfx.Page)
    {
        Visible = true;
        Game.Instance.Audio.Play(sound);
    }

    /// <summary>
    /// Garde toujours la place de ce nombre de lignes : la fenêtre ne bouge pas quand on passe d'un objet à l'autre. La hauteur
    /// se lit dans la police, une fois l'étiquette posée ; un nombre de pixels ne la suivrait pas.
    /// </summary>
    protected static void KeepLines(Label label, int lines)
    {
        int size = label.GetThemeFontSize("font_size");
        label.MaxLinesVisible = lines;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.CustomMinimumSize = new Vector2(0f, Mathf.Ceil((lines * label.GetThemeFont("font").GetHeight(size)) + ((lines - 1) * label.GetThemeConstant("line_spacing"))) + 2f);
    }

    protected virtual void Close()
    {
        if (Visible)
        {
            Visible = false;
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            Closed?.Invoke();
        }
    }

    protected static Label Line(string text, string variation = "MutedLabel", HorizontalAlignment align = HorizontalAlignment.Left)
        => new() { Text = text, ThemeTypeVariation = variation, HorizontalAlignment = align };
}
