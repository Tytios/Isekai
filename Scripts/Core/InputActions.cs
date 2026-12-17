using Godot;

namespace Isekai.Core;

/// <summary>
/// Noms des actions d'entrée du jeu et leurs touches par défaut.
/// </summary>
/// <remarks>
/// <para>
/// Les actions sont déclarées en code plutôt que dans les réglages du projet : elles sont lisibles
/// ici, versionnées proprement, et serviront de base au futur écran de réassignation des touches.
/// </para>
/// <para>
/// Les touches utilisent la position PHYSIQUE (<see cref="InputEventKey.PhysicalKeycode"/>) :
/// sur un clavier AZERTY, « déplacer vers l'avant » est donc la touche Z, et sur QWERTY la touche W,
/// sans rien configurer.
/// </para>
/// </remarks>
public static class InputActions
{
    public const string MoveForward = "move_forward";
    public const string MoveBack = "move_back";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string CameraForward = "camera_forward";
    public const string CameraBack = "camera_back";
    public const string CameraLeft = "camera_left";
    public const string CameraRight = "camera_right";
    public const string CameraRotateLeft = "camera_rotate_left";
    public const string CameraRotateRight = "camera_rotate_right";
    public const string Cancel = "cancel";
    public const string EndTurn = "end_turn";
    public const string Bag = "bag";
    public const string CombatSpeed = "combat_speed";
    public const string Deck = "deck";
    public const string React = "react";
    public const string Interact = "interact";

    /// <summary>Crée les actions manquantes avec leurs touches par défaut.</summary>
    public static void RegisterDefaults()
    {
        // ZQSD (WASD en QWERTY) : déplacer le héros en exploration, la caméra en combat.
        AddKeyAction(MoveForward, Key.W);
        AddKeyAction(MoveBack, Key.S);
        AddKeyAction(MoveLeft, Key.A);
        AddKeyAction(MoveRight, Key.D);

        // Flèches : déplacer la caméra, partout.
        AddKeyAction(CameraForward, Key.Up);
        AddKeyAction(CameraBack, Key.Down);
        AddKeyAction(CameraLeft, Key.Left);
        AddKeyAction(CameraRight, Key.Right);
        AddKeyAction(CameraRotateLeft, Key.Q);
        AddKeyAction(CameraRotateRight, Key.E);
        AddKeyAction(Cancel, Key.Escape);
        AddKeyAction(EndTurn, Key.Space);

        // I (ou Tab) : ouvrir le sac en exploration (consommables, kit de campement).
        AddKeyAction(Bag, Key.I, Key.Tab);

        // V : combat rapide (accélère les animations, §4.1).
        AddKeyAction(CombatSpeed, Key.V);

        // C : consulter son deck et l'XP de ses cartes (§7.12).
        AddKeyAction(Deck, Key.C);

        // Espace (ou F) : parer au moment de l'impact pendant une attaque ennemie (§7.11).
        AddKeyAction(React, Key.Space, Key.F);

        // E (ou Entrée) : interagir dans un hameau (§11.1). La rotation de caméra sur E y est coupée.
        AddKeyAction(Interact, Key.E, Key.Enter);
    }

    private static void AddKeyAction(string action, params Key[] physicalKeys)
    {
        if (InputMap.HasAction(action))
        {
            return;
        }

        InputMap.AddAction(action);
        foreach (Key key in physicalKeys)
        {
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }
    }
}
