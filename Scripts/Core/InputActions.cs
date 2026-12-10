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
    public const string CameraForward = "camera_forward";
    public const string CameraBack = "camera_back";
    public const string CameraLeft = "camera_left";
    public const string CameraRight = "camera_right";
    public const string CameraRotateLeft = "camera_rotate_left";
    public const string CameraRotateRight = "camera_rotate_right";
    public const string Cancel = "cancel";
    public const string EndTurn = "end_turn";

    /// <summary>Crée les actions manquantes avec leurs touches par défaut.</summary>
    public static void RegisterDefaults()
    {
        AddKeyAction(CameraForward, Key.W, Key.Up);
        AddKeyAction(CameraBack, Key.S, Key.Down);
        AddKeyAction(CameraLeft, Key.A, Key.Left);
        AddKeyAction(CameraRight, Key.D, Key.Right);
        AddKeyAction(CameraRotateLeft, Key.Q);
        AddKeyAction(CameraRotateRight, Key.E);
        AddKeyAction(Cancel, Key.Escape);
        AddKeyAction(EndTurn, Key.Space);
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
