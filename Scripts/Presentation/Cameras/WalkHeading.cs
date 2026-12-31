using Godot;

namespace Isekai.Presentation.Cameras;

/// <summary>Où va le héros quand on tient une touche, selon la caméra ; la même règle dans la nature et dans les rues.</summary>
public sealed class WalkHeading
{
    /// <summary>Marcher vers la caméra : rien ; depuis peu ; la caméra repasse derrière ; elle y est ; le joueur n'en veut pas.</summary>
    private enum Backing { None, Started, Turning, Ahead, Refused }

    /// <summary>Le temps de reculer d'un pas ou de regarder le visage du héros, sans que la caméra s'en mêle.</summary>
    private const double BackingDelay = 1.3;

    private Backing _backing;
    private double _backingSince;
    private Vector3 _backingWay;

    /// <summary>
    /// Direction voulue au clavier ou au stick. À force de marcher vers la caméra, on ne voit plus où l'on va : elle repasse derrière,
    /// et le héros garde son cap tant qu'on ne lâche pas la touche. La tenir à la souris ou au stick l'en empêche.
    /// </summary>
    /// <param name="input">Touches ou stick.</param>
    /// <param name="rig">La caméra.</param>
    /// <param name="time">Heure du jeu, en secondes.</param>
    public Vector3 Read(Vector2 input, TacticalCamera rig, double time)
    {
        Vector3 Way(float x, float y) => new Vector3(x, 0f, y).Rotated(Vector3.Up, rig.Yaw);
        bool back = input.Y > 0.3f && Mathf.Abs(input.X) < input.Y * 0.4f;
        if (_backing is Backing.Ahead && input.Y > 0.1f)
        {
            // La même touche, la même direction : « vers moi » est devenu « tout droit ».
            return Way(Mathf.Abs(input.X) < 0.4f * input.Y ? 0f : input.X, -input.Y);
        }

        if (!back)
        {
            rig.StopSweep();
            _backing = Backing.None;
            return Way(input.X, input.Y);
        }

        if (rig.IsHeld)
        {
            rig.StopSweep();
            _backing = Backing.Refused;
        }

        switch (_backing)
        {
            case Backing.None:
                _backing = Backing.Started;
                _backingSince = time;
                break;
            case Backing.Started when time - _backingSince > BackingDelay:
                _backing = Backing.Turning;
                _backingWay = Way(input.X, input.Y);
                rig.SweepTo(Mathf.Atan2(-_backingWay.X, -_backingWay.Z));
                break;
            case Backing.Turning when !rig.IsSweeping:
                _backing = Backing.Ahead;
                break;
        }

        return _backing == Backing.Turning ? _backingWay : Way(input.X, input.Y);
    }

    /// <summary>La touche est lâchée : la caméra s'arrête avec le héros.</summary>
    public void Release(TacticalCamera rig)
    {
        if (_backing == Backing.Turning)
        {
            rig.StopSweep();
        }

        _backing = Backing.None;
    }
}
