using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Controls;

namespace Isekai.Core;

/// <summary>
/// La manette. Elle appuie, à la place du joueur, sur les touches que le jeu comprend déjà : chaque
/// écran jouable au clavier l'est donc aussi à la manette, sans le savoir.
/// </summary>
/// <remarks>
/// <para>
/// Le rôle d'un bouton dépend de la situation (<see cref="PadContext"/>), que la scène annonce à chaque
/// image par <see cref="Announce"/> ; sans annonce, on est dans une fenêtre. Les rôles sont dans
/// <see cref="PadMap"/>.
/// </para>
/// <para>
/// Les boutons sont LUS à chaque image plutôt que reçus : certains écrans (la carte en main) gardent
/// pour eux tous les événements, et la manette n'en saurait rien.
/// </para>
/// </remarks>
public sealed class GamepadService : IGameService
{
    /// <summary>En deçà, le stick est au repos : aucune manette ne revient exactement au centre.</summary>
    private const float DeadZone = 0.22f;
    private const float TriggerPoint = 0.5f;
    private static readonly StringName Ours = "from_pad";

    private static readonly Dictionary<PadButton, JoyButton> Buttons = new()
    {
        [PadButton.A] = JoyButton.A,
        [PadButton.B] = JoyButton.B,
        [PadButton.X] = JoyButton.X,
        [PadButton.Y] = JoyButton.Y,
        [PadButton.LeftShoulder] = JoyButton.LeftShoulder,
        [PadButton.RightShoulder] = JoyButton.RightShoulder,
        [PadButton.LeftStick] = JoyButton.LeftStick,
        [PadButton.RightStick] = JoyButton.RightStick,
        [PadButton.Start] = JoyButton.Start,
        [PadButton.Select] = JoyButton.Back,
        [PadButton.Up] = JoyButton.DpadUp,
        [PadButton.Down] = JoyButton.DpadDown,
        [PadButton.Left] = JoyButton.DpadLeft,
        [PadButton.Right] = JoyButton.DpadRight,
    };

    private static readonly PadButton[] All = Buttons.Keys.Concat(new[] { PadButton.LeftTrigger, PadButton.RightTrigger }).ToArray();
    private static readonly PadButton[] Cross = { PadButton.Up, PadButton.Down, PadButton.Left, PadButton.Right };

    private readonly Window _window;
    private readonly Dictionary<PadButton, Key> _pressed = new();
    private readonly HashSet<PadButton> _down = new();
    private readonly StickSteps _steps = new();
    private readonly StickSteps _crossSteps = new();
    private PadContext? _announced;
    private bool _walking;
    private int _device;

    public GamepadService(Window window) => _window = window;

    /// <summary>Vrai si le joueur s'est servi de la manette en dernier : les aides nomment alors ses boutons.</summary>
    public bool Active { get; private set; }

    public PadContext Context { get; private set; } = PadContext.Menu;

    public PadFamily Family { get; private set; }

    /// <summary>Stick droit : la vue tourne (X) et se penche (Y).</summary>
    public Vector2 Look { get; private set; }

    /// <summary>Stick gauche dans une fenêtre : fait glisser la carte tenue en main.</summary>
    public Vector2 Slide { get; private set; }

    /// <summary>La scène dit ce que fait le joueur ; à répéter à chaque image.</summary>
    public void Announce(PadContext context) => _announced = context;

    public void Initialize()
    {
        // Godot associe déjà la manette à ses propres menus : on l'enlève, sinon chaque pas compterait double.
        foreach (StringName action in InputMap.GetActions().Where(a => a.ToString().StartsWith("ui_", System.StringComparison.Ordinal)))
        {
            foreach (InputEvent used in InputMap.ActionGetEvents(action).Where(e => e is InputEventJoypadButton or InputEventJoypadMotion).ToList())
            {
                InputMap.ActionEraseEvent(action, used);
            }
        }

        _window.WindowInput += OnAnyInput;
        // Développement : les aides de la manette, sans en avoir une.
        if (OS.GetCmdlineUserArgs().Contains("--pad"))
        {
            Wake();
        }
    }

    public void Shutdown() => _window.WindowInput -= OnAnyInput;

    public void Update(double delta)
    {
        PadContext context = _announced ?? PadContext.Menu;
        _announced = null;
        bool listening = DisplayServer.GetName() == "headless" || _window.HasFocus();
        foreach (PadButton button in All)
        {
            bool down = listening && IsDown(button);
            if (down && _down.Add(button))
            {
                Wake();
                Context = context;
                Press(button);
            }
            else if (!down && _down.Remove(button))
            {
                ReleaseKey(button);
            }
        }

        Context = context;
        Vector2 stick = listening ? Stick(JoyAxis.LeftX, JoyAxis.LeftY) : Vector2.Zero;
        Look = listening ? Stick(JoyAxis.RightX, JoyAxis.RightY) : Vector2.Zero;
        Slide = context == PadContext.Menu ? stick : Vector2.Zero;
        if (stick != Vector2.Zero || Look != Vector2.Zero)
        {
            Wake();
        }

        Walk(context == PadContext.Walk ? stick : Vector2.Zero);
        // En marchant, le stick mène le héros ; ailleurs, il vaut les flèches.
        Step(_steps, context is PadContext.Walk or PadContext.Defend ? Vector2.Zero : stick, delta);
        // La croix se répète aussi quand on la garde enfoncée. Son premier pas est déjà parti avec le bouton.
        PadButton? held = context is PadContext.Walk or PadContext.Defend ? null : Cross.Where(_down.Contains).Select(b => (PadButton?)b).FirstOrDefault();
        Step(_crossSteps, held is { } towards ? Direction(towards) : Vector2.Zero, delta, onlyRepeats: true);
        if (context == PadContext.Menu && Mathf.Abs(Look.Y) > DeadZone)
        {
            Scroll(Look.Y * (float)delta);
        }
    }

    /// <summary>Nom du bouton qui remplace une commande du clavier ; null si la manette ne l'a pas.</summary>
    public string? NameOf(string action)
    {
        (PadContext context, PadOrder order)? role = action switch
        {
            InputActions.Interact => (PadContext.Walk, PadOrder.Interact),
            InputActions.Sprint => (PadContext.Walk, PadOrder.Sprint),
            InputActions.Crouch => (PadContext.Walk, PadOrder.Crouch),
            InputActions.Jump => (PadContext.Walk, PadOrder.Jump),
            InputActions.Mount => (PadContext.Walk, PadOrder.Mount),
            InputActions.Bag => (PadContext.Walk, PadOrder.Bag),
            InputActions.Deck => (PadContext.Walk, PadOrder.Deck),
            InputActions.Trades => (PadContext.Walk, PadOrder.Trades),
            InputActions.Journal => (PadContext.Walk, PadOrder.Journal),
            InputActions.WorldMap => (PadContext.Walk, PadOrder.WorldMap),
            InputActions.Career => (PadContext.Walk, PadOrder.Career),
            InputActions.Bestiary => (PadContext.Walk, PadOrder.Bestiary),
            InputActions.Meditate => (PadContext.Walk, PadOrder.Meditate),
            InputActions.HeroPanel => (PadContext.Walk, PadOrder.HeroPanel),
            InputActions.SwapWeapon => (PadContext.Fight, PadOrder.SwapWeapon),
            InputActions.SortBag => (PadContext.Menu, PadOrder.SortBag),
            InputActions.StackPiles => (PadContext.Menu, PadOrder.StackPiles),
            InputActions.SplitPile => (PadContext.Menu, PadOrder.SplitPile),
            InputActions.EndTurn => (PadContext.Fight, PadOrder.EndTurn),
            InputActions.CombatSpeed => (PadContext.Fight, PadOrder.CombatSpeed),
            InputActions.React => (PadContext.Defend, PadOrder.Parry),
            InputActions.Dodge => (PadContext.Defend, PadOrder.Dodge),
            InputActions.Cancel => (PadContext.Menu, PadOrder.Back),
            _ => null,
        };
        return role is { } r ? NameOf(r.context, r.order) : null;
    }

    public string NameOf(PadContext context, PadOrder order)
        => PadMap.ButtonFor(context, order) is { } button ? PadMap.NameOf(button, Family) : string.Empty;

    /// <summary>Secousse dans les mains ; rien si le joueur a coupé les tremblements.</summary>
    public void Rumble(float strength, float seconds)
    {
        if (Active && Game.Instance.Settings.ScreenShake > 0f)
        {
            Input.StartJoyVibration(_device, Mathf.Clamp(strength * 0.6f, 0f, 1f), Mathf.Clamp(strength, 0f, 1f), seconds);
        }
    }

    private bool IsDown(PadButton button) => button switch
    {
        PadButton.LeftTrigger => Input.GetJoyAxis(_device, JoyAxis.TriggerLeft) > TriggerPoint,
        PadButton.RightTrigger => Input.GetJoyAxis(_device, JoyAxis.TriggerRight) > TriggerPoint,
        _ => Input.IsJoyButtonPressed(_device, Buttons[button]),
    };

    private Vector2 Stick(JoyAxis x, JoyAxis y)
    {
        var raw = new Vector2(Input.GetJoyAxis(_device, x), Input.GetJoyAxis(_device, y));
        float length = raw.Length();
        // On repart de zéro au bord de la zone morte : le premier pas est lent, pas brusque.
        return length < DeadZone ? Vector2.Zero : raw / length * Mathf.Min(1f, (length - DeadZone) / (1f - DeadZone));
    }

    private void Press(PadButton button)
    {
        if (PadMap.OrderOf(Context, button, _down.Contains(PadButton.LeftTrigger)) is not { } order)
        {
            return;
        }

        // Dans un champ de texte, « espace » écrirait un espace : on valide avec Entrée.
        Key key = order == PadOrder.Confirm && _window.GuiGetFocusOwner() is LineEdit ? Key.Enter : KeyOf(order);
        _pressed[button] = key;
        Send(key, pressed: true, echo: false);
    }

    private void ReleaseKey(PadButton button)
    {
        if (_pressed.Remove(button, out Key key) && !_pressed.ContainsValue(key))
        {
            Send(key, pressed: false, echo: false);
        }
    }

    private void Walk(Vector2 stick)
    {
        if (stick == Vector2.Zero && !_walking)
        {
            return;
        }

        _walking = stick != Vector2.Zero;
        Push(InputActions.MoveLeft, -stick.X);
        Push(InputActions.MoveRight, stick.X);
        Push(InputActions.MoveForward, -stick.Y);
        Push(InputActions.MoveBack, stick.Y);
    }

    private static void Push(string action, float strength)
    {
        if (strength > 0f)
        {
            Input.ActionPress(action, strength);
        }
        else
        {
            Input.ActionRelease(action);
        }
    }

    private static void Step(StickSteps steps, Vector2 stick, double delta, bool onlyRepeats = false)
    {
        (PadButton? step, bool repeat) = steps.Tick(stick.X, stick.Y, delta);
        if (step is { } towards && (repeat || !onlyRepeats))
        {
            Key key = KeyOf(PadMap.OrderOf(PadContext.Menu, towards)!.Value);
            Send(key, pressed: true, echo: repeat);
            if (!onlyRepeats)
            {
                Send(key, pressed: false, echo: false);
            }
        }
    }

    private static Vector2 Direction(PadButton towards) => towards switch
    {
        PadButton.Up => Vector2.Up,
        PadButton.Down => Vector2.Down,
        PadButton.Left => Vector2.Left,
        _ => Vector2.Right,
    };

    /// <summary>Fait défiler la page qui contient l'élément choisi, ou à défaut la première qui déborde.</summary>
    private void Scroll(float amount)
    {
        Node? at = _window.GuiGetFocusOwner();
        while (at is not null and not ScrollContainer)
        {
            at = at.GetParent();
        }

        if (at is ScrollContainer page)
        {
            page.ScrollVertical += Mathf.RoundToInt(amount * 900f);
        }
    }

    private static Key KeyOf(PadOrder order) => order switch
    {
        PadOrder.Confirm => Key.Space,
        PadOrder.Back => Key.Escape,
        PadOrder.Up => Key.Up,
        PadOrder.Down => Key.Down,
        PadOrder.Left => Key.Left,
        PadOrder.Right => Key.Right,
        PadOrder.PagePrevious => Key.Pageup,
        PadOrder.PageNext => Key.Pagedown,
        PadOrder.Zoom => Key.Home,
        PadOrder.Aim => Key.Enter,
        PadOrder.NextTarget => Key.Tab,
        PadOrder.Undo => Key.Backspace,
        PadOrder.OrderProtect => Key.F1,
        PadOrder.OrderFocus => Key.F2,
        PadOrder.OrderFallBack => Key.F3,
        PadOrder.Accept => Key.Key1,
        PadOrder.Refuse => Key.Key2,
        // Les commandes que le joueur a pu changer : la touche qu'il a choisie.
        PadOrder.Interact => InputActions.InteractKey,
        PadOrder.Sprint => Chosen(InputActions.Sprint),
        PadOrder.Crouch => Chosen(InputActions.Crouch),
        PadOrder.Jump => Chosen(InputActions.Jump),
        PadOrder.Mount => Chosen(InputActions.Mount),
        PadOrder.Bag => Chosen(InputActions.Bag),
        PadOrder.Deck => Chosen(InputActions.Deck),
        PadOrder.Trades => Chosen(InputActions.Trades),
        PadOrder.Journal => Chosen(InputActions.Journal),
        PadOrder.WorldMap => Chosen(InputActions.WorldMap),
        PadOrder.Career => Chosen(InputActions.Career),
        PadOrder.Bestiary => Chosen(InputActions.Bestiary),
        PadOrder.Meditate => Chosen(InputActions.Meditate),
        PadOrder.HeroPanel => Chosen(InputActions.HeroPanel),
        PadOrder.SwapWeapon => Chosen(InputActions.SwapWeapon),
        PadOrder.SortBag => Chosen(InputActions.SortBag),
        PadOrder.StackPiles => Chosen(InputActions.StackPiles),
        PadOrder.SplitPile => Chosen(InputActions.SplitPile),
        PadOrder.EndTurn => Chosen(InputActions.EndTurn),
        PadOrder.CombatSpeed => Chosen(InputActions.CombatSpeed),
        PadOrder.Parry => Chosen(InputActions.React),
        PadOrder.Dodge => Chosen(InputActions.Dodge),
        _ => Key.None,
    };

    private static Key Chosen(string action) => (Key)InputActions.Bindings[action];

    private static void Send(Key key, bool pressed, bool echo)
    {
        var press = new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = pressed, Echo = echo };
        press.SetMeta(Ours, true);
        Input.ParseInputEvent(press);
    }

    /// <summary>Le joueur prend la manette : les aides à l'écran changent, le curseur s'efface.</summary>
    private void Wake()
    {
        if (Active)
        {
            return;
        }

        Active = true;
        Family = PadMap.FamilyOf(Input.GetJoyName(_device));
        Input.MouseMode = Input.MouseModeEnum.Hidden;
        InputActions.Refresh();
    }

    private void OnAnyInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventJoypadButton or InputEventJoypadMotion)
        {
            // Plusieurs manettes branchées : celle dont on se sert.
            if (inputEvent is InputEventJoypadButton { Pressed: true })
            {
                _device = inputEvent.Device;
            }

            return;
        }

        bool byHand = inputEvent switch
        {
            InputEventKey { Pressed: true } key => !key.HasMeta(Ours),
            InputEventMouseButton { Pressed: true } => true,
            InputEventMouseMotion motion => motion.Relative.LengthSquared() > 9f,
            _ => false,
        };
        if (Active && byHand)
        {
            Active = false;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            InputActions.Refresh();
        }
    }
}
