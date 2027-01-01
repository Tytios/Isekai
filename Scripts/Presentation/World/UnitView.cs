using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Simulation.Feel;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>
/// Représentation 3D d'une unité (héros ou monstre) : modèle, animations, arme tenue,
/// étiquette (nom, PV) et textes flottants (dégâts, statuts).
/// </summary>
/// <remarks>
/// <para>
/// Cette classe ne connaît pas les règles : le monde et le combat lui disent quoi jouer.
/// Les méthodes asynchrones (<see cref="MoveAlong"/>, <see cref="PlayAction"/>) se terminent
/// quand l'animation est finie, ce qui permet d'enchaîner les actions avec <c>await</c>.
/// </para>
/// <para>
/// Animations : les personnages humains n'en contiennent aucune. Les fichiers d'animations
/// partagent leur squelette (« Rig_Medium ») : on fusionne leurs animations dans une
/// seule bibliothèque, ajoutée à un AnimationPlayer placé sous la racine du modèle pour que
/// les chemins des pistes correspondent. Les créatures ont leur propre AnimationPlayer.
/// </para>
/// </remarks>
public partial class UnitView : Node3D
{
    private const string LogCategory = "Units";
    private const float FloatingTextRise = 1.2f;
    private const float FloatingTextDuration = 1.1f;

    private UnitVisualResource _visual = null!;
    private AnimationPlayer? _player;
    private Label3D _label = null!;
    private readonly List<Vector3> _route = new();
    private Vector3 _routeAt;
    private float _routeSpeed;
    private float _pace;
    private TaskCompletionSource? _arrived;
    private Vector3 _lastPosition;
    private float _speed;
    private float _wantedYaw;
    private Vector2 _lean;
    private Gait _gait;
    private bool _looping;

    private enum Gait
    {
        Idle,
        Walk,
        Trot,
        Run,
        Sprint,
    }

    private bool _isDead;
    private readonly System.Collections.Generic.List<BoneAttachment3D> _held = new();
    private readonly List<HeldItemResource> _items = new();
    private readonly List<HeldItemResource> _stowed = new();
    private bool _armed;
    private Node3D? _model;
    private Vector3 _modelRest;
    private Tween? _knockTween;
    private Tween? _flashTween;
    private StandardMaterial3D? _flashMaterial;
    private ShaderMaterial? _silhouette;

    /// <summary>Crée la vue d'une unité à partir de son apparence en données.</summary>
    public static UnitView Create(UnitVisualResource visual, string name)
    {
        var view = new UnitView { Name = name };
        view.Setup(visual);
        return view;
    }

    /// <summary>Couche d'affichage des personnages : le contre-jour n'éclaire qu'elle (voir <see cref="Atmosphere"/>).</summary>
    public const uint RimLayer = 1 << 1;

    private static void CatchRim(Node model)
    {
        foreach (MeshInstance3D mesh in model.FindChildren("*", nameof(MeshInstance3D), true, false).Append(model).OfType<MeshInstance3D>())
        {
            mesh.Layers |= RimLayer;
        }
    }

    private void Setup(UnitVisualResource visual)
    {
        _visual = visual;

        if (visual.Model?.Instantiate<Node3D>() is { } model)
        {
            model.Scale = visual.Size;
            AddChild(model);
            _model = model;
            _modelRest = model.Position;
            _player = SetupAnimations(visual, model);
            _strides = _player is null ? null : StrideBlend.AddTo(model, _player);
            if (visual.Parts.Length > 0)
            {
                ModelDresser.Apply(model, visual);
                LeaveTrail(visual);
            }
            else
            {
                ApplyMaterialColors(visual, model);
            }

            Drape();
            CatchRim(model);
            SetHeldItems(visual.Weapon is { } weapon ? new[] { weapon } : System.Array.Empty<HeldItemResource>());
        }
        else
        {
            Log.Error(LogCategory, $"Modèle manquant pour {Name}.");
        }

        _label = new Label3D
        {
            Name = "Label",
            Position = new Vector3(0f, visual.LabelHeight, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 40,
            OutlineSize = 10,
            PixelSize = 0.006f,
            Modulate = new Color(0.863f, 0.902f, 0.949f),
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.9f),
        };
        AddChild(_label);
        PlayIdle();
    }

    private WeaponTrail? _trail;

    /// <summary>Sillage de l'arme, s'il en laisse un.</summary>
    public WeaponTrail? Trail => _trail;

    /// <summary>Change la tenue sans recréer le modèle : le geste en cours ne s'interrompt pas.</summary>
    public void Restyle(UnitVisualResource visual)
    {
        if (_model is not null)
        {
            _visual = visual;
            _model.Scale = visual.Size;
            ModelDresser.Apply(_model, visual);
            Drape();
            LeaveTrail(visual);
        }
    }

    /// <summary>Le sillage de la lame, selon l'arme.</summary>
    private void LeaveTrail(UnitVisualResource visual)
    {
        if (_trail is null && visual.Trail > 0f)
        {
            AddChild(_trail = new WeaponTrail { Name = "WeaponTrail" });
        }

        if (_trail is not null)
        {
            _trail.Strength = visual.Trail;
            _trail.Tint = visual.TrailColor;
        }
    }

    /// <summary>Texte de l'étiquette au-dessus de l'unité (vide = masquée). Seuls un combat et un ami se lisent à travers les murs.</summary>
    public void SetLabel(string text, Color? color = null, bool throughWalls = false)
    {
        _label.NoDepthTest = throughWalls;
        _label.Text = text;
        _label.Modulate = color ?? new Color(0.863f, 0.902f, 0.949f);
    }

    /// <summary>
    /// Pose un marcheur sur le sol (relief, troncs à contourner). Absent sur un sol plat :
    /// carte de combat, hameau.
    /// </summary>
    public static System.Func<Vector3, Vector3>? Settle { get; set; }

    /// <summary>Revient au repos (ou reste en marche si l'unité avance encore).</summary>
    public void PlayIdle()
    {
        _gait = Gait.Idle;
        PlayRest();
    }

    /// <summary>Direction du regard au sol, telle qu'affichée.</summary>
    public Vector3 Forward => new(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));

    /// <summary>Tourne l'unité vers un point (au sol), en douceur. Les modèles regardent vers +Z.</summary>
    public void FaceTowards(Vector3 target)
    {
        Vector3 direction = target - GlobalPosition;
        if (new Vector2(direction.X, direction.Z).LengthSquared() > 0.0001f)
        {
            _wantedYaw = Mathf.Atan2(direction.X, direction.Z);
        }
    }

    /// <summary>
    /// Marche le long des points donnés : l'unité prend son élan, passe les points sans s'arrêter
    /// et freine à l'arrivée. La tâche se termine quand elle est arrivée.
    /// </summary>
    public Task MoveAlong(IReadOnlyList<Vector3> points, float speed)
    {
        _route.Clear();
        _route.AddRange(points);
        _routeAt = GlobalPosition;
        _routeSpeed = speed;
        _pace = 0f;
        _arrived = new TaskCompletionSource();
        if (_route.Count == 0)
        {
            _arrived.SetResult();
        }

        return _arrived.Task;
    }

    /// <summary>Repoussé : il glisse le long des points sans marcher ni se retourner.</summary>
    public async Task Shove(IReadOnlyList<Vector3> points)
    {
        _route.Clear();
        _shoved = true;
        Tween tween = CreateTween();
        for (int i = 0; i < points.Count; i++)
        {
            // Projeté d'un coup, puis freiné sur la dernière case.
            tween.TweenProperty(this, "global_position", points[i], i == points.Count - 1 ? 0.2 : 0.1)
                .SetTrans(i == points.Count - 1 ? Tween.TransitionType.Quad : Tween.TransitionType.Linear)
                .SetEase(Tween.EaseType.Out);
        }

        await ToSignal(tween, Tween.SignalName.Finished);
        _shoved = false;
    }

    /// <summary>Arrête la marche en cours là où elle en est.</summary>
    public void Halt()
    {
        if (_route.Count > 0)
        {
            _route.Clear();
            _arrived?.TrySetResult();
        }
    }

    private bool _shoved;

    /// <summary>On lui parle : il s'arrête où il est et reprendra sa route ensuite.</summary>
    public bool Frozen { get; set; }

    /// <summary>Vitesse réelle au sol, en m/s.</summary>
    public float Speed => _speed;

    /// <summary>Tourne l'unité d'un coup, sans pivoter.</summary>
    public void FaceNow(Vector3 target)
    {
        FaceTowards(target);
        Rotation = new Vector3(0f, _wantedYaw, 0f);
    }

    /// <summary>Arrête tout déplacement en cours et place l'unité exactement au point donné.</summary>
    public void SnapTo(Vector3 position)
    {
        _route.Clear();
        GlobalPosition = Settle?.Invoke(position) ?? position;
        _lastPosition = GlobalPosition;
        _speed = 0f;
        if (!_isDead)
        {
            PlayIdle();
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f)
        {
            return;
        }

        Advance(dt);
        Animate(dt);
        Blink(dt);
        Billow(dt);
        _untilLook -= dt;
        if (_untilLook <= 0f)
        {
            // Chacun son tour : tous ensemble, l'image où ils regardent durerait plus que les autres.
            _untilLook = 0.1f + (GD.Randf() * 0.05f);
            Doze();
        }
    }

    /// <summary>Au-delà, un personnage ne fait plus que quelques pixels.</summary>
    private const float AnimatedWithin = 55f;

    private float _untilLook;

    /// <summary>
    /// Une centaine de personnages vivent dans le monde, presque tous loin ou chez eux : celui que personne ne
    /// voit garde sa pose. Il marche, vieillit et travaille quand même. Un geste commencé va toujours à son terme.
    /// </summary>
    private void Doze()
    {
        if (_player is null || _isDead)
        {
            return;
        }

        bool awake = !_looping;
        if (!awake && IsVisibleInTree() && GetViewport().GetCamera3D() is { } eye)
        {
            float away = eye.GlobalPosition.DistanceTo(GlobalPosition);
            // Tout près, on l'anime même dans le dos : son ombre peut entrer dans l'image avant lui.
            awake = away < 14f || (away < AnimatedWithin && eye.IsPositionInFrustum(GlobalPosition + Vector3.Up));
        }

        if (_player.Active != awake)
        {
            _player.Active = awake;
        }
    }

    /// <summary>Réveille l'animation tout de suite : un geste ne doit pas attendre le prochain coup d'œil.</summary>
    private void Wake()
    {
        if (_player is not null)
        {
            _player.Active = true;
        }
    }

    /// <summary>Avance le long de la route de <see cref="MoveAlong"/>.</summary>
    private void Advance(float dt)
    {
        if (_route.Count == 0 || _isDead || Frozen)
        {
            return;
        }

        float remaining = 0f;
        Vector3 at = _routeAt;
        foreach (Vector3 point in _route)
        {
            remaining += at.DistanceTo(point);
            at = point;
        }

        // Élan au départ, freinage à l'arrivée ; jamais nulle, sinon on n'arriverait pas.
        _pace = Mathf.Min(_pace + _routeSpeed * 5f * dt, Mathf.Min(_routeSpeed, 0.6f + Mathf.Sqrt(_routeSpeed * 6f * remaining)));
        float travel = _pace * dt;
        while (_route.Count > 0 && travel > 0f)
        {
            float distance = _routeAt.DistanceTo(_route[0]);
            if (distance > travel)
            {
                FaceTowards(GlobalPosition + _route[0] - _routeAt);
                _routeAt = _routeAt.MoveToward(_route[0], travel);
                break;
            }

            travel -= distance;
            _routeAt = _route[0];
            _route.RemoveAt(0);
        }

        GlobalPosition = Settle?.Invoke(_routeAt) ?? _routeAt;
        if (_route.Count == 0)
        {
            _arrived?.TrySetResult();
        }
    }

    /// <summary>
    /// Allure déduite du déplacement réel, quel que soit celui qui déplace l'unité : marche ou
    /// course selon la vitesse, et cadence réglée pour que les pieds ne glissent pas. Le corps
    /// tourne et se penche progressivement.
    /// </summary>
    private void Animate(float dt)
    {
        if (_shoved)
        {
            _lastPosition = GlobalPosition;
        }

        Vector3 moved = GlobalPosition - _lastPosition;
        _lastPosition = GlobalPosition;
        moved.Y = 0f;
        float speed = moved.Length() / dt;
        float speedBefore = _speed;
        // Un saut de plusieurs mètres est une téléportation, pas une course.
        _speed = speed > 25f ? 0f : Mathf.Lerp(_speed, speed, 1f - Mathf.Exp(-14f * dt));

        float before = Rotation.Y;
        float yaw = Mathf.LerpAngle(before, _wantedYaw, 1f - Mathf.Exp(-11f * dt));
        float turn = Mathf.Wrap(yaw - before, -Mathf.Pi, Mathf.Pi) / dt;
        Rotation = new Vector3(0f, yaw, 0f);
        if (_model is not null && !_isDead)
        {
            // Le corps devance l'élan au départ, se retient au freinage et penche vers l'intérieur du virage.
            float push = (_speed - speedBefore) / dt;
            float lean = 1f - Mathf.Exp(-9f * dt);
            _lean = _lean.Lerp(new Vector2(Mathf.Clamp(push * 0.008f, -0.07f, 0.09f), Mathf.Clamp(-turn * _speed * 0.014f, -0.17f, 0.17f)), lean);
            _model.Rotation = new Vector3(_lying ? LyingTilt : _lean.X, _model.Rotation.Y, _lying ? 0f : _lean.Y);
        }

        if (_player is null || _isDead || !_looping)
        {
            // Un geste est en cours : on n'y touche pas, sauf si l'unité se remet à marcher.
            if (_player is null || _isDead || _speed < 0.6f || Airborne)
            {
                _strides?.Release(dt, _player?.Active == true);
                return;
            }
        }

        if (_seated)
        {
            _strides?.Drop();
            if (_mount is { } mount && IsInstanceValid(mount))
            {
                FollowMount(mount);
            }
            else
            {
                // Sur un banc de charrette : il ballotte un peu.
                _model!.Rotation = _model.Rotation with { X = Mathf.Sin((float)Time.GetTicksMsec() * 0.012f) * Mathf.Min(0.05f, _speed * 0.006f) };
            }

            return;
        }

        Gait gait = GaitFor(_speed);
        bool standing = gait == Gait.Idle, stood = _gait == Gait.Idle;
        string carrier = _sneaking ? _visual.SneakAnimation : _visual.WalkAnimation;
        if (standing != stood || !_looping || (!standing && carrier != _carrier))
        {
            _gait = gait;
            if (standing)
            {
                PlayRest();
            }
            else
            {
                // Toujours la marche : elle donne la mesure, le reste s'y mélange (StrideBlend).
                bool striding = _looping && !stood && _player.CurrentAnimation == _carrier;
                float from = striding ? (float)(_player.CurrentAnimationPosition / _player.CurrentAnimationLength) : _strides is { Presence: > 0.05f } fading ? fading.Phase : -1f;
                _rung = stood || carrier != _carrier ? LadderFor(carrier)?.RungAt(_speed) ?? 0f : _rung;
                _carrier = carrier;
                PlayLoop(carrier, striding ? 0.3 : 0.2, from);
            }
        }

        _gait = gait;
        ChangeRest(dt);
        if (standing)
        {
            _player.SpeedScale = 1f;
            _strides?.Release(dt, _player.Active);
        }
        else if (LadderFor(carrier) is { } ladder)
        {
            _rung = ladder.Climb(_rung, _speed, dt);
            StrideMix mix = ladder.MixAt(_rung);
            float cadence = mix.Cadence(_speed);
            _player.SpeedScale = cadence * (float)_player.CurrentAnimationLength;
            _strides?.Stride(mix, carrier, _sneaking ? _visual.SneakIdleAnimation : GuardPose is { Length: > 0 } guard ? guard : _visual.IdleAnimation, cadence, dt, _player.Active);
        }

        TickFeet();
    }

    /// <summary>Un pied touche le sol (vrai : au sprint). Sert aux bruits de pas et à la poussière.</summary>
    public event System.Action<bool>? Footfall;

    private int _foot = -1;

    /// <summary>Une foulée compte deux appuis : au quart et aux trois quarts du cycle.</summary>
    private void TickFeet()
    {
        if (Footfall is null || _gait == Gait.Idle || _player!.CurrentAnimationLength <= 0)
        {
            _foot = -1;
            return;
        }

        int foot = Mathf.PosMod(Mathf.FloorToInt((_player.CurrentAnimationPosition / _player.CurrentAnimationLength * 2.0) + 0.5), 2);
        if (foot != _foot && _foot >= 0)
        {
            Footfall.Invoke(_gait == Gait.Sprint);
        }

        _foot = foot;
    }

    private float PaceOf(Gait gait)
        => gait switch { Gait.Sprint => _visual.SprintPace, Gait.Run => _visual.RunPace, Gait.Trot => TrotPace, _ => _sneaking ? _visual.SneakPace : _visual.WalkPace };

    private StrideBlend? _strides;
    private StrideLadder? _upright;
    private StrideLadder? _low;
    private float _rung;
    private string _carrier = string.Empty;

    /// <summary>Ses allures, mesurées une fois ; <c>null</c> : il glisse ou rampe sans vitesse connue.</summary>
    private StrideLadder? LadderFor(string carrier)
    {
        if (PaceOf(Gait.Walk) <= 0f || !_player!.HasAnimation(carrier))
        {
            return null;
        }

        if (_sneaking)
        {
            return _low ??= new StrideLadder(new[] { StrideOf(carrier, _visual.SneakPace, _visual.SneakPace) });
        }

        if (_upright is null)
        {
            var strides = new List<Stride> { StrideOf(carrier, _visual.WalkPace, _visual.WalkPace) };
            float trot = TrotPace;
            if (trot > 0f)
            {
                // Le pas vif tient tout un palier : c'est l'allure ordinaire du voyage, buste droit.
                strides.Add(StrideOf(GaitMix.Name, trot, trot));
                strides.Add(StrideOf(GaitMix.Name, trot, _visual.RunPace * TrotUntil));
            }

            if (_visual.RunPace > 0f && _player.HasAnimation(_visual.RunAnimation))
            {
                strides.Add(StrideOf(_visual.RunAnimation, _visual.RunPace, trot > 0f ? _visual.RunPace * RunFrom : _visual.RunPace));
            }

            if (_visual.SprintPace > 0f && _player.HasAnimation(_visual.SprintAnimation))
            {
                strides.Add(StrideOf(_visual.SprintAnimation, _visual.SprintPace, Mathf.Max(_visual.SprintPace, strides[^1].Speed / _visual.Scale * 1.05f)));
            }

            _upright = new StrideLadder(strides, brief: trot <= 0f);
        }

        return _upright;
    }

    /// <param name="clip">L'animation.</param>
    /// <param name="pace">Vitesse mesurée sur ses pieds.</param>
    /// <param name="shownAt">Vitesse où on la montre pure.</param>
    private Stride StrideOf(string clip, float pace, float shownAt)
    {
        float seconds = (float)_player!.GetAnimation(clip).Length;
        return new Stride(clip, shownAt * _visual.Scale, pace * seconds * _visual.Scale, seconds);
    }

    /// <summary>Le pas vif, entre marche et course (<see cref="GaitMix"/>) ; 0 : le modèle ne sait pas le faire.</summary>
    private float TrotPace => _player!.HasAnimation(GaitMix.Name) ? _visual.WalkPace + ((_visual.RunPace - _visual.WalkPace) * TrotShare) : 0f;

    /// <summary>Le pas vif reste pur jusque-là, et la course ne l'est qu'à partir de là (parts de la vitesse de course).</summary>
    private const float TrotUntil = 1.05f;
    private const float RunFrom = 1.25f;

    /// <summary>Où tombe le pas vif entre la marche et la course, mesuré sur les pieds.</summary>
    private const float TrotShare = 0.68f;

    /// <summary>
    /// Nom de l'allure à une vitesse, pour les bruits de pas, la poussière et le cavalier ; le corps, lui, passe par tous
    /// les dosages. On change à mi-chemin, avec une marge pour ne pas hésiter de l'une à l'autre.
    /// </summary>
    private Gait GaitFor(float speed)
    {
        if (speed < 0.18f)
        {
            return Gait.Idle;
        }

        if (_sneaking)
        {
            return Gait.Walk;
        }

        // Le pas vif tient jusqu'à la pleine course : c'est l'allure ordinaire du voyage.
        if (TrotPace is > 0f and var trot && speed <= _visual.RunPace * (TrotUntil + RunFrom) / 2f * _visual.Scale * (_gait <= Gait.Trot ? 1.04f : 0.94f))
        {
            return speed > Mathf.Sqrt(_visual.WalkPace * trot) * _visual.Scale * (_gait >= Gait.Trot ? 0.92f : 1.04f) ? Gait.Trot : Gait.Walk;
        }

        foreach ((Gait fast, Gait slow) in new[] { (Gait.Sprint, Gait.Run), (Gait.Run, Gait.Walk) })
        {
            float from = Mathf.Sqrt(PaceOf(slow) * PaceOf(fast)) * _visual.Scale;
            if (PaceOf(fast) > 0f && speed > from * (_gait >= fast ? 0.92f : 1.04f))
            {
                return fast;
            }
        }

        return Gait.Walk;
    }

    /// <summary>
    /// Joue une animation une fois, puis revient au repos. La tâche se termine après la fraction
    /// <paramref name="waitFraction"/> de l'animation : 0,5 permet par exemple d'afficher les
    /// dégâts au moment de l'impact plutôt qu'à la fin du geste.
    /// </summary>
    public async Task PlayAction(string animation, float waitFraction = 1f)
    {
        if (_player is null || _isDead || string.IsNullOrEmpty(animation) || !_player.HasAnimation(animation))
        {
            await Wait(0.25);
            return;
        }

        Wake();
        // On ne touche pas à la boucle du geste : le retour au repos arrive avant sa fin (voir SetLoop).
        Animation clip = _player.GetAnimation(animation);
        _looping = false;
        _player.SpeedScale = 1f;
        _player.Play(animation, customBlend: Armed ? 0.14 : 0.24);
        ReturnToIdleAfter(animation, clip.Length);
        if (_trail is not null && _armed && animation.StartsWith("Melee_", System.StringComparison.Ordinal)
            && _held.FirstOrDefault(h => h.BoneName == "handslot.r") is { } hand && hand.GetChildCount() > 0)
        {
            _trail.Follow(hand.GetChild<Node3D>(0), (float)clip.Length);
        }

        await Wait(clip.Length * waitFraction);
    }

    /// <summary>Durée d'une animation d'action (0 si elle n'existe pas), pour caler la parade sur l'impact.</summary>
    public float ActionLength(string animation)
        => _player is not null && !string.IsNullOrEmpty(animation) && _player.HasAnimation(animation) ? (float)_player.GetAnimation(animation).Length : 0f;

    /// <summary>Apparence en données (couleur des éclats, sons…).</summary>
    public UnitVisualResource Visual => _visual;

    public void PlayHit() => PlayHit(_visual.HitAnimation);

    private void PlayHit(string animation)
    {
        animation = Knows(animation) ? animation : _visual.HitAnimation;
        if (!_isDead && Knows(animation))
        {
            _looping = false;
            Wake();
            _player!.SpeedScale = 1f;
            _player.Play(animation, customBlend: 0.06);
            // Deux coups semblables de suite : le geste repart du début.
            _player.Seek(0);
            ReturnToIdleAfter(animation, _player.GetAnimation(animation).Length);
        }
    }

    private bool Knows(string animation) => _player is not null && animation.Length > 0 && _player.HasAnimation(animation);

    /// <summary>L'élan du saut : on passe l'accroupi du geste, le corps est déjà en l'air.</summary>
    public void LeapUp()
    {
        Airborne = true;
        if (Knows("Jump_Start") && !_isDead)
        {
            Wake();
            _looping = false;
            _player!.SpeedScale = 1f;
            _player.Play("Jump_Start", customBlend: 0.08);
            _player.Seek(0.22);
        }
    }

    /// <summary>En l'air : dès qu'il redescend, il se tient prêt à toucher.</summary>
    public void Hang(float fall)
    {
        Airborne = true;
        if (fall < 1f && !_isDead && Knows("Jump_Idle") && _player!.CurrentAnimation != "Jump_Idle")
        {
            Wake();
            PlayLoop("Jump_Idle", 0.2);
            _looping = false;
        }
    }

    /// <summary>Il touche : en marchant, la foulée reprend ; à l'arrêt, les genoux plient.</summary>
    public void Touch(bool moving)
    {
        Airborne = false;
        if (!moving)
        {
            _ = PlayAction("Jump_Land");
        }
    }

    /// <summary>Un petit bond pour le plaisir, là où il n'y a rien à franchir.</summary>
    public async void Skip()
    {
        if (Airborne || _isDead || !Knows("Jump_Full_Short"))
        {
            return;
        }

        Airborne = true;
        await PlayAction("Jump_Full_Short", 0.8f);
        Airborne = false;
    }

    /// <summary>En plein saut : il avance vite, mais ce n'est pas de la marche, et son geste va au bout.</summary>
    public bool Airborne { get; set; }

    /// <summary>Son corps connaît-il ce geste ? Une bête n'a pas ceux d'un homme.</summary>
    public bool CanPlay(string animation) => Knows(animation);

    /// <summary>À partir de cette violence, un coup ébranle tout le corps, et le dernier l'emporte.</summary>
    private const float HeavyBlow = 0.6f;

    private float _lastBlow;

    /// <summary>
    /// Le geste dépend du côté d'où vient le coup. De face, on varie : sinon trois coups de suite donnent
    /// trois fois le même hochement.
    /// </summary>
    private string HitFrom(Vector3 from, float severity)
    {
        if (severity >= HeavyBlow && _visual.HitHeavyAnimation.Length > 0)
        {
            return _visual.HitHeavyAnimation;
        }

        Vector3 local = GlobalTransform.Basis.Inverse() * (from - GlobalPosition);
        bool aside = Mathf.Abs(local.X) > Mathf.Abs(local.Z) * 0.6f;
        if (!aside && GD.Randf() < 0.45f)
        {
            return _visual.HitAnimation;
        }

        return (aside ? local.X > 0f : GD.Randf() < 0.5f) ? _visual.HitLeftAnimation : _visual.HitRightAnimation;
    }

    /// <summary>
    /// Impact d'un coup (§4.1) : animation de coup reçu, flash blanc, recul du modèle à l'opposé
    /// de l'attaquant, éclats. <paramref name="severity"/> (0 à 1) dose le tout.
    /// </summary>
    public void PlayImpact(Vector3 from, float severity)
    {
        _lastBlow = severity;
        PlayHit(HitFrom(from, severity));
        Flash(new Color(1f, 1f, 1f, 0.55f + 0.35f * severity), 0.16 + 0.1 * severity);

        Vector3 away = GlobalPosition - from;
        away.Y = 0f;
        away = away.LengthSquared() > 0.0001f ? away.Normalized() : Vector3.Back;
        if (_model is not null)
        {
            // Recul dans le repère du parent du modèle : on convertit la direction monde en locale.
            Vector3 local = (GlobalTransform.Basis.Inverse() * away) * (0.18f + 0.3f * severity);
            _knockTween?.Kill();
            _model.Position = _modelRest;
            _knockTween = _model.CreateTween();
            _knockTween.TweenProperty(_model, "position", _modelRest + local, 0.05).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _knockTween.TweenProperty(_model, "position", _modelRest, 0.22).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        }

        Burst(away, _visual.ImpactColor, 10 + (int)(22 * severity), 2.5f + 4f * severity);
    }

    /// <summary>
    /// Transforme cette vue en « fantôme » (§7.10) : silhouette translucide, sans ombre ni
    /// étiquette, qui montre où le héros finira son tour. Irréversible : c'est une vue à part.
    /// </summary>
    public void MakeGhost(Color color)
    {
        _label.Visible = false;
        if (_model is null)
        {
            return;
        }

        StandardMaterial3D material = Kept("ghost", new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color,
        });
        foreach (Node node in _model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.MaterialOverride = material;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    // Le moteur oublie un effet dès que plus rien ne s'en sert, puis le recompile au coup suivant : jusqu'à 30 ms d'arrêt.
    // Un exemplaire de chaque reste donc en vie.
    private static readonly Dictionary<string, StandardMaterial3D> Keepsakes = new();

    /// <summary>Ce matériau d'effet, dont un exemplaire reste toujours en mémoire.</summary>
    public static StandardMaterial3D Kept(string name, StandardMaterial3D material)
    {
        Keepsakes.TryAdd(name, material);
        return material;
    }

    /// <summary>Joue tous les effets de combat une fois, sous l'écran de chargement : la carte graphique les connaît ensuite.</summary>
    public void Rehearse()
    {
        Vector3 from = GlobalPosition + Vector3.Back;
        Armed = true;
        CritBurst(from, Colors.White);
        Puff();
        foreach (StrikeSound strike in new[] { StrikeSound.Fire, StrikeSound.Blade })
        {
            Shatter(from, strike, 1f, lit: true);
        }

        Spray(Vector3.Up, ChipMesh, Colors.White, 2, 1f, 1f, 0.5, 1f);
        Spray(Vector3.Up, DropMesh, Colors.White, 2, 1f, 1f, 0.5, 1f);
        Clang(from, lit: true);
        PopNumber("0123456789", Colors.White);
        ShowFloatingText("!", Colors.White);
    }

    /// <summary>Teinte brièvement tout le modèle (blanc à l'impact, doré pour une parade parfaite…).</summary>
    public void Flash(Color color, double duration)
    {
        if (_model is null)
        {
            return;
        }

        // Un matériau « par-dessus » partagé par tous les maillages du modèle : un seul fondu à animer.
        _flashMaterial ??= Kept("flash", new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        });
        foreach (Node node in _model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            ((MeshInstance3D)node).MaterialOverlay = _flashMaterial;
        }

        _flashTween?.Kill();
        _flashMaterial.AlbedoColor = color;
        _flashTween = CreateTween();
        _flashTween.TweenProperty(_flashMaterial, "albedo_color:a", 0f, duration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
    }

    /// <summary>Gerbe d'éclats à hauteur de poitrine (étincelles, gouttes…), qui se détruit seule.</summary>
    public void Burst(Vector3 direction, Color color, int amount, float speed, Vector3? from = null)
    {
        var particles = new CpuParticles3D
        {
            Emitting = false,
            OneShot = true,
            Amount = Mathf.Max(1, amount),
            Lifetime = 0.5,
            Explosiveness = 1f,
            Direction = (direction + Vector3.Up * 0.8f).Normalized(),
            Spread = 55f,
            InitialVelocityMin = speed * 0.5f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0f, -12f, 0f),
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.4f,
            ScaleAmountCurve = ShrinkCurve,
            Mesh = ShardMesh,
            Color = color.SrgbToLinear(),
            Position = new Vector3(0f, _visual.LabelHeight * 0.45f, 0f),
        };
        AddChild(particles);
        if (from is { } origin)
        {
            particles.GlobalPosition = origin;
        }

        particles.Emitting = true;
        GetTree().CreateTimer(1.0).Timeout += particles.QueueFree;
    }

    /// <summary>
    /// Coup critique : trois entailles de lumière qui claquent en travers du corps, une gerbe d'étincelles et un
    /// anneau qui s'ouvre. On doit le reconnaître sans lire le chiffre.
    /// </summary>
    public void CritBurst(Vector3 from, Color color)
    {
        Vector3 away = (GlobalPosition - from) with { Y = 0f };
        Burst(away.LengthSquared() > 0.001f ? away.Normalized() : Vector3.Back, color, 46, 8f);
        Flash(new Color(color, 0.95f), 0.32);
        // Face à la caméra, un peu devant le corps ; chaque entaille a son angle.
        Basis facing = GetViewport().GetCamera3D() is { } camera ? camera.GlobalBasis.Orthonormalized() : Basis.Identity;
        Vector3 heart = GlobalPosition + (Vector3.Up * _visual.LabelHeight * 0.5f) + (facing.Z * 0.9f);
        float turn = (float)GD.RandRange(-0.3, 0.3);
        for (int i = 0; i < 3; i++)
        {
            MeshInstance3D cut = Glare(CutMesh(1.6f - (i * 0.3f), 0.13f - (i * 0.025f)), i == 0 ? Colors.White.Lerp(color, 0.25f) : color);
            cut.TopLevel = true;
            cut.GlobalTransform = new Transform3D(facing.Rotated(facing.Z, turn + 0.75f + (i * 1.05f)).Scaled(Vector3.One * 0.25f), heart);
            Tween tween = cut.CreateTween();
            tween.TweenInterval(i * 0.025);
            tween.TweenProperty(cut, "scale", Vector3.One, 0.07).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
            tween.TweenProperty(cut, "transparency", 1f, 0.22).SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(cut.QueueFree));
        }

        MeshInstance3D ring = Glare(new TorusMesh { InnerRadius = 0.86f, OuterRadius = 1f, Rings = 40, RingSegments = 6 }, color);
        ring.Position = new Vector3(0f, 0.12f, 0f);
        ring.Scale = new Vector3(0.2f, 0.12f, 0.2f);
        Tween open = ring.CreateTween().SetParallel();
        open.TweenProperty(ring, "scale", new Vector3(1.9f, 0.06f, 1.9f), 0.38).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quart);
        open.TweenProperty(ring, "transparency", 1f, 0.38).SetEase(Tween.EaseType.In);
        open.Chain().TweenCallback(Callable.From(ring.QueueFree));
    }

    /// <summary>Une entaille : un losange très étiré, effilé aux deux bouts.</summary>
    private static ArrayMesh CutMesh(float half, float thick)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 left = new(-half, 0f, 0f), right = new(half, 0f, 0f), up = new(0f, thick, 0f);
        foreach (Vector3 corner in new[] { left, up, right, left, right, -up })
        {
            tool.AddVertex(corner);
        }

        return tool.Commit();
    }

    private MeshInstance3D Glare(Mesh mesh, Color color)
    {
        var glare = new MeshInstance3D
        {
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = Kept("entaille", new()
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                NoDepthTest = true,
                AlbedoColor = color * 1.6f,
            }),
        };
        AddChild(glare);
        return glare;
    }

    /// <summary>Petit nuage de poussière sous les pieds.</summary>
    public void Puff()
    {
        var dust = new CpuParticles3D
        {
            Emitting = false,
            OneShot = true,
            Amount = 6,
            Lifetime = 0.7,
            Explosiveness = 0.9f,
            Direction = Vector3.Up,
            Spread = 70f,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 0.9f,
            Gravity = new Vector3(0f, 0.3f, 0f),
            ScaleAmountMin = 0.7f,
            ScaleAmountMax = 1.8f,
            ScaleAmountCurve = ShrinkCurve,
            Mesh = ShardMesh,
            Color = new Color(0.30f, 0.26f, 0.19f),
            TopLevel = true,
        };
        AddChild(dust);
        dust.GlobalPosition = GlobalPosition + (Vector3.Up * 0.08f);
        dust.Emitting = true;
        GetTree().CreateTimer(1.2).Timeout += dust.QueueFree;
    }

    // Éclat : petit cube lumineux non éclairé, teinté par la couleur des particules.
    private static readonly BoxMesh ShardMesh = new()
    {
        Size = new Vector3(0.07f, 0.07f, 0.07f),
        Material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
        },
    };

    // Les éclats rapetissent jusqu'à disparaître.
    private static readonly Curve ShrinkCurve = MakeShrinkCurve();

    private static Curve MakeShrinkCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 1f));
        curve.AddPoint(new Vector2(1f, 0f));
        return curve;
    }

    /// <summary>Déjà mort : couché, dans la dernière image de sa chute.</summary>
    public void LieDead()
    {
        _isDead = true;
        _strides?.Drop();
        _label.Text = string.Empty;
        if (_player?.HasAnimation(_visual.DeathAnimation) == true)
        {
            Wake();
            _player.Play(_visual.DeathAnimation, customBlend: 0);
            _player.Seek(_player.CurrentAnimationLength - 0.02, update: true);
            _player.Pause();
        }
    }

    /// <summary>À terre mais vivant : couché comme après sa chute, jusqu'à <see cref="Rise"/>.</summary>
    public void Sprawl()
    {
        if (_player?.HasAnimation(_visual.DeathAnimation) == true)
        {
            Wake();
            _looping = false;
            _player.Play(_visual.DeathAnimation, customBlend: 0);
            _player.Seek(_player.CurrentAnimationLength - 0.02, update: true);
            _player.Pause();
        }
    }

    /// <summary>Il se relève : sa chute, à l'envers et sans hâte.</summary>
    public async Task Rise()
    {
        if (_player?.HasAnimation(_visual.DeathAnimation) != true)
        {
            return;
        }

        const float speed = 0.75f;
        Wake();
        _looping = false;
        _player.SpeedScale = 1f;
        _player.Play(_visual.DeathAnimation, customBlend: 0, customSpeed: -speed, fromEnd: true);
        await Wait((_player.CurrentAnimationLength / speed) - 0.25);
        PlayIdle();
    }

    /// <summary>
    /// Avance d'un pas donné sans se diriger seul : un blessé et ceux qui l'épaulent, menés d'un même mouvement.
    /// <c>null</c> : il reprend sa liberté.
    /// </summary>
    /// <param name="step">Le geste de marche à tenir.</param>
    /// <param name="phase">Où commencer le pas (0 à 1) : à trois, on ne marche pas au même pied.</param>
    public void Carried(string? step, float phase = 0f)
    {
        _shoved = step is not null;
        if (step is not null)
        {
            PlayLoop(step, 0.1, phase);
        }
        else
        {
            PlayIdle();
        }
    }

    /// <summary>En selle : assis à cette hauteur, sans marcher. <c>null</c> : il remet pied à terre.</summary>
    /// <param name="height">De combien le corps est soulevé.</param>
    /// <param name="posture">Pose tenue tant que rien ne bouge.</param>
    /// <param name="mount">La monture, dont il suivra le dos et l'allure (absente : un banc, une charrette).</param>
    public void Ride(float? height, string posture = "Ride_Idle", UnitView? mount = null)
    {
        _seated = height is not null;
        _mount = _seated ? mount : null;
        _saddle = height ?? 0f;
        _silhouette?.SetShaderParameter("slack", _seated ? 3.6f : 0.7f);
        if (_model is not null)
        {
            _model.Position = _modelRest + (Vector3.Up * (height ?? 0f));
        }

        _gait = Gait.Idle;
        Posture = _seated ? posture : null;
    }

    private UnitView? _mount;
    private float _saddle;

    /// <summary>
    /// Le corps du cavalier répond à l'allure du cheval : bassin souple au pas, enlevé au trot, penché au galop.
    /// Même instant de la foulée que lui, et le dos le porte réellement.
    /// </summary>
    private void FollowMount(UnitView mount)
    {
        string wanted = mount._gait switch { Gait.Sprint => "Ride_Gallop", Gait.Run or Gait.Trot => "Ride_Trot", Gait.Walk => "Ride_Walk", _ => "Ride_Idle" };
        if (Posture != wanted)
        {
            Posture = wanted;
        }

        if (mount._gait != Gait.Idle && mount._player is { CurrentAnimationLength: > 0 } steps && _player!.CurrentAnimation == wanted)
        {
            _player.Seek(steps.CurrentAnimationPosition / steps.CurrentAnimationLength * _player.CurrentAnimationLength);
        }

        _model!.Position = _modelRest + (Vector3.Up * (_saddle + mount.BackLift()));
    }

    /// <summary>De combien le dos est monté par rapport au repos, en mètres (quadrupèdes).</summary>
    private float BackLift()
    {
        if (_back < 0)
        {
            _backbone = _model?.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
            _back = Mathf.Max(0, _backbone?.FindBone("Torso") ?? 0);
        }

        return _backbone is null || _back < 0 ? 0f : ((_strides?.WatchedHeight ?? _backbone.GetBoneGlobalPose(_back).Origin.Y) - _backbone.GetBoneGlobalRest(_back).Origin.Y) * _visual.Scale;
    }

    private Skeleton3D? _backbone;
    private int _back = -1;

    /// <summary>
    /// Couché sur le dos dans un lit, les pieds là où il se tient et la tête derrière lui, à cette hauteur.
    /// <c>null</c> : il se lève.
    /// </summary>
    public void LieDown(float? height)
    {
        _lying = height is not null;
        // Son nom flotterait au-dessus de l'oreiller.
        NameShown = !_lying;
        if (_model is not null)
        {
            _model.Position = _modelRest + (Vector3.Up * (height ?? 0f));
        }
    }

    public bool IsLying => _lying;

    /// <summary>Presque à plat : l'oreiller relève un peu la tête.</summary>
    private const float LyingTilt = -1.45f;

    private bool _lying;
    private bool _seated;
    private bool _sneaking;

    /// <summary>Accroupi : il marche et attend plié sur ses jambes.</summary>
    public bool Sneaking
    {
        get => _sneaking;
        set
        {
            if (_sneaking == value || (value && _visual.SneakAnimation.Length == 0))
            {
                return;
            }

            _sneaking = value;
            // L'allure en cours repart avec la bonne pose.
            _looping = false;
            Posture = value ? _visual.SneakIdleAnimation : null;
        }
    }

    /// <summary>Joue la mort et reste au sol.</summary>
    public async Task Die()
    {
        _isDead = true;
        _label.Text = string.Empty;
        if (!Knows(_visual.DeathAnimation))
        {
            await FadeOut();
            return;
        }

        string[] falls = _visual.DeathVariants.Append(_visual.DeathAnimation).Where(Knows).ToArray();
        string fall = _lastBlow >= HeavyBlow && Knows(_visual.DeathHeavyAnimation) ? _visual.DeathHeavyAnimation : falls[GD.Randi() % falls.Length];
        Wake();
        Animation clip = _player!.GetAnimation(fall);
        SetLoop(clip, Animation.LoopModeEnum.None);
        _looping = false;
        _player.SpeedScale = 1f;
        _player.Play(fall, customBlend: 0.12);
        await Wait(clip.Length);
    }

    /// <summary>Disparition (fuite réussie, monstre retiré du monde).</summary>
    public async Task FadeOut()
    {
        Tween tween = CreateTween();
        tween.TweenProperty(this, "scale", Vector3.One * 0.01f, 0.45).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
        await ToSignal(tween, Tween.SignalName.Finished);
        Visible = false;
    }

    /// <summary>Arrivée en plein combat : il grandit du sol jusqu'à sa taille.</summary>
    public void FadeIn()
    {
        Vector3 full = Scale;
        Scale = full * 0.05f;
        CreateTween().TweenProperty(this, "scale", full, 0.4).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
    }

    /// <summary>Les mots encore visibles au-dessus de sa tête, du plus ancien au plus récent.</summary>
    private readonly System.Collections.Generic.List<Label3D> _words = new();

    /// <summary>Texte qui monte et s'efface au-dessus de l'unité (dégâts, « PARADE »…).</summary>
    public void ShowFloatingText(string text, Color color)
    {
        // Deux mots presque ensemble (« EN GARDE », « RIPOSTE ») : les anciens montent d'une ligne pour laisser lire le nouveau.
        _words.RemoveAll(w => !IsInstanceValid(w) || w.IsQueuedForDeletion());
        foreach (Label3D older in _words)
        {
            older.Offset += new Vector2(0f, 64f);
        }

        var label = new Label3D
        {
            Text = text,
            Position = new Vector3(0f, _visual.LabelHeight - 0.3f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 56,
            OutlineSize = 14,
            PixelSize = 0.006f,
            Modulate = color,
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.95f),
        };
        AddChild(label);
        _words.Add(label);

        Tween tween = label.CreateTween().SetParallel();
        tween.TweenProperty(label, "position:y", label.Position.Y + FloatingTextRise, FloatingTextDuration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(label, "modulate:a", 0f, FloatingTextDuration * 0.5).SetDelay(FloatingTextDuration * 0.5);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>Une réplique au-dessus de sa tête, le temps de la lire.</summary>
    public void Say(string text)
    {
        var label = new Label3D
        {
            Text = text,
            Position = new Vector3(0f, _visual.LabelHeight - 0.1f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 38,
            OutlineSize = 12,
            PixelSize = 0.005f,
            Width = 520f,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Bottom,
            Offset = new Vector2(0f, 40f),
            Modulate = new Color(1f, 0.93f, 0.78f),
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.95f),
        };
        AddChild(label);
        double seconds = 1.6 + (text.Length * 0.035);
        Tween tween = label.CreateTween();
        tween.TweenInterval(seconds);
        tween.TweenProperty(label, "modulate:a", 0f, 0.4);
        tween.TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>
    /// Chiffre de dégâts qui jaillit (§4.1) : il apparaît en grossissant d'un coup, part en arc de
    /// côté, rebondit puis s'efface. <paramref name="scale"/> grossit les gros coups.
    /// </summary>
    public void PopNumber(string text, Color color, float scale = 1f)
    {
        var label = new Label3D
        {
            Text = text,
            Position = new Vector3(0f, _visual.LabelHeight - 0.2f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 80,
            OutlineSize = 18,
            PixelSize = 0.006f,
            Modulate = color,
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.95f),
            Scale = Vector3.One * 0.2f,
        };
        AddChild(label);

        // Côté aléatoire : deux coups rapprochés ne se superposent pas.
        float side = (float)GD.RandRange(-0.7, 0.7);
        Vector3 start = label.Position;
        Tween tween = label.CreateTween().SetParallel();
        tween.TweenProperty(label, "scale", Vector3.One * 1.35f * scale, 0.09).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        tween.Chain().TweenProperty(label, "scale", Vector3.One * scale, 0.14).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "position:x", start.X + side, 0.75).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
        // Monte vite puis retombe en rebondissant (arc).
        Tween arc = label.CreateTween();
        arc.TweenProperty(label, "position:y", start.Y + 0.7f, 0.22).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
        arc.TweenProperty(label, "position:y", start.Y + 0.15f, 0.45).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Bounce);
        arc.TweenProperty(label, "modulate:a", 0f, 0.35).SetDelay(0.25);
        arc.TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>Revient au repos à la fin d'une animation jouée une fois, si rien d'autre ne l'a remplacée.</summary>
    private void ReturnToIdleAfter(string animation, double seconds)
    {
        // Un peu avant la fin : le fondu part d'un geste encore vivant, pas d'une pose figée.
        GetTree().CreateTimer(System.Math.Max(0.05, seconds - 0.12)).Timeout += () =>
        {
            if (IsInstanceValid(this) && !_isDead && _player?.CurrentAnimation == animation)
            {
                PlayIdle();
            }
        };
    }

    /// <summary>Pose tenue à la place du repos habituel (assis à table) ; <c>null</c> : debout.</summary>
    public string? Posture
    {
        get => _posture;
        set
        {
            _posture = value;
            if (_gait == Gait.Idle && !_isDead)
            {
                PlayRest();
            }
        }
    }

    private string? _posture;
    private BoneAttachment3D? _prop;
    private HeadTurn? _headTurn;

    /// <summary>Qui il regarde (<c>null</c> : droit devant lui). La tête suit, quel que soit le geste.</summary>
    public Node3D? Gaze
    {
        get => _headTurn?.Target;
        set
        {
            if (_headTurn is null && value is not null && _model?.FindChildren("*", nameof(Skeleton3D), true, false) is { Count: > 0 } skeletons)
            {
                _headTurn = new HeadTurn { Name = "HeadTurn" };
                skeletons[0].AddChild(_headTurn);
            }

            if (_headTurn is not null)
            {
                _headTurn.Target = value;
            }
        }
    }

    /// <summary>Angle de la tête par rapport au corps, en radians.</summary>
    public float HeadYaw => _headTurn?.Yaw ?? 0f;

    /// <summary>Montre ou cache le nom (il se lirait à travers les murs).</summary>
    public bool NameShown
    {
        get => _label.Visible;
        set => _label.Visible = value;
    }

    /// <summary>Un objet est dans sa main (sondes).</summary>
    public bool IsHolding => _prop is not null;

    /// <summary>Tient un objet dans la main droite (chope), sans toucher à l'équipement ; <c>null</c> : le repose.</summary>
    public void Hold(PackedScene? prop)
    {
        if (_prop is not null && _held.Remove(_prop))
        {
            _prop.QueueFree();
        }

        int before = _held.Count;
        Attach(prop, "handslot.r", null, blade: false);
        _prop = _held.Count > before ? _held[^1] : null;
    }

    /// <summary>
    /// Porte un objet contre lui (plateau, luth) : fixé au torse, il suit le dos, et les gestes prévus
    /// pour cela posent les mains dessus. L'objet garde sa taille réelle.
    /// </summary>
    /// <param name="item">L'objet.</param>
    /// <param name="at">Sa place sur le personnage au repos, aux dimensions du modèle.</param>
    public Node3D? Carry(PackedScene item, Transform3D at)
    {
        int before = _held.Count;
        Attach(item, "chest", at * new Transform3D(Basis.FromScale(Vector3.One / _visual.Scale), Vector3.Zero));
        return _held.Count > before ? _held[^1].GetChild<Node3D>(0) : null;
    }

    private string GuardPose => Armed ? _items.Select(i => i.GuardAnimation).Prepend(_visual.GuardAnimation).OrderBy(g => g == "Guard_Dual" ? 0 : 1).FirstOrDefault(g => g.Length > 0) ?? string.Empty : string.Empty;

    /// <summary>Attente du moment : garde de l'arme au combat, sinon une pose détendue.</summary>
    private void PlayRest(string? variant = null, double blend = 0.38)
    {
        _restFor = 7f + GD.Randf() * 9f;
        string guard = GuardPose;
        PlayLoop(_posture ?? (guard.Length > 0 ? guard : variant ?? _visual.IdleAnimation), blend);
    }

    /// <summary>De temps en temps, on change de pose : bras croisés, mains sur les hanches…</summary>
    private void ChangeRest(float dt)
    {
        if (_gait != Gait.Idle || Armed || _posture is not null || _visual.IdleVariants.Length == 0 || (_restFor -= dt) > 0f)
        {
            return;
        }

        string[] poses = _visual.IdleVariants.Append(_visual.IdleAnimation).Where(p => p != _player!.CurrentAnimation).ToArray();
        PlayRest(poses[GD.Randi() % poses.Length], blend: 0.7);
    }

    private float _restFor;

    /// <summary>
    /// Joue une animation en boucle. <paramref name="stride"/> : instant de la foulée (0 à 1) où
    /// reprendre ; sans lui, le fondu mêle un pied levé à un pied posé et les jambes se croisent.
    /// </summary>
    private void PlayLoop(string animation, double blend = 0.22, float stride = -1f)
    {
        if (_player is null || _isDead || string.IsNullOrEmpty(animation) || !_player.HasAnimation(animation))
        {
            return;
        }

        SetLoop(_player.GetAnimation(animation), Animation.LoopModeEnum.Linear);
        _looping = true;
        _player.SpeedScale = 1f;
        // Premier geste : pas de fondu, il partirait de la pose neutre (bras en croix).
        _player.Play(animation, customBlend: string.IsNullOrEmpty(_player.CurrentAnimation) || !_player.IsInsideTree() ? 0.0 : blend);
        if (stride >= 0)
        {
            _player.Seek(stride * _player.CurrentAnimationLength);
        }
    }

    /// <summary>
    /// Règle la boucle d'un geste, seulement si elle change. Un geste est partagé par tous ceux qui savent le faire : y
    /// écrire prévient chacun de leurs lecteurs, qui refait ses calculs. À chaque geste d'une salle pleine, c'était du
    /// travail pour rien, et le moteur y a planté une fois (écriture pendant qu'une autre scène se chargeait).
    /// </summary>
    private static void SetLoop(Animation clip, Animation.LoopModeEnum mode)
    {
        if (clip.LoopMode != mode)
        {
            clip.LoopMode = mode;
        }
    }

    private SignalAwaiter Wait(double seconds) => ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private static AnimationPlayer? SetupAnimations(UnitVisualResource visual, Node3D model)
    {
        if (visual.AnimationSources.Count == 0)
        {
            // Modèle qui embarque ses animations (créatures).
            return model.FindChild("AnimationPlayer", recursive: true, owned: false) as AnimationPlayer;
        }

        AnimationLibrary library = MergeAnimationSources(visual);
        GaitMix.AddTo(library, visual.WalkAnimation, visual.RunAnimation);

        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        model.AddChild(player);
        player.AddAnimationLibrary(string.Empty, library);
        return player;
    }

    /// <summary>Rassemble les animations de plusieurs fichiers dans une seule bibliothèque.</summary>
    private static AnimationLibrary MergeAnimationSources(UnitVisualResource visual)
    {
        var merged = new AnimationLibrary();
        foreach (PackedScene source in visual.AnimationSources)
        {
            Node root = source.Instantiate();
            if (root.FindChild("AnimationPlayer", recursive: true, owned: false) is AnimationPlayer sourcePlayer)
            {
                foreach (StringName libraryName in sourcePlayer.GetAnimationLibraryList())
                {
                    AnimationLibrary library = sourcePlayer.GetAnimationLibrary(libraryName);
                    foreach (StringName animationName in library.GetAnimationList())
                    {
                        if (!merged.HasAnimation(animationName))
                        {
                            merged.AddAnimation(animationName, library.GetAnimation(animationName));
                        }
                    }
                }
            }

            root.Free();
        }

        return merged;
    }

    /// <summary>Remplace la couleur des matériaux listés dans les données (copie : le modèle d'origine n'est pas modifié).</summary>
    private static void ApplyMaterialColors(UnitVisualResource visual, Node3D model)
    {
        if (visual.MaterialColors.Count == 0)
        {
            return;
        }

        foreach (Node node in model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var meshInstance = (MeshInstance3D)node;
            for (int surface = 0; surface < meshInstance.GetSurfaceOverrideMaterialCount(); surface++)
            {
                if (meshInstance.Mesh.SurfaceGetMaterial(surface) is BaseMaterial3D material
                    && visual.MaterialColors.TryGetValue(material.ResourceName, out Color color))
                {
                    var recolored = (BaseMaterial3D)material.Duplicate();
                    recolored.AlbedoColor = color;
                    recolored.Metallic = 0f;
                    recolored.Roughness = 0.45f;
                    meshInstance.SetSurfaceOverrideMaterial(surface, recolored);
                }
            }
        }
    }

    /// <summary>Arme à la main (combat) ; sinon elle est rangée et les mains sont libres.</summary>
    public bool Armed
    {
        get => _armed;
        set
        {
            if (_armed == value)
            {
                return;
            }

            _armed = value;
            WearItems();
            if (_gait == Gait.Idle && _looping && !_isDead)
            {
                PlayRest();
            }
        }
    }

    /// <summary>Change l'équipement visible : armes, bouclier, fourreau, carquois.</summary>
    /// <param name="items">Ce qu'il tient, ou range hors combat.</param>
    /// <param name="stowed">Ce qu'il garde dans le dos même en combat (seconde arme).</param>
    public void SetHeldItems(IEnumerable<HeldItemResource> items, IEnumerable<HeldItemResource>? stowed = null)
    {
        _items.Clear();
        _items.AddRange(items);
        _stowed.Clear();
        _stowed.AddRange(stowed ?? Enumerable.Empty<HeldItemResource>());
        WearItems();
    }

    /// <summary>Tient un outil le temps d'un geste (hache, pioche), sans toucher à l'équipement.</summary>
    public async Task PlayToolAction(string animation, PackedScene? tool, string bone)
    {
        BoneAttachment3D? before = _held.LastOrDefault();
        Attach(tool, bone, null);
        BoneAttachment3D? held = _held.LastOrDefault();
        await PlayAction(animation);
        if (held is not null && held != before && _held.Remove(held))
        {
            held.QueueFree();
        }
    }

    /// <summary>L'objet tenu en dernier (l'outil, pendant un geste). Son manche suit +Y, son tranchant regarde −X.</summary>
    public Transform3D? ToolPose()
        => _held.LastOrDefault() is { } hand && hand.GetChildCount() > 0 ? hand.GetChild<Node3D>(0).GlobalTransform : null;

    /// <summary>Où mord l'outil : le tranchant de la hache, la pointe de la pioche.</summary>
    public Vector3? ToolTip() => ToolPose() is { } pose ? pose * new Vector3(-0.4f, 0.69f, 0f) : null;

    /// <summary>Fige l'unité à un moment d'un geste, outil en main (sondes et captures).</summary>
    public void PoseAt(string animation, float share, PackedScene? tool)
    {
        _held.ForEach(h => h.QueueFree());
        _held.Clear();
        Attach(tool, "handslot.r", null);
        SetProcess(false);
        _player!.Play(animation, customBlend: 0);
        _player.SpeedScale = 0f;
        _player.Seek(_player.GetAnimation(animation).Length * share, update: true);
    }

    /// <summary>Fige l'unité telle qu'elle est, armes en main, à un moment d'un geste (studio photo).</summary>
    public void FreezeAt(string animation, float share)
    {
        SetProcess(false);
        if (_player is not null && _player.HasAnimation(animation))
        {
            _player.Play(animation, customBlend: 0);
            _player.SpeedScale = 0f;
            _player.Seek(_player.GetAnimation(animation).Length * share, update: true);
        }
    }

    private void WearItems()
    {
        foreach (BoneAttachment3D attachment in _held)
        {
            attachment.QueueFree();
        }

        _held.Clear();
        foreach (HeldItemResource item in _items)
        {
            if (_armed)
            {
                Attach(item.Model, item.Bone, null);
            }
            else
            {
                Attach(item.Model, item.StowBone, Placement(item.StowPosition, item.StowRotation));
            }

            Attach(item.Sheath, item.StowBone, Placement(item.SheathPosition, item.SheathRotation));
        }

        foreach (HeldItemResource item in _stowed)
        {
            // La place est déjà prise (deux armes à la ceinture, deux dans le dos) : l'autre côté.
            List<HeldItemResource> beside = _items.Where(i => i.StowBone == item.StowBone).ToList();
            Attach(item.Model, item.StowBone, Beside(item, beside));
            if (!_items.Any(i => i.Sheath == item.Sheath))
            {
                Transform3D sheath = Placement(item.SheathPosition, item.SheathRotation);
                Attach(item.Sheath, item.StowBone, beside.Count > 0 && item.StowBone == "hips" ? Mirror(sheath) : sheath);
            }
        }

        ApplySilhouette();
    }

    /// <summary>
    /// Où ranger la seconde arme à côté de la première : à la ceinture, de l'autre côté ; dans le dos, par-dessus, et
    /// penchée dans l'autre sens pour que les deux se croisent.
    /// </summary>
    private static Transform3D Beside(HeldItemResource item, IReadOnlyList<HeldItemResource> beside)
    {
        Transform3D place = Placement(item.StowPosition, item.StowRotation);
        if (beside.Count == 0)
        {
            return place;
        }

        if (item.StowBone == "hips")
        {
            return Mirror(place);
        }

        float lean = Lean(item);
        Transform3D crossed = lean != 0f && beside.Any(b => Mathf.Sign(Lean(b)) == Mathf.Sign(lean)) ? Mirror(place) : place;
        // Par-dessus une arme, un doigt suffit ; par-dessus un bouclier, qui est bombé, il faut plus de place.
        return crossed.Translated(new Vector3(0f, 0f, beside.Any(b => Lean(b) == 0f) ? -0.27f : -0.13f));
    }

    /// <summary>De quel côté penche le haut d'un objet long rangé dans le dos (0 : il est rond, ou droit).</summary>
    private static float Lean(HeldItemResource item)
    {
        // Un arc se range de profil : sa longueur suit l'axe Y du modèle ; toutes les autres armes suivent Z.
        bool sideways = Mathf.IsEqualApprox(Mathf.Abs(item.StowRotation.Y), 90f);
        Basis basis = Placement(item.StowPosition, item.StowRotation).Basis;
        // Les modèles sortent de Blender : leur longueur (Z là-bas) est Y ici, et la branche d'un arc (Y) est Z.
        Vector3 along = sideways ? basis.Z : basis.Y;
        float lean = along.X * along.Y;
        return Mathf.Abs(lean) < 0.05f ? 0f : lean;
    }

    /// <summary>Le même rangement de l'autre côté du corps ; le second retournement garde le modèle à l'endroit.</summary>
    private static Transform3D Mirror(Transform3D place)
    {
        Basis flip = Basis.FromScale(new Vector3(-1f, 1f, 1f));
        return new Transform3D(flip * place.Basis * flip, place.Origin with { X = -place.Origin.X });
    }

    private static Transform3D Placement(Vector3 position, Vector3 degrees)
        => new(Basis.FromEuler(degrees * (Mathf.Pi / 180f)), position);

    /// <summary>Affaiblit ce qui luit sur lui (runes, yeux) : un convive n'est pas une menace.</summary>
    public void DimGlow(float share)
    {
        foreach (MeshInstance3D mesh in _model?.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>() ?? Enumerable.Empty<MeshInstance3D>())
        {
            for (int i = 0; i < (mesh.Mesh?.GetSurfaceCount() ?? 0); i++)
            {
                if (mesh.GetActiveMaterial(i) is BaseMaterial3D { EmissionEnabled: true } material)
                {
                    var dim = (BaseMaterial3D)material.Duplicate();
                    dim.EmissionEnergyMultiplier *= share;
                    dim.AlbedoColor *= 0.45f;
                    mesh.SetSurfaceOverrideMaterial(i, dim);
                }
            }
        }
    }

    /// <summary>
    /// Le personnage se devine en silhouette derrière un mur ou un arbre (héros). S'applique aussi à
    /// ce qu'il tient en main.
    /// </summary>
    public void ShowThroughWalls(Color color)
    {
        _silhouette = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/silhouette.gdshader") };
        _silhouette.SetShaderParameter("tint", color);
        _outlined.Clear();
        ApplySilhouette();
    }

    private readonly Dictionary<Material, Material> _outlined = new();

    private void ApplySilhouette()
    {
        if (_silhouette is null || _model is null)
        {
            return;
        }

        foreach (MeshInstance3D mesh in _model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            for (int i = 0; i < (mesh.Mesh?.GetSurfaceCount() ?? 0); i++)
            {
                // Copie : la matière d'origine est partagée avec les autres personnages.
                if (mesh.GetActiveMaterial(i) is { } material && material.NextPass != _silhouette)
                {
                    // Gardée d'une tenue à l'autre : recopier tout le héros à chaque changement coûtait une image.
                    if (!_outlined.TryGetValue(material, out Material? copy))
                    {
                        copy = (Material)material.Duplicate();
                        copy.NextPass = _silhouette;
                        _outlined[material] = copy;
                    }

                    mesh.SetSurfaceOverrideMaterial(i, copy);
                }
            }
        }
    }

    /// <summary>La lanterne du porche, à la ceinture : on y voit à quelques pas.</summary>
    public bool CarriesLantern
    {
        get => _lantern is not null;
        set
        {
            if (value == CarriesLantern)
            {
                return;
            }

            _lantern?.QueueFree();
            _lantern = null;
            _lanternHook?.QueueFree();
            _lanternHook = null;
            if (!value)
            {
                return;
            }

            _lantern = new OmniLight3D { Name = "Lantern", LightColor = new Color(1f, 0.74f, 0.44f), LightEnergy = 1.9f, OmniRange = 7f, OmniAttenuation = 1.1f, Position = new Vector3(0.35f, 1.5f, 0.35f), LightVolumetricFogEnergy = 0.6f };
            AddChild(_lantern);
            int before = _held.Count;
            Attach(GD.Load<PackedScene>("res://Assets/Models/Generated/den/den_lantern.glb"), "hips", new Transform3D(Basis.Identity, new Vector3(-0.21f, 0.98f, 0.06f)));
            if (_held.Count > before)
            {
                // Elle ne se range pas avec les armes.
                _lanternHook = _held[^1];
                _held.RemoveAt(_held.Count - 1);
            }
        }
    }

    /// <summary>Où est sa main droite, dans le monde.</summary>
    public Vector3 HandAt
    {
        get
        {
            if (!IsInstanceValid(_handbone))
            {
                _handbone = _model?.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
            }

            int bone = _handbone?.FindBone("handslot.r") ?? -1;
            return bone < 0 ? GlobalPosition + Vector3.Up : _handbone!.GlobalTransform * _handbone.GetBoneGlobalPose(bone).Origin;
        }
    }

    private Skeleton3D? _handbone;
    private OmniLight3D? _lantern;
    private BoneAttachment3D? _lanternHook;

    /// <summary>
    /// Accroche un objet à un os, qu'il suivra. <paramref name="placement"/> : où il se trouve sur le
    /// personnage au repos (nul : dans la main, prise à l'origine du modèle).
    /// </summary>
    private void Attach(PackedScene? item, string bone, Transform3D? placement, bool blade = true)
    {
        if (item is null || _model?.FindChildren("*", nameof(Skeleton3D), true, false) is not { Count: > 0 } skeletons)
        {
            return;
        }

        var skeleton = (Skeleton3D)skeletons[0];
        int index = skeleton.FindBone(bone);
        if (index < 0)
        {
            Log.Warning(LogCategory, $"Os introuvable pour l'équipement : {bone}");
            return;
        }

        var attachment = new BoneAttachment3D { BoneName = bone };
        skeleton.AddChild(attachment);
        var shown = item.Instantiate<Node3D>();
        if (placement is { } place)
        {
            shown.Transform = skeleton.GetBoneGlobalRest(index).AffineInverse() * place;
        }
        else if (blade && bone == "handslot.r")
        {
            // Nos armes ont le tranchant vers −X ; dans la main droite, les doigts regardent +X. Sans ce demi-tour, la
            // hache frappe du dos (mesuré par ProbeWork).
            shown.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero) * shown.Transform;
        }

        attachment.AddChild(shown);
        CatchRim(shown);
        _held.Add(attachment);
    }
}
