using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Controls;

/// <summary>Boutons d'une manette, nommés d'après leur place (disposition Xbox).</summary>
public enum PadButton
{
    A,
    B,
    X,
    Y,
    LeftShoulder,
    RightShoulder,
    LeftTrigger,
    RightTrigger,
    LeftStick,
    RightStick,
    Start,
    Select,
    Up,
    Down,
    Left,
    Right,
}

/// <summary>Ce que le joueur est en train de faire : un même bouton n'y a pas le même rôle.</summary>
public enum PadContext
{
    /// <summary>Une fenêtre, l'accueil, la carte en main, le tableau : on choisit, on valide, on sort.</summary>
    Menu,

    /// <summary>Le héros marche.</summary>
    Walk,

    /// <summary>On compose son tour.</summary>
    Fight,

    /// <summary>Avant le combat, quelqu'un propose son aide.</summary>
    Offer,

    /// <summary>Un coup arrive : parer ou esquiver.</summary>
    Defend,
}

/// <summary>
/// Ce que demande un bouton. Le jeu entier se joue déjà au clavier : la manette n'est qu'une autre
/// façon d'appuyer sur ces touches, et rien d'autre n'a besoin de la connaître.
/// </summary>
public enum PadOrder
{
    Confirm,
    Back,
    Up,
    Down,
    Left,
    Right,
    PagePrevious,
    PageNext,
    Interact,
    Sprint,
    Crouch,
    Mount,
    Bag,
    Deck,
    Trades,
    Journal,
    WorldMap,
    Career,
    Bestiary,
    Meditate,
    HeroPanel,
    Jump,
    SwapWeapon,
    Zoom,
    Aim,
    NextTarget,
    Undo,
    EndTurn,
    CombatSpeed,
    OrderProtect,
    OrderFocus,
    OrderFallBack,
    Parry,
    Dodge,
    Accept,
    Refuse,
    SortBag,
    StackPiles,
    SplitPile,
}

/// <summary>Famille de manette : elle ne change que les noms écrits à l'écran.</summary>
public enum PadFamily
{
    Xbox,
    PlayStation,
    Nintendo,
}

/// <summary>Rôle de chaque bouton selon la situation, et son nom à l'écran.</summary>
public static class PadMap
{
    private static readonly Dictionary<PadButton, PadOrder> Common = new()
    {
        [PadButton.Up] = PadOrder.Up,
        [PadButton.Down] = PadOrder.Down,
        [PadButton.Left] = PadOrder.Left,
        [PadButton.Right] = PadOrder.Right,
        [PadButton.Start] = PadOrder.Back,
        [PadButton.LeftShoulder] = PadOrder.PagePrevious,
        [PadButton.RightShoulder] = PadOrder.PageNext,
    };

    private static readonly Dictionary<PadContext, Dictionary<PadButton, PadOrder>> Roles = new()
    {
        [PadContext.Menu] = new(Common)
        {
            [PadButton.A] = PadOrder.Confirm,
            [PadButton.B] = PadOrder.Back,
            // Le sac ouvert ; ces touches ne font rien ailleurs.
            [PadButton.X] = PadOrder.SplitPile,
            [PadButton.Y] = PadOrder.SortBag,
            [PadButton.LeftTrigger] = PadOrder.StackPiles,
        },
        [PadContext.Walk] = new()
        {
            [PadButton.A] = PadOrder.Interact,
            [PadButton.B] = PadOrder.Jump,
            [PadButton.X] = PadOrder.Deck,
            [PadButton.Y] = PadOrder.Bag,
            [PadButton.LeftShoulder] = PadOrder.Journal,
            [PadButton.RightShoulder] = PadOrder.Trades,
            [PadButton.LeftTrigger] = PadOrder.Mount,
            [PadButton.RightTrigger] = PadOrder.Sprint,
            // L'arme se change dans le sac, ou en combat : ce bouton-là sert à se faire petit.
            [PadButton.LeftStick] = PadOrder.Crouch,
            [PadButton.RightStick] = PadOrder.Zoom,
            [PadButton.Start] = PadOrder.Back,
            [PadButton.Select] = PadOrder.WorldMap,
            [PadButton.Up] = PadOrder.Career,
            [PadButton.Left] = PadOrder.Bestiary,
            [PadButton.Down] = PadOrder.Meditate,
            [PadButton.Right] = PadOrder.HeroPanel,
        },
        [PadContext.Fight] = new(Common)
        {
            [PadButton.A] = PadOrder.Aim,
            [PadButton.B] = PadOrder.Undo,
            [PadButton.X] = PadOrder.Deck,
            [PadButton.Y] = PadOrder.EndTurn,
            [PadButton.RightTrigger] = PadOrder.NextTarget,
            [PadButton.LeftStick] = PadOrder.SwapWeapon,
            [PadButton.RightStick] = PadOrder.Zoom,
            [PadButton.Select] = PadOrder.CombatSpeed,
        },
        [PadContext.Offer] = new(Common)
        {
            [PadButton.A] = PadOrder.Aim,
            [PadButton.X] = PadOrder.Accept,
            [PadButton.B] = PadOrder.Refuse,
            [PadButton.Y] = PadOrder.EndTurn,
            [PadButton.RightStick] = PadOrder.Zoom,
        },
        [PadContext.Defend] = new()
        {
            [PadButton.A] = PadOrder.Parry,
            [PadButton.X] = PadOrder.Parry,
            [PadButton.B] = PadOrder.Dodge,
        },
    };

    // Gâchette gauche tenue en combat : la croix donne les ordres aux alliés.
    private static readonly Dictionary<PadButton, PadOrder> Orders = new()
    {
        [PadButton.Left] = PadOrder.OrderProtect,
        [PadButton.Up] = PadOrder.OrderFocus,
        [PadButton.Right] = PadOrder.OrderFallBack,
    };

    public static PadOrder? OrderOf(PadContext context, PadButton button, bool leftTrigger = false)
        => leftTrigger && context == PadContext.Fight && Orders.TryGetValue(button, out PadOrder spoken) ? spoken
            : Roles[context].TryGetValue(button, out PadOrder order) ? order
            : null;

    /// <summary>Bouton qui donne cet ordre, pour les aides à l'écran.</summary>
    public static PadButton? ButtonFor(PadContext context, PadOrder order)
    {
        foreach ((PadButton button, PadOrder given) in Roles[context])
        {
            if (given == order)
            {
                return button;
            }
        }

        return null;
    }

    /// <summary>Nom écrit sur la manette du joueur.</summary>
    public static string NameOf(PadButton button, PadFamily family) => button switch
    {
        PadButton.A => family switch { PadFamily.PlayStation => "CROIX", PadFamily.Nintendo => "B", _ => "A" },
        PadButton.B => family switch { PadFamily.PlayStation => "ROND", PadFamily.Nintendo => "A", _ => "B" },
        PadButton.X => family switch { PadFamily.PlayStation => "CARRÉ", PadFamily.Nintendo => "Y", _ => "X" },
        PadButton.Y => family switch { PadFamily.PlayStation => "TRIANGLE", PadFamily.Nintendo => "X", _ => "Y" },
        PadButton.LeftShoulder => family switch { PadFamily.PlayStation => "L1", PadFamily.Nintendo => "L", _ => "LB" },
        PadButton.RightShoulder => family switch { PadFamily.PlayStation => "R1", PadFamily.Nintendo => "R", _ => "RB" },
        PadButton.LeftTrigger => family switch { PadFamily.PlayStation => "L2", PadFamily.Nintendo => "ZL", _ => "LT" },
        PadButton.RightTrigger => family switch { PadFamily.PlayStation => "R2", PadFamily.Nintendo => "ZR", _ => "RT" },
        PadButton.LeftStick => "STICK GAUCHE",
        PadButton.RightStick => "STICK DROIT",
        PadButton.Start => family switch { PadFamily.PlayStation => "OPTIONS", PadFamily.Nintendo => "+", _ => "MENU" },
        PadButton.Select => family switch { PadFamily.PlayStation => "PAVÉ", PadFamily.Nintendo => "−", _ => "VUE" },
        PadButton.Up => "FLÈCHE HAUT",
        PadButton.Down => "FLÈCHE BAS",
        PadButton.Left => "FLÈCHE GAUCHE",
        _ => "FLÈCHE DROITE",
    };

    public static PadFamily FamilyOf(string device)
    {
        bool Has(params string[] words) => Array.Exists(words, w => device.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Has("PS3", "PS4", "PS5", "DualShock", "DualSense", "PlayStation", "Sony") ? PadFamily.PlayStation
            : Has("Nintendo", "Switch", "Joy-Con") ? PadFamily.Nintendo
            : PadFamily.Xbox;
    }
}

/// <summary>
/// Un stick qui sert de flèches : un pas quand on le pousse, puis d'autres si on le garde poussé. Il
/// faut le relâcher franchement pour repartir, sinon un stick usé ferait trembler le choix.
/// </summary>
public sealed class StickSteps
{
    public const float Push = 0.6f;
    public const float Release = 0.35f;
    public const double FirstDelay = 0.38;
    public const double NextDelay = 0.13;

    private double _wait;

    /// <summary>Direction tenue (ou rien).</summary>
    public PadButton? Held { get; private set; }

    /// <returns>Le pas à faire à cet instant ; « Repeat » : la direction n'a pas changé.</returns>
    public (PadButton? Step, bool Repeat) Tick(float x, float y, double delta)
    {
        float strength = Math.Max(Math.Abs(x), Math.Abs(y));
        PadButton towards = Math.Abs(x) > Math.Abs(y)
            ? (x > 0f ? PadButton.Right : PadButton.Left)
            : (y > 0f ? PadButton.Down : PadButton.Up);
        if (strength < (Held is null ? Push : Release))
        {
            Held = null;
            return (null, false);
        }

        if (Held != towards)
        {
            // En diagonale, on ne saute pas d'une direction à l'autre au moindre frémissement.
            float kept = Held switch { PadButton.Right => x, PadButton.Left => -x, PadButton.Down => y, PadButton.Up => -y, _ => 0f };
            if (Held is null || strength > kept + 0.2f)
            {
                Held = towards;
                _wait = FirstDelay;
                return (towards, false);
            }
        }

        _wait -= delta;
        if (_wait > 0)
        {
            return (null, false);
        }

        _wait = NextDelay;
        return (Held, true);
    }
}
