using Godot;
using Isekai.Core;
using Isekai.Simulation.Controls;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.Cameras;

/// <summary>
/// Caméra du jeu, à deux régimes : en exploration, elle accompagne le héros de près, au ras du
/// paysage, et se tourne à la souris (<see cref="FreeLook"/>) ; en combat, elle prend de la hauteur
/// pour montrer toutes les cases. Zoom à la molette, mouvements adoucis.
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

    /// <summary>Les flèches déplacent la caméra (coupé en combat : elles y déplacent le curseur de case).</summary>
    public bool PanWithArrows { get; set; } = true;

    /// <summary>
    /// Remonte l'image (en fraction de la distance) pour dégager le bas de l'écran, occupé par
    /// la main de cartes en combat.
    /// </summary>
    public float ScreenLift { get; set; }

    /// <summary>
    /// Vue d'exploration : la caméra regarde le héros à hauteur d'épaule, avec l'inclinaison choisie
    /// par le joueur (clic droit ou molette enfoncée). Sinon, vue tactique réglée par le zoom.
    /// </summary>
    public bool FreeLook { get; set; }

    /// <summary>Hauteur du sol sous un point : la caméra ne passe jamais sous une colline.</summary>
    public System.Func<Vector3, float>? GroundHeight { get; set; }

    /// <summary>Un mur occupe-t-il ce point ? Le bras se raccourcit pour rester hors des maisons.</summary>
    public System.Func<Vector3, bool>? IsBlocked { get; set; }

    /// <summary>Ramène un point dans la pièce où l'on est (intérieur) ; <c>null</c> : dehors.</summary>
    public System.Func<Vector3, Vector3>? Confine { get; set; }

    private float _arm = 1f;

    /// <summary>Inclinaison en vue libre, en degrés (petit : on voit l'horizon).</summary>
    private const float MinLookPitch = 6f;

    /// <summary>Plus bas que l'horizon, la caméra ne descend plus : elle lève les yeux vers le ciel.</summary>
    private const float SkyPitch = -22f;
    private const float MaxLookPitch = 72f;
    private float _lookPitch = 19f;
    private float _pitch = 19f;
    private float _lift;
    private float _rise;

    /// <summary>Angle ajouté à la plongée, en degrés (combat : on doit voir toutes les cases).</summary>
    public float Tilt { get; set; }

    /// <summary>Une touche de marche encore tenue à l'entrée en combat ne doit pas emporter la caméra.</summary>
    public void IgnoreHeldKeys() => _waitForRelease = true;

    private bool _waitForRelease;
    private float _tilt;
    private float _screenLift;

    /// <summary>Rotation par touches permise (coupée dans un hameau, où E sert à interagir).</summary>
    public bool AllowRotation { get; set; } = true;

    /// <summary>La touche E sert à interagir (invite affichée) : elle ne tourne plus la caméra.</summary>
    public bool InteractKeyTaken { get; set; }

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
        ApplyZoom(1f);
        Camera.Attributes = _lens;
    }

    /// <summary>Change la distance de la caméra en douceur (vue large en exploration, serrée en combat).</summary>
    public void ZoomTo(float distance) => _targetDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);

    /// <summary>Secoue la caméra (0 à 1, s'additionne aux secousses en cours).</summary>
    public void AddTrauma(float amount)
    {
        _trauma.Add(amount);
        Game.Instance.Pad.Rumble(amount, 0.08f + (amount * 0.35f));
    }

    private float _punch;

    /// <summary>Coup critique : la vue bondit vers l'action, puis revient (0 à 1).</summary>
    public void Punch(float strength) => _punch = Mathf.Max(_punch, strength);

    /// <summary>Recentre doucement la caméra sur un point du sol.</summary>
    public void FocusOn(Vector3 point) => _targetPosition = point;

    /// <summary>
    /// Cadre un duel : les deux camps face à face à l'écran, le premier à gauche, le second à droite.
    /// </summary>
    public void Frame(Vector3 left, Vector3 right)
    {
        SnapTo((left + right) * 0.5f);
        Vector3 across = right - left;
        if (new Vector2(across.X, across.Z).LengthSquared() > 0.01f)
        {
            _targetYaw = Mathf.Atan2(-across.Z, across.X);
            Rotation = new Vector3(0f, _targetYaw, 0f);
        }
    }

    /// <summary>
    /// Gros plan (coup fatal) : la caméra plonge vers ce point, en temps réel même si le jeu est au
    /// ralenti. <see cref="EndCloseUp"/> lui rend le cadrage d'avant.
    /// </summary>
    public void CloseUp(Vector3 point, float distance)
    {
        _closeUp ??= (_targetPosition, _targetDistance, Tilt, ScreenLift);
        FollowTarget = null;
        _targetPosition = point;
        _targetDistance = distance;
        Tilt = -14f;
        ScreenLift = 0f;
    }

    public void EndCloseUp()
    {
        if (_closeUp is { } before)
        {
            (_targetPosition, _targetDistance, Tilt, ScreenLift) = before;
            _closeUp = null;
        }
    }

    private (Vector3 Position, float Distance, float Tilt, float Lift)? _closeUp;

    /// <summary>Incline le regard d'emblée, en degrés (négatif : vers le ciel).</summary>
    public void Gaze(float pitch) => _lookPitch = Mathf.Clamp(pitch, SkyPitch, MaxLookPitch);

    /// <summary>Remet l'orientation (radians) d'avant un cadrage.</summary>
    public void RestoreYaw(float yaw)
    {
        _targetYaw = yaw;
        Rotation = new Vector3(0f, yaw, 0f);
    }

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
        else if (AllowRotation && !(InteractKeyTaken && inputEvent.IsAction(InputActions.Interact)) && inputEvent.IsActionPressed(InputActions.CameraRotateRight))
        {
            _targetYaw -= Mathf.DegToRad(RotationStepDegrees);
        }
        else if (inputEvent is InputEventMouseMotion motion && (motion.ButtonMask & (FreeLook ? MouseButtonMask.Middle | MouseButtonMask.Right : MouseButtonMask.Middle)) != 0)
        {
            // Molette enfoncée (ou clic droit hors combat) : on regarde autour, à la main.
            _targetYaw -= motion.Relative.X * 0.006f;
            if (FreeLook)
            {
                _lookPitch = Mathf.Clamp(_lookPitch + motion.Relative.Y * 0.2f, SkyPitch, MaxLookPitch);
            }
        }
        else if (inputEvent is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Home })
        {
            // Près, moyen, loin, puis près de nouveau.
            _targetDistance = _targetDistance < 12f ? 18f : _targetDistance < 24f ? Mathf.Min(MaxDistance, 30f) : Mathf.Max(MinDistance, 9f);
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
        // Au ralenti du coup fatal, la caméra garde sa vitesse : c'est elle qui donne l'élan.
        float dt = (float)(_closeUp is null ? delta : System.Math.Min(delta / System.Math.Max(Engine.TimeScale, 0.02), 0.05));

        // Stick droit : on tourne autour du héros, et on lève ou baisse les yeux.
        Vector2 turn = AllowRotation || FreeLook ? Game.Instance.Pad.Look : Vector2.Zero;
        if (turn != Vector2.Zero && Game.Instance.Pad.Context != PadContext.Menu)
        {
            _targetYaw -= turn.X * 2.6f * dt;
            if (FreeLook)
            {
                _lookPitch = Mathf.Clamp(_lookPitch + (turn.Y * 60f * dt), SkyPitch, MaxLookPitch);
            }
        }

        // Déplacement relatif à l'orientation de la caméra : « avant » suit la direction regardée.
        Vector2 input = PanWithArrows ? Input.GetVector(InputActions.CameraLeft, InputActions.CameraRight, InputActions.CameraForward, InputActions.CameraBack) : Vector2.Zero;
        if (PanWithMoveKeys)
        {
            input = (input + Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack)).LimitLength();
        }

        if (_waitForRelease)
        {
            _waitForRelease = input != Vector2.Zero;
            input = Vector2.Zero;
        }

        if (input != Vector2.Zero && _closeUp is null)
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
        _tilt = Mathf.Lerp(_tilt, Tilt, t);
        _screenLift = Mathf.Lerp(_screenLift, ScreenLift, t);
        // En reculant, on prend aussi un peu de hauteur : de près le visage, de loin la contrée.
        float tactical = Mathf.Lerp(31f, 62f, Mathf.InverseLerp(MinDistance, MaxDistance, _distance)) + _tilt;
        float look = Mathf.Min(Mathf.Max(_lookPitch, MinLookPitch) + Mathf.Max(0f, _distance - 18f) * 0.45f, MaxLookPitch);
        _pitch = Mathf.Lerp(_pitch, FreeLook ? look : tactical, t);
        _rise = Mathf.Lerp(_rise, FreeLook && _closeUp is null ? Mathf.Max(0f, MinLookPitch - _lookPitch) : 0f, t);
        _lift = Mathf.Lerp(_lift, FreeLook ? 1.7f : 0f, t);
        ApplyZoom(t);
        ApplyShake();
        ApplyBackdrop(dt);
    }

    /// <summary>On parle à quelqu'un, on choisit : ce qui est loin derrière le héros s'efface dans le flou.</summary>
    public bool Backdrop { get; set; }

    private readonly CameraAttributesPractical _lens = new();
    private float _blur;

    private void ApplyBackdrop(float dt)
    {
        SettingsService settings = Game.Instance.Settings;
        bool wanted = (Backdrop || _closeUp is not null) && settings.SoftBackdrop && settings.Quality != GraphicsQuality.Light;
        _blur = Mathf.MoveToward(_blur, wanted ? 1f : 0f, dt * 3f);
        _lens.DofBlurFarEnabled = _blur > 0.01f;
        _lens.DofBlurAmount = 0.09f * _blur;
        _lens.DofBlurFarDistance = Camera.Position.Length() + 2.5f;
        _lens.DofBlurFarTransition = 7f;
    }

    /// <summary>Décale la vue selon la secousse en cours (décalages de l'objectif et roulis).</summary>
    private void ApplyShake()
    {
        ulong now = Time.GetTicksUsec();
        double realDelta = _lastShakeTicks == 0 ? 0 : (now - _lastShakeTicks) / 1_000_000.0;
        _lastShakeTicks = now;
        _trauma.Decay(realDelta);
        _punch = Mathf.MoveToward(_punch, 0f, (float)realDelta * 3.2f);

        float shake = _trauma.Shake;
        if (shake <= 0f)
        {
            Camera.HOffset = 0f;
            Camera.VOffset = -_screenLift * _distance;
            return;
        }

        float time = now / 1_000_000f;
        float scale = MaxShakeOffset * shake * (_distance / 18f);
        Camera.HOffset = _shakeNoise.GetNoise2D(time * 14f, 0f) * scale;
        Camera.VOffset = _shakeNoise.GetNoise2D(0f, time * 14f) * scale - _screenLift * _distance;
        Camera.Rotation = new Vector3(Camera.Rotation.X, 0f, Mathf.DegToRad(MaxShakeRollDegrees) * shake * _shakeNoise.GetNoise2D(time * 14f, 50f));
    }

    /// <summary>Place la caméra au bout de son bras, au-dessus du relief.</summary>
    private void ApplyZoom(float t)
    {
        float pitch = Mathf.DegToRad(_pitch);
        Vector3 Arm(float share) => new(0f, _lift + Mathf.Sin(pitch) * _distance * share, Mathf.Cos(pitch) * _distance * share);

        // Dans une maison, on ne verrait que son plafond : on se rapproche du héros jusqu'à en sortir.
        float share = 1f;
        while (FreeLook && IsBlocked is not null && share > 0.25f && IsBlocked(ToGlobal(Arm(share))))
        {
            share -= 0.05f;
        }

        _arm = Mathf.Lerp(_arm, share, share < _arm ? Mathf.Min(1f, t * 2f) : t * 0.5f);
        Vector3 arm = Arm(_arm);
        if (FreeLook && GroundHeight is not null)
        {
            float floor = GroundHeight(ToGlobal(arm)) + 0.7f - GlobalPosition.Y;
            arm.Y = Mathf.Max(arm.Y, floor);
        }

        if (FreeLook && Confine is not null)
        {
            // Dos au mur, le bras est au plus court : on glisse le long du mur plutôt que de le traverser.
            arm = ToLocal(Confine(ToGlobal(arm)));
        }

        Camera.Position = arm * (1f - (0.13f * _punch * _punch));
        // Si une colline (ou un mur) a déplacé la caméra, elle regarde quand même le héros.
        Camera.Rotation = new Vector3(Mathf.DegToRad(_rise) - Mathf.Atan2(arm.Y - _lift, new Vector2(arm.X, arm.Z).Length()), Mathf.Atan2(arm.X, arm.Z), 0f);
    }
}
