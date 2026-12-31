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

    /// <summary>
    /// Vue d'épaule, pour les lieux étroits : tout près du héros, un peu de côté, et jamais de l'autre côté d'un mur.
    /// </summary>
    public bool Shoulder { get; set; }

    private const float ShoulderNear = 2.6f;
    private const float ShoulderFar = 5.6f;
    private const float ShoulderSide = 0.55f;
    private float _side;

    private float Nearest => Shoulder && FreeLook ? ShoulderNear : MinDistance;
    private float Farthest => !FreeLook ? MaxDistance : Shoulder ? ShoulderFar : MaxLookDistance;

    /// <summary>Le joueur tient la caméra : clic maintenu, ou stick poussé.</summary>
    public bool IsHeld => Input.IsMouseButtonPressed(MouseButton.Right) || Input.IsMouseButtonPressed(MouseButton.Middle) || Game.Instance.Pad.Look != Vector2.Zero;

    private float? _sweep;

    /// <summary>La caméra est-elle en train de repasser derrière le héros ?</summary>
    public bool IsSweeping => _sweep is not null;

    /// <summary>Tourne sans hâte jusqu'à cette orientation (radians) ; le joueur garde la main.</summary>
    public void SweepTo(float yaw) => _sweep = yaw;

    public void StopSweep() => _sweep = null;

    private float _arm = 1f;

    /// <summary>Inclinaison en vue libre, en degrés (petit : on voit l'horizon).</summary>
    private const float MinLookPitch = 6f;

    /// <summary>Plus bas que l'horizon, la caméra ne descend plus : elle lève les yeux vers le ciel.</summary>
    private const float SkyPitch = -22f;
    private const float MaxLookPitch = 72f;

    /// <summary>En vue libre, plus loin que cela on ne regarde plus que des cimes.</summary>
    private const float MaxLookDistance = 32f;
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
    public void ZoomTo(float distance) => _targetDistance = Mathf.Clamp(distance, Shoulder ? ShoulderNear : MinDistance, MaxDistance);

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

    /// <summary>Glisse pour montrer deux points à la fois, en reculant s'il le faut ; l'angle ne change pas.</summary>
    public void Reveal(Vector3 one, Vector3 other)
    {
        Vector3 middle = (one + other) * 0.5f;
        float distance = Mathf.Clamp((one.DistanceTo(other) * 1.25f) + 7f, Mathf.Min(_targetDistance, MaxDistance), MaxDistance);
        FollowTarget = null;
        if (_closeUp is { } before)
        {
            // En plein gros plan : c'est là qu'il reviendra.
            _closeUp = (middle, distance, before.Tilt, before.Lift);
            return;
        }

        (_targetPosition, _targetDistance) = (middle, distance);
    }

    /// <summary>
    /// Gros plan (coup fatal) : la caméra plonge vers ce point, en temps réel même si le jeu est au
    /// ralenti. <see cref="EndCloseUp"/> lui rend le cadrage d'avant.
    /// </summary>
    public void CloseUp(Vector3 point, float distance, bool soft = true)
    {
        _softCloseUp = soft;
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

    /// <summary>Le fond se floute pendant la vue rapprochée. Non quand un texte flotte sur la tête : il se flouterait avec lui.</summary>
    private bool _softCloseUp = true;

    /// <summary>Incline le regard d'emblée, en degrés (négatif : vers le ciel).</summary>
    public void Gaze(float pitch) => _lookPitch = Mathf.Clamp(pitch, SkyPitch, MaxLookPitch);

    /// <summary>Remet l'orientation (radians) d'avant un cadrage.</summary>
    public void RestoreYaw(float yaw)
    {
        _sweep = null;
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
        if (inputEvent is InputEventMouseMotion motion && (motion.ButtonMask & (FreeLook ? MouseButtonMask.Middle | MouseButtonMask.Right : MouseButtonMask.Middle)) != 0)
        {
            // Molette enfoncée (ou clic droit hors combat) : on regarde autour, à la main.
            _targetYaw -= motion.Relative.X * 0.006f;
            if (FreeLook)
            {
                _lookPitch = Mathf.Clamp(_lookPitch + motion.Relative.Y * 0.2f, SkyPitch, MaxLookPitch);
            }
        }
        else if (inputEvent is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Home } && !(Shoulder && FreeLook))
        {
            // Près, moyen, loin, puis près de nouveau.
            _targetDistance = _targetDistance < 12f ? 18f : _targetDistance < 24f ? Mathf.Min(MaxDistance, 30f) : Mathf.Max(MinDistance, 9f);
        }
        else if (inputEvent is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp)
            {
                _targetDistance = Mathf.Max(Nearest, _targetDistance * 0.9f);
            }
            else if (mouse.ButtonIndex == MouseButton.WheelDown)
            {
                _targetDistance = Mathf.Min(Farthest, _targetDistance * 1.1f);
            }
        }
    }

    public override void _Process(double delta)
    {
        // Au ralenti du coup fatal, la caméra garde sa vitesse : c'est elle qui donne l'élan.
        float dt = (float)(_closeUp is null ? delta : System.Math.Min(delta / System.Math.Max(Engine.TimeScale, 0.02), 0.05));

        // Stick droit : on tourne autour du héros, et on lève ou baisse les yeux.
        Vector2 turn = Game.Instance.Pad.Look;
        if (turn != Vector2.Zero && Game.Instance.Pad.Context != PadContext.Menu)
        {
            _targetYaw -= turn.X * 2.6f * dt;
            if (FreeLook)
            {
                _lookPitch = Mathf.Clamp(_lookPitch + (turn.Y * 60f * dt), SkyPitch, MaxLookPitch);
            }
        }

        if (_sweep is { } goal)
        {
            float left = Mathf.AngleDifference(_targetYaw, goal);
            float stride = Mathf.Min(2.8f, 0.35f + (Mathf.Abs(left) * 3f)) * dt;
            _targetYaw += Mathf.Clamp(left, -stride, stride);
            _sweep = Mathf.Abs(left) <= stride || IsHeld ? null : goal;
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
        _lift = Mathf.Lerp(_lift, FreeLook ? Shoulder ? 1.5f : 1.7f : 0f, t);
        _side = Mathf.Lerp(_side, FreeLook && Shoulder ? ShoulderSide : 0f, t);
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
        bool wanted = (_closeUp is null ? Backdrop : _softCloseUp) && settings.SoftBackdrop && settings.Quality != GraphicsQuality.Light;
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

    /// <summary>
    /// Tourne la caméra vers le côté dégagé le plus proche de celui qu'on voulait : en sortant d'une maison, « derrière le
    /// héros », c'est dans le toit.
    /// </summary>
    /// <param name="at">Le héros.</param>
    /// <param name="yaw">L'orientation voulue si rien ne gêne.</param>
    /// <param name="heart">La place du village : la caméra reste de ce côté, ailleurs elle finirait dans un arbre.</param>
    public void FaceClear(Vector3 at, float yaw, Vector3 heart)
    {
        float pitch = Mathf.DegToRad(_pitch), best = yaw;
        int most = -9;
        for (int turn = 0; turn <= 12; turn++)
        {
            // Tout droit, puis un peu d'un côté, un peu de l'autre, de plus en plus loin.
            float tried = yaw + (((turn + 1) / 2) * (turn % 2 == 0 ? -1f : 1f) * Mathf.Pi / 6f);
            Vector3 Point(float share) => at + new Basis(Vector3.Up, tried) * new Vector3(0f, _lift + (Mathf.Sin(pitch) * _targetDistance * share), Mathf.Cos(pitch) * _targetDistance * share);
            int free = 0;
            while (free < 8 && IsBlocked?.Invoke(Point((free + 1) / 8f)) != true)
            {
                free++;
            }

            if (Point(1f).DistanceTo(heart) > at.DistanceTo(heart) + 3f)
            {
                free -= 4;
            }

            if (free > most)
            {
                (most, best) = (free, tried);
            }
        }

        RestoreYaw(best);
        _arm = 1f;
    }

    /// <summary>Place la caméra au bout de son bras, au-dessus du relief.</summary>
    private void ApplyZoom(float t)
    {
        float pitch = Mathf.DegToRad(_pitch);
        // Dos au mur, le bras est court : le pas de côté reste entier et l'on monte un peu, sinon le héros cache toute la salle.
        float Aside(float share) => _side * Mathf.Lerp(1.15f, 1f, share);
        float Lifted(float share) => _lift + (Shoulder ? 0.2f * (1f - share) : 0f);
        Vector3 Arm(float share) => new(Aside(share), Lifted(share) + Mathf.Sin(pitch) * _distance * share, Mathf.Cos(pitch) * _distance * share);

        // Dans une maison, on ne verrait que son plafond : on se rapproche du héros jusqu'à en sortir.
        float share = 1f;
        if (FreeLook && Shoulder && IsBlocked is not null)
        {
            // Du héros vers la caméra : au-delà d'un mur, il y a une autre salle, et ce n'est pas la bonne.
            share = 0.2f;
            while (share < 0.99f && !IsBlocked(ToGlobal(Arm(share + 0.05f))))
            {
                share += 0.05f;
            }
        }

        while (FreeLook && !Shoulder && IsBlocked is not null && share > 0.25f && IsBlocked(ToGlobal(Arm(share))))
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
        Camera.Rotation = new Vector3(Mathf.DegToRad(_rise) - Mathf.Atan2(arm.Y - Lifted(_arm), new Vector2(Shoulder ? arm.X - Aside(_arm) : arm.X, arm.Z).Length()), Mathf.Atan2(arm.X - Aside(_arm), arm.Z), 0f);
    }
}
