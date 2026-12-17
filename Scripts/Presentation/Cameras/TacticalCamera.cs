using Godot;
using Isekai.Core;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.Cameras;

/// <summary>
/// Caméra tactique vue de dessus, inspirée de For the King / Dofus : déplacement au clavier,
/// rotation par pas, zoom à la molette, avec un mouvement adouci.
/// </summary>
/// <remarks>
/// Structure attendue : ce nœud est un pivot posé au sol, et la caméra est son enfant
/// (<see cref="Camera"/>). Le pivot se déplace et tourne ; la caméra recule et s'incline
/// selon le zoom. Les valeurs « cibles » changent immédiatement avec les entrées, et les valeurs
/// affichées les rejoignent progressivement (interpolation exponentielle, indépendante du framerate).
/// </remarks>
public partial class TacticalCamera : Node3D
{
    [Export]
    public Camera3D Camera { get; set; } = null!;

    /// <summary>Vitesse de déplacement, en mètres par seconde au zoom moyen.</summary>
    [Export]
    public float PanSpeed { get; set; } = 14f;

    /// <summary>Angle d'une rotation par appui, en degrés (60° = un côté d'hexagone).</summary>
    [Export]
    public float RotationStepDegrees { get; set; } = 60f;

    [Export]
    public float MinDistance { get; set; } = 6f;

    [Export]
    public float MaxDistance { get; set; } = 40f;

    /// <summary>Plus la valeur est grande, plus la caméra rejoint vite sa cible.</summary>
    [Export]
    public float Smoothing { get; set; } = 10f;

    /// <summary>
    /// Unité suivie par la caméra (le héros en exploration). Un déplacement manuel au clavier
    /// suspend le suivi, jusqu'à ce que le jeu redonne une cible.
    /// </summary>
    public Node3D? FollowTarget { get; set; }

    /// <summary>
    /// Les touches ZQSD déplacent aussi la caméra (en combat). En exploration, elles déplacent
    /// le héros : seules les flèches bougent alors la caméra.
    /// </summary>
    public bool PanWithMoveKeys { get; set; }

    /// <summary>Rotation par touches permise (coupée dans un hameau, où E sert à interagir).</summary>
    public bool AllowRotation { get; set; } = true;

    /// <summary>Orientation horizontale de la caméra (radians), pour les déplacements relatifs à la vue.</summary>
    public float Yaw => Rotation.Y;

    /// <summary>Décalage maximal de la caméra lors d'une secousse, en mètres (au zoom moyen).</summary>
    [Export]
    public float MaxShakeOffset { get; set; } = 0.45f;

    /// <summary>Roulis maximal lors d'une secousse, en degrés.</summary>
    [Export]
    public float MaxShakeRollDegrees { get; set; } = 2.5f;

    // Secousse (§4.1) : bruit lisse plutôt que valeurs au hasard, pour un tremblement « organique ».
    // Le temps utilisé est le temps réel : la secousse continue pendant l'arrêt sur image.
    private readonly Trauma _trauma = new();
    private readonly FastNoiseLite _shakeNoise = new() { Frequency = 1f };
    private ulong _lastShakeTicks;

    private Vector3 _targetPosition;
    private float _targetYaw;
    private float _targetDistance = 18f;
    private float _distance = 18f;

    public override void _Ready()
    {
        _targetPosition = Position;
        _targetYaw = Rotation.Y;
        ApplyZoom();
    }

    /// <summary>Change la distance de la caméra en douceur (vue large en exploration, serrée en combat).</summary>
    public void ZoomTo(float distance) => _targetDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);

    /// <summary>Secoue la caméra (0 à 1, s'additionne aux secousses en cours).</summary>
    public void AddTrauma(float amount) => _trauma.Add(amount);

    /// <summary>Recentre doucement la caméra sur un point du sol.</summary>
    public void FocusOn(Vector3 point) => _targetPosition = new Vector3(point.X, Position.Y, point.Z);

    /// <summary>Place la caméra immédiatement sur un point (sans transition).</summary>
    public void SnapTo(Vector3 point)
    {
        FocusOn(point);
        Position = _targetPosition;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (AllowRotation && inputEvent.IsActionPressed(InputActions.CameraRotateLeft))
        {
            _targetYaw += Mathf.DegToRad(RotationStepDegrees);
        }
        else if (AllowRotation && inputEvent.IsActionPressed(InputActions.CameraRotateRight))
        {
            _targetYaw -= Mathf.DegToRad(RotationStepDegrees);
        }
        else if (inputEvent is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp)
            {
                _targetDistance = Mathf.Max(MinDistance, _targetDistance * 0.9f);
            }
            else if (mouse.ButtonIndex == MouseButton.WheelDown)
            {
                _targetDistance = Mathf.Min(MaxDistance, _targetDistance * 1.1f);
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Déplacement relatif à l'orientation de la caméra : « avant » suit la direction regardée.
        Vector2 input = Input.GetVector(InputActions.CameraLeft, InputActions.CameraRight, InputActions.CameraForward, InputActions.CameraBack);
        if (PanWithMoveKeys)
        {
            input = (input + Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack)).LimitLength();
        }
        if (input != Vector2.Zero)
        {
            FollowTarget = null;
            Vector3 move = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, _targetYaw);
            // On va plus vite quand on est dézoomé, pour garder la même sensation à l'écran.
            float zoomFactor = _targetDistance / 18f;
            _targetPosition += move * PanSpeed * zoomFactor * dt;
        }
        else if (FollowTarget is not null && IsInstanceValid(FollowTarget))
        {
            FocusOn(FollowTarget.GlobalPosition);
        }

        // Interpolation exponentielle : 1 - e^(-k·dt) donne le même rendu quel que soit le framerate.
        float t = 1f - Mathf.Exp(-Smoothing * dt);
        Position = Position.Lerp(_targetPosition, t);
        Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, _targetYaw, t), 0f);
        _distance = Mathf.Lerp(_distance, _targetDistance, t);
        ApplyZoom();
        ApplyShake();
    }

    /// <summary>Décale la vue selon la secousse en cours (décalages de l'objectif et roulis).</summary>
    private void ApplyShake()
    {
        ulong now = Time.GetTicksUsec();
        double realDelta = _lastShakeTicks == 0 ? 0 : (now - _lastShakeTicks) / 1_000_000.0;
        _lastShakeTicks = now;
        _trauma.Decay(realDelta);

        float shake = _trauma.Shake;
        if (shake <= 0f)
        {
            Camera.HOffset = 0f;
            Camera.VOffset = 0f;
            return;
        }

        float time = now / 1_000_000f;
        float scale = MaxShakeOffset * shake * (_distance / 18f);
        Camera.HOffset = _shakeNoise.GetNoise2D(time * 14f, 0f) * scale;
        Camera.VOffset = _shakeNoise.GetNoise2D(0f, time * 14f) * scale;
        Camera.Rotation = new Vector3(Camera.Rotation.X, 0f, Mathf.DegToRad(MaxShakeRollDegrees) * shake * _shakeNoise.GetNoise2D(time * 14f, 50f));
    }

    /// <summary>Place la caméra : plus on dézoome, plus elle recule et plus elle regarde vers le bas.</summary>
    private void ApplyZoom()
    {
        float zoom01 = Mathf.InverseLerp(MinDistance, MaxDistance, _distance);
        float pitch = Mathf.DegToRad(Mathf.Lerp(40f, 65f, zoom01));
        Camera.Position = new Vector3(0f, Mathf.Sin(pitch) * _distance, Mathf.Cos(pitch) * _distance);
        Camera.Rotation = new Vector3(-pitch, 0f, 0f);
    }
}
