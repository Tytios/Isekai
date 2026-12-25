using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Rend une fenêtre utilisable au clavier autant qu'à la souris : il y a toujours un élément
/// sélectionné, on le déplace avec les flèches ou ZQSD, on le valide avec Entrée, Espace ou E.
/// </summary>
/// <remarks>
/// À ajouter comme enfant de la fenêtre (composition) : aucun menu n'a à gérer le focus lui-même.
/// Les menus se reconstruisent après chaque action ; on retient donc le RANG de l'élément
/// sélectionné, et non le bouton, pour y revenir. La souris sélectionne aussi ce qu'elle survole :
/// clavier et souris ne montrent jamais deux choix différents.
/// </remarks>
public partial class MenuFocus : Node
{
    private readonly Control _root;
    private readonly Control? _first;
    private int _rank = -1;
    private bool _wasOpen;
    private Control? _hovered;
    private Vector2 _mouse;
    private Control? _current;

    /// <param name="root">La fenêtre.</param>
    /// <param name="first">Élément sélectionné à l'ouverture (sinon le premier).</param>
    public MenuFocus(Control root, Control? first = null)
    {
        _root = root;
        _first = first;
        Name = "MenuFocus";
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Process(double delta)
    {
        bool open = _root.IsVisibleInTree();
        if (!open)
        {
            _wasOpen = false;
            _hovered = null;
            return;
        }

        // Rien n'a bougé depuis l'image d'avant : relever tous les éléments de la fenêtre soixante fois par
        // seconde remplissait la mémoire, et chaque nettoyage se voyait comme un à-coup.
        Control? owner = GetViewport().GuiGetFocusOwner();
        if (_wasOpen && owner is not null && owner == _current && owner.IsVisibleInTree() && !owner.IsQueuedForDeletion() && GetViewport().GetMousePosition().IsEqualApprox(_mouse))
        {
            return;
        }

        List<Control> items = Focusable();
        if (items.Count == 0)
        {
            return;
        }

        int rank = owner is null || owner.IsQueuedForDeletion() ? -1 : items.IndexOf(owner);
        if (!_wasOpen)
        {
            _wasOpen = true;
            _rank = _first is not null ? System.Math.Max(0, items.IndexOf(_first)) : 0;
            items[_rank].GrabFocus();
        }
        else if (rank < 0)
        {
            // Fenêtre reconstruite (élément détruit) : on reprend le même rang. Autre page (élément
            // seulement caché) : on repart du début.
            bool otherPage = _current is not null && IsInstanceValid(_current) && !_current.IsQueuedForDeletion() && _current.IsInsideTree() && !_current.IsVisibleInTree();
            _rank = otherPage ? 0 : Mathf.Clamp(_rank, 0, items.Count - 1);
            items[_rank].GrabFocus();
        }
        else
        {
            _rank = rank;
        }

        _current = items[_rank];

        // On ne suit la souris que lorsqu'elle bouge : posée, elle ne vole pas le choix du clavier,
        // même quand un nouvel élément apparaît sous elle.
        Control? hovered = GetViewport().GuiGetHoveredControl();
        Vector2 mouse = GetViewport().GetMousePosition();
        bool moved = !mouse.IsEqualApprox(_mouse);
        _mouse = mouse;
        if (moved && hovered != _hovered)
        {
            _hovered = hovered;
            if (hovered is not null && items.Contains(hovered))
            {
                hovered.GrabFocus();
            }
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_root.IsVisibleInTree() || inputEvent is not InputEventKey { Pressed: true } || GetViewport().GuiGetFocusOwner() is not { } owner || !_root.IsAncestorOf(owner))
        {
            return;
        }

        Side? side = inputEvent.IsAction(InputActions.MoveForward) ? Side.Top
            : inputEvent.IsAction(InputActions.MoveBack) ? Side.Bottom
            : inputEvent.IsAction(InputActions.MoveLeft) ? Side.Left
            : inputEvent.IsAction(InputActions.MoveRight) ? Side.Right
            : null;
        if (side is { } towards)
        {
            owner.FindValidFocusNeighbor(towards)?.GrabFocus();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Interact) && owner is BaseButton { Disabled: false } button)
        {
            GetViewport().SetInputAsHandled();
            if (button.ToggleMode)
            {
                button.ButtonPressed = !button.ButtonPressed;
            }

            button.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    private List<Control> Focusable()
    {
        var found = new List<Control>();
        Collect(_root, found);
        return found;
    }

    private static void Collect(Node node, List<Control> found)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is not Control control || !control.Visible || control.IsQueuedForDeletion())
            {
                continue;
            }

            if (control.FocusMode == Control.FocusModeEnum.All && control is not BaseButton { Disabled: true } and not ScrollContainer)
            {
                found.Add(control);
            }

            Collect(control, found);
        }
    }
}
