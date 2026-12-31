using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Town;
using Isekai.Simulation.Controls;

namespace Isekai.Presentation.Hands;

/// <summary>
/// Les gestes importants, vus par les yeux du héros : marteler une pièce, panser une plaie.
/// Une petite scène à part (sa caméra, ses lumières) qui couvre l'écran le temps du geste.
/// </summary>
/// <remarks>
/// La pièce est acquise quoi qu'il arrive ; bien frapper la rend parfaite (<see cref="HammerWork"/>). ÉCHAP passe
/// toujours le geste, pour qu'une centième lame ne soit jamais une corvée. Repère : X à droite, Y en haut, la table de
/// l'enclume à 0, le héros du côté +Z.
/// </remarks>
public partial class HandsStage : CanvasLayer
{
    private static readonly Color Straw = new(1f, 0.82f, 0.35f);
    private static readonly Vector3 RightShoulder = new(0.27f, 0.36f, 0.62f);
    private static readonly Vector3 LeftShoulder = new(-0.30f, 0.34f, 0.60f);

    // Le marteau est incliné dans le poing : à l'impact, le manche est à plat et la tête tombe droit.
    private const float HammerLean = -30f;
    private static readonly Vector3 HammerFace = ArmView.ToolPoint + (new Basis(Vector3.Back, Mathf.DegToRad(HammerLean)) * new Vector3(-0.262f, 0.060f, 0f));

    private readonly GesturesResource _data;
    private readonly List<ShaderMaterial> _piece = new();
    private ColorRect _fade = null!;
    private SubViewportContainer _frame = null!;
    private SubViewport _view = null!;
    private Node3D? _set;
    private Camera3D _camera = null!;
    private OmniLight3D _fire = null!;
    private Godot.Environment _air = null!;
    private Label _hint = null!;
    private Label _title = null!;
    private bool _clicked;

    // La lueur se dessine à plat, par-dessus la scène : sur un fer blanc de chaleur, une lumière ne se verrait pas.
    private Control _glimmer = null!;
    private HammerWork? _work;
    private double _reach;
    private readonly List<bool> _blows = new();
    private float _edgeLow;
    private float _edgeHigh;
    private float _aim;

    // Hauteur où tombe le coup : le dessus de l'enclume, ou le fond du mortier.
    private float _face;
    private double _glow = -1;
    private bool _skipped;
    private float _kick;
    private double _time;
    private float _fireEnergy;

    /// <param name="data">Outils et décor.</param>
    public HandsStage(GesturesResource data) => _data = data;

    /// <summary>Un geste est en cours : rien d'autre ne répond.</summary>
    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 20;
        Visible = false;
        _fade = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_fade);
        _frame = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        _frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_frame);
        _view = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, HandleInputLocally = false };
        _frame.AddChild(_view);
        _air = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.012f, 0.010f, 0.010f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.60f, 0.52f, 0.48f),
            AmbientLightEnergy = 0.45f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.25f,
            GlowEnabled = true,
            GlowIntensity = 0.7f,
            SsaoEnabled = true,
            SsaoRadius = 0.12f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogLightColor = new Color(0.030f, 0.022f, 0.020f),
            FogDensity = 1f,
            FogDepthBegin = 0.9f,
            FogDepthEnd = 4.5f,
        };
        _view.AddChild(new WorldEnvironment { Environment = _air });
        _camera = new Camera3D { Fov = 52f, Near = 0.02f };
        _view.AddChild(_camera);
        var key = new SpotLight3D { LightColor = new Color(1f, 0.90f, 0.78f), LightEnergy = 2.1f, SpotRange = 4f, SpotAngle = 38f, ShadowEnabled = true, ShadowBias = 0.01f };
        _view.AddChild(key);
        key.LookAtFromPosition(new Vector3(-0.55f, 1.35f, 0.55f), Vector3.Zero);
        _view.AddChild(new OmniLight3D { LightColor = new Color(0.92f, 0.90f, 1f), LightEnergy = 0.45f, LightSpecular = 0f, OmniRange = 2f, Position = new Vector3(-0.15f, 0.55f, 0.75f) });
        _fire = new OmniLight3D { LightColor = new Color(1f, 0.46f, 0.16f), OmniRange = 3f, Position = new Vector3(-0.35f, 0.15f, -1.0f) };
        _view.AddChild(_fire);

        _glimmer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _glimmer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _glimmer.Draw += DrawGlimmer;
        AddChild(_glimmer);

        _title = new Label { ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _title.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide, margin: 46);
        AddChild(_title);
        _hint = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide, margin: 34);
        // Les mains passent dessous : un bord sombre garde les mots lisibles.
        _hint.AddThemeConstantOverride("outline_size", 10);
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.03f, 0.08f, 0.9f));
        AddChild(_hint);
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _time += delta;
        _glimmer.QueueRedraw();
        _kick = Mathf.MoveToward(_kick, 0f, (float)delta * 5f);
        _fire.LightEnergy = _fireEnergy * (1f + (0.16f * Mathf.Sin((float)_time * 11f)) + (0.10f * Mathf.Sin((float)_time * 23f)));
        // La vue respire et encaisse les coups.
        float shake = Game.Instance.Settings.ScreenShake * _kick;
        _camera.HOffset = (Mathf.Sin((float)_time * 0.9f) * 0.003f) + (Mathf.Sin((float)_time * 71f) * 0.006f * shake);
        _camera.VOffset = (Mathf.Sin((float)_time * 1.3f) * 0.003f) - (0.016f * shake);
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!Visible)
        {
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            _skipped = true;
        }
        else if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            || (inputEvent is InputEventKey { Pressed: true, Echo: false } && (inputEvent.IsActionPressed(InputActions.Interact) || inputEvent.IsActionPressed(InputActions.React))))
        {
            _clicked = true;
        }

        if (inputEvent is not InputEventMouseMotion)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    // ───────────────────────────── Marteler ─────────────────────────────

    /// <summary>Quelques coups de marteau, un par clic ; la pièce se redresse et la forge crache des étincelles.</summary>
    /// <param name="recipe">Ce qu'on fabrique (sa pièce, son pli, au feu ou à froid).</param>
    /// <param name="title">Nom de la pièce.</param>
    /// <param name="wear">État des mains.</param>
    /// <param name="work">Où ça brille, et ce que valent les coups.</param>
    /// <param name="show">Montrer d'abord le geste (la première fois).</param>
    /// <param name="auto">Sans attendre les clics (vérifications, captures).</param>
    /// <returns>La pièce est-elle parfaite ?</returns>
    public async Task<int> Hammer(RecipeResource recipe, string title, HandWear wear, HammerWork work, bool show = false, bool auto = false)
    {
        if (IsOpen || recipe.Piece is null)
        {
            return 0;
        }

        bool hot = recipe.NeedsMaster;
        Node3D set = Open(title, hot ? 2.6f : 0f, outdoors: !hot);
        _face = 0.014f;
        set.AddChild((hot ? _data.Anvil : _data.Stone).Instantiate());
        set.AddChild(Floor(hot));
        if (hot)
        {
            Node3D hearth = _data.Hearth.Instantiate<Node3D>();
            hearth.Position = new Vector3(-0.35f, -0.75f, -1.25f);
            set.AddChild(hearth);
        }

        Look(new Vector3(0.02f, 0.58f, 0.62f), new Vector3(0.01f, 0.03f, -0.06f));

        // La pièce et la main (ou la pince) qui la tient bougent ensemble.
        var held = new Node3D { Position = new Vector3(recipe.PieceOffset, 0.001f, 0f) };
        set.AddChild(held);
        Node3D piece = recipe.Piece.Instantiate<Node3D>();
        held.AddChild(piece);
        Heat(piece);
        MeasurePiece(piece, recipe);
        SetPiece(recipe.Bend, hot ? 1f : 0f);
        var gripAt = new Vector3(recipe.GripAt, 0.012f, 0f);
        if (hot)
        {
            Node3D tongs = _data.Tongs.Instantiate<Node3D>();
            held.AddChild(tongs);
            tongs.Position = gripAt - new Vector3(0.245f, -0.006f, 0f);
            gripAt = tongs.Position + new Vector3(-0.02f, 0f, 0f);
        }

        ArmView left = Arm(true, wear);
        // À froid, la main tient la pièce elle-même, du bout des doigts.
        left.Pose(hot ? HandPose.Manche : HandPose.Poing, 0);
        Vector3 grip = hot ? ArmView.HandlePoint : ArmView.GripPoint;
        ArmView right = Arm(false, wear);
        right.Pose(HandPose.Marteau, 0);
        right.Hold((hot ? _data.Hammer : _data.FieldHammer).Instantiate<Node3D>(), ArmView.ToolPoint, new Vector3(0f, 0f, HammerLean));

        void Hold(float jolt) => left.Reach(held.Position + gripAt + new Vector3(0f, jolt, 0f), grip, new Vector3(0.10f, -0.18f, -1f), new Vector3(-0.25f, 1f, 0f), LeftShoulder);
        void Swing(float raise, float x)
        {
            // raise : 0 à l'impact, 1 bras levé. Le poing monte et la tête du marteau bascule en arrière.
            float turn = Mathf.DegToRad(-HammerLean + (62f * raise));
            var fingers = new Vector3(0f, -Mathf.Cos(turn), -Mathf.Sin(turn));
            right.Reach(new Vector3(x + (0.05f * raise), 0.016f + (0.24f * raise), 0.13f * raise), HammerFace, fingers, new Vector3(1f, 0.15f, 0f), RightShoulder);
        }

        Hold(0f);
        _aim = 0.5f;
        Swing(0.42f, Along(_aim));
        // Une petite pièce laisse moins de place : on tolère d'autant plus d'écart.
        _reach = Mathf.Clamp(0.020f / (_edgeHigh - _edgeLow), 0.10f, 0.45f);
        _glow = -1;
        ShowRule();
        await FadeIn();
        await Demonstrate(show, aim => Swing(0.42f, Along(aim)), async x =>
        {
            await Play(0.20, t => Swing(Mathf.Lerp(0.42f, 1f, Mathf.Ease(t, 0.4f)), x));
            await Play(0.085, t => Swing(1f - (t * t), x));
            Strike(set, new Vector3(x, 0.014f, 0f), hot ? Matter.HotIron : Matter.Stone, good: true);
            await Play(0.30, t => Swing(0.42f * Mathf.Ease(t, 0.45f), x));
        });
        _work = work;
        for (int blow = 0; blow < HammerWork.Blows && !_skipped; blow++)
        {
            double off = await WaitForBlow(work, auto, aim => Swing(0.42f, Along(aim)));
            if (_skipped)
            {
                break;
            }

            float x = Along(_aim);
            _glow = -1;
            bool good = work.Strike(_aim, _reach, off);

            // Le bras monte sans hâte, tombe vite, rebondit.
            await Play(0.20, t => Swing(Mathf.Lerp(0.42f, 1f, Mathf.Ease(t, 0.4f)), x));
            await Play(0.085, t => Swing(1f - (t * t), x));
            _blows.Add(good);
            Strike(set, new Vector3(x, 0.014f, 0f), hot ? Matter.HotIron : Matter.Stone, good);
            float done = (blow + 1f) / HammerWork.Blows;
            float before = blow / (float)HammerWork.Blows;
            await Play(0.24, t =>
            {
                Swing(0.42f * Mathf.Ease(t, 0.45f), x);
                held.Position = new Vector3(recipe.PieceOffset, 0.001f + (0.010f * Mathf.Sin(Mathf.Min(1f, t * 2.2f) * Mathf.Pi)), 0f);
                Hold(0f);
                SetPiece(recipe.Bend * (1f - Mathf.Lerp(before, done, Mathf.Ease(Mathf.Min(1f, t * 3f), 0.3f))), hot ? 1f - (0.55f * Mathf.Lerp(before, done, t)) : 0f);
            });
        }

        if (!_skipped)
        {
            // La pièce finie, qu'on tourne vers la lumière.
            Verdict(work, "PIÈCE PARFAITE", "BELLE PIÈCE");

            await Play(0.75, t =>
            {
                float lift = Mathf.SmoothStep(0f, 1f, t);
                held.Position = new Vector3(recipe.PieceOffset, 0.001f + (0.10f * lift), 0.05f * lift);
                held.Rotation = new Vector3(0.55f * lift, 0f, 0.10f * lift);
                left.Reach(held.Transform * gripAt, grip, new Vector3(0.10f, -0.18f - (0.3f * lift), -1f), new Vector3(-0.25f, 1f, 0.2f * lift), LeftShoulder);
                Swing(0.42f - (0.25f * lift), Mathf.Lerp(Along(_aim), 0.16f, lift));
            });
            if (work.IsFine)
            {
                await Play(0.5, _ => { });
            }
        }

        _work = null;
        await Close();
        return _skipped ? 0 : work.Good;
    }

    /// <summary>
    /// Piler des plantes : le même jeu que le marteau, avec un mortier qu'on pose n'importe où. L'alchimie des débuts n'a pas
    /// d'atelier (remarque de l'auteur, 29/12/2026).
    /// </summary>
    /// <param name="title">Nom du mélange.</param>
    /// <param name="wear">État des mains.</param>
    /// <param name="work">Où ça brille, et ce que valent les coups.</param>
    /// <param name="indoors">À l'atelier plutôt que dehors.</param>
    /// <param name="show">Montrer d'abord le geste (la première fois).</param>
    /// <param name="auto">Sans attendre les clics (vérifications, captures).</param>
    /// <returns>Combien de coups justes.</returns>
    public async Task<int> Pound(string title, HandWear wear, HammerWork work, bool indoors, bool show = false, bool auto = false)
    {
        if (IsOpen)
        {
            return 0;
        }

        Node3D set = Open(title, indoors ? 0.8f : 0f, outdoors: !indoors);
        set.AddChild(_data.Stone.Instantiate());
        set.AddChild(Floor(indoors));
        set.AddChild(_data.Mortar.Instantiate());
        Look(new Vector3(0.02f, 0.60f, 0.50f), new Vector3(0.01f, 0.06f, -0.03f));
        (_edgeLow, _edgeHigh, _face) = (-0.056f, 0.056f, 0.052f);

        ArmView left = Arm(true, wear);
        left.Pose(HandPose.Plat, 0);
        // La paume contre le flanc du mortier, pour qu'il ne tourne pas.
        left.Reach(new Vector3(-0.128f, 0.045f, 0.015f), new Vector3(0f, 0.055f, -0.014f), new Vector3(0.30f, -0.22f, -1f), new Vector3(-1f, 0.45f, -0.2f), LeftShoulder);
        ArmView right = Arm(false, wear);
        right.Pose(HandPose.Manche, 0);
        right.Hold(_data.Pestle.Instantiate<Node3D>(), ArmView.HandlePoint, Vector3.Zero);
        Vector3 tip = ArmView.HandlePoint + new Vector3(0.130f, 0f, 0f);
        void Swing(float raise, float x) => right.Reach(new Vector3(x + (0.012f * raise), _face - 0.008f + (0.105f * raise), 0.02f * raise), tip, new Vector3(-0.45f, -0.05f, -1f), new Vector3(1f, 0.10f + (0.15f * raise), -0.45f), RightShoulder);

        _aim = 0.5f;
        Swing(0.5f, Along(_aim));
        _reach = 0.20;
        _glow = -1;
        ShowRule();
        await FadeIn();
        await Demonstrate(show, aim => Swing(0.5f, Along(aim)), async x =>
        {
            await Play(0.13, t => Swing(Mathf.Lerp(0.5f, 1f, Mathf.Ease(t, 0.4f)), x));
            await Play(0.08, t => Swing(1f - (t * t), x));
            Strike(set, new Vector3(x, _face, 0f), Matter.Leaves, good: true);
            await Play(0.42, t => Swing(0.5f * t, x));
        });
        _work = work;
        while (!work.IsDone && !_skipped)
        {
            double off = await WaitForBlow(work, auto, aim => Swing(0.5f, Along(aim)));
            if (_skipped)
            {
                break;
            }

            float x = Along(_aim);
            _glow = -1;
            bool good = work.Strike(_aim, _reach, off);
            await Play(0.13, t => Swing(Mathf.Lerp(0.5f, 1f, Mathf.Ease(t, 0.4f)), x));
            await Play(0.08, t => Swing(1f - (t * t), x));
            _blows.Add(good);
            Strike(set, new Vector3(x, _face, 0f), Matter.Leaves, good);

            // Un tour de pilon écrase ce qu'on vient de frapper.
            await Play(0.30, t => Swing(0.05f * Mathf.Sin(t * Mathf.Pi), x + (0.014f * Mathf.Sin(t * Mathf.Tau))));
            await Play(0.12, t => Swing(0.5f * t, x));
        }

        if (!_skipped)
        {
            Verdict(work, "MÉLANGE PARFAIT", "BEAU MÉLANGE");
            await Play(work.IsFine ? 0.9 : 0.3, _ => { });
        }

        _work = null;
        await Close();
        return _skipped ? 0 : work.Good;
    }

    /// <summary>Coups montrés avant de rendre l'outil.</summary>
    private const int ShownBlows = 2;

    /// <summary>
    /// La première fois d'un métier, les mains du héros montrent le geste, au ralenti : aller sur l'étoile, attendre le cercle,
    /// frapper. Rien ne compte, et un clic suffit pour prendre l'outil.
    /// </summary>
    private async Task Demonstrate(bool show, Action<float> hover, Func<float, Task> strike)
    {
        if (!show)
        {
            return;
        }

        _showing = true;
        // La graine est toujours la même : la démonstration se ressemble d'un métier à l'autre.
        var work = new HammerWork(1, new Isekai.Simulation.Common.SeededRandom(5));
        _work = work;
        for (int blow = 0; blow < ShownBlows && !_skipped; blow++)
        {
            await WaitForBlow(work, auto: true, hover);
            if (_clicked)
            {
                break;
            }

            float x = Along(_aim);
            _glow = -1;
            _hint.Text = "CLIC !";
            await strike(x);
            work.Strike(_aim, _reach, 0);
        }

        (_showing, _clicked, _glow) = (false, false, -1);
        _work = null;
        if (!_skipped)
        {
            _hint.Text = "À TOI";
            await Play(0.7, _ => { });
        }
    }

    private bool _showing;

    /// <summary>Les mains montrent le geste, elles ne travaillent pas encore (sondes).</summary>
    public bool IsShowing => _showing;

    /// <summary>Une seule consigne à la fois, celle du moment : attendre, viser, frapper.</summary>
    private void ShowRule()
    {
        string skip = InputActions.KeyOf(InputActions.Cancel);
        string hit = InputActions.OnPad ? Game.Instance.Pad.NameOf(PadContext.Menu, PadOrder.Confirm) : "CLIC";
        string text = _showing ? "REGARDE   ·   CLIC : À TOI"
            : _work is not { } work || (_glow <= 0 && !work.IsCold) ? $"ATTENDS L’ÉTOILE   ·   {skip} : PASSER"
            : work.IsCold ? $"C’EST TROP TARD POUR LA PERFECTION   ·   {hit} : FINIR"
            : OnSpot(work) ? $"{hit} QUAND LE CERCLE TOUCHE L’ÉTOILE"
            : $"VISE L’ÉTOILE   ·   {skip} : PASSER";
        if (_hint.Text != text)
        {
            _hint.Text = text;
        }
    }

    private bool OnSpot(HammerWork work) => Math.Abs(_aim - work.Spot) <= _reach;

    private void Verdict(HammerWork work, string praise, string fine)
    {
        _hint.Text = work.IsPerfect ? praise : work.IsFine ? fine : string.Empty;
        if (work.IsPerfect)
        {
            Game.Instance.Audio.Play(Sfx.LevelUp, -6f);
        }
    }

    /// <summary>Un endroit de la pièce (0 à 1), en position sur l'enclume.</summary>
    private float Along(float at) => Mathf.Lerp(_edgeLow, _edgeHigh, at);

    /// <summary>La partie qu'on peut frapper : le métal, moins ce que tient la main, sans quitter l'enclume.</summary>
    private void MeasurePiece(Node3D piece, RecipeResource recipe)
    {
        float low = float.MaxValue, high = float.MinValue;
        foreach (MeshInstance3D mesh in piece.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            Aabb box = mesh.GetAabb();
            low = Mathf.Min(low, box.Position.X + mesh.Position.X);
            high = Mathf.Max(high, box.End.X + mesh.Position.X);
        }

        _edgeLow = Mathf.Max(Mathf.Max(low + 0.008f, recipe.GripAt + 0.05f) + recipe.PieceOffset, -0.09f);
        _edgeHigh = Mathf.Min(high - 0.012f + recipe.PieceOffset, 0.12f);
        if (_edgeHigh - _edgeLow < 0.03f)
        {
            float middle = (_edgeLow + _edgeHigh) / 2f;
            (_edgeLow, _edgeHigh) = (middle - 0.015f, middle + 0.015f);
        }
    }

    /// <summary>
    /// Le marteau suit la souris (ou le stick) au-dessus de la pièce, jusqu'au coup. La lueur monte, tient, s'éteint, et
    /// revient ailleurs.
    /// </summary>
    /// <returns>Écart entre le coup et l'instant où le cercle touche l'étoile, en secondes.</returns>
    private async Task<double> WaitForBlow(HammerWork work, bool auto, Action<float> hover)
    {
        const double Dark = -0.22;
        _clicked = false;
        _glow = Dark;
        while (!_clicked && !_skipped)
        {
            double delta = GetProcessDeltaTime();
            _glow = work.IsCold ? Dark : _glow + (_showing ? delta * 0.6 : delta);
            if (_glow > work.Closing + work.Window)
            {
                work.Fade();
                _glow = Dark;
            }

            float wanted = auto ? (float)work.Spot : Aimed();
            _aim = Mathf.Lerp(_aim, wanted, 1f - Mathf.Exp(-(float)delta * 22f));
            hover(_aim);
            ShowRule();
            if (auto && _glow >= work.Closing)
            {
                break;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        return _glow - work.Closing;
    }

    /// <summary>Où l'on vise : la souris, ramenée sur l'enclume ; ou le stick et les flèches.</summary>
    private float Aimed()
    {
        float push = Input.GetAxis(InputActions.MoveLeft, InputActions.MoveRight);
        if (InputActions.OnPad || Mathf.Abs(push) > 0.1f)
        {
            _steer = Mathf.Clamp(_steer + (push * (float)GetProcessDeltaTime() * 1.8f), 0f, 1f);
            _steered = true;
            return _steer;
        }

        Vector2 mouse = _frame.GetLocalMousePosition();
        if (_steered && mouse.DistanceTo(_mouseWas) < 4f)
        {
            return _steer;
        }

        _steered = false;
        _mouseWas = mouse;
        Vector2 at = mouse / _frame.Size * new Vector2(_view.Size.X, _view.Size.Y);
        Vector3 from = _camera.ProjectRayOrigin(at), way = _camera.ProjectRayNormal(at);
        float x = way.Y < -0.01f ? (from + (way * ((_face - from.Y) / way.Y))).X : 0f;
        _steer = Mathf.Clamp(Mathf.InverseLerp(_edgeLow, _edgeHigh, x), 0f, 1f);
        return _steer;
    }

    private float _steer = 0.5f;
    private bool _steered;
    private Vector2 _mouseWas;

    /// <summary>Là où ça brille, le temps qu'il reste, et les coups déjà donnés.</summary>
    private void DrawGlimmer()
    {
        if (_work is not { } work)
        {
            return;
        }

        var scale = new Vector2(_glimmer.Size.X / Mathf.Max(1, _view.Size.X), _glimmer.Size.Y / Mathf.Max(1, _view.Size.Y));
        Vector2 Screen(float along) => _camera.UnprojectPosition(new Vector3(Along(along), _face + 0.002f, 0f)) * scale;
        if (_glow > 0 && !work.IsCold)
        {
            float rise = Mathf.Clamp((float)(_glow / 0.16), 0f, 1f);
            // Le cercle part de loin et rejoint l'étoile pile à l'heure : c'est la parade, sur l'enclume.
            float left = (float)((work.Closing - _glow) / work.Closing);
            float ring = 14f + (62f * Mathf.Max(0f, left)) + (24f * Mathf.Min(0f, left));
            Vector2 at = Screen((float)work.Spot);
            // Un halo bleu : la seule couleur froide de la forge, elle saute aux yeux sur le fer rouge. Il passe à l'or au
            // moment de frapper, si l'outil est au-dessus.
            bool ready = OnSpot(work) && Math.Abs(_glow - work.Closing) <= work.Window;
            Color tint = ready ? Inks.Gold : Inks.Halo;
            _glimmer.DrawCircle(at, (ready ? 40f : 24f) * rise, tint with { A = (ready ? 0.45f : 0.30f) * rise });
            _glimmer.DrawArc(at, ring, 0f, Mathf.Tau, 48, Inks.Outline with { A = 0.7f * rise }, 6f, true);
            _glimmer.DrawArc(at, ring, 0f, Mathf.Tau, 48, tint with { A = rise }, ready ? 5f : 3f, true);
            ItemSlot.DrawStar(_glimmer, at, (ready ? 21f : 15f) * rise, OnSpot(work) ? Inks.Gold : Colors.White);
        }

        // Quatre éclats en haut : un par coup, doré quand il est tombé juste.
        for (int i = 0; i < HammerWork.Blows; i++)
        {
            var at = new Vector2((_glimmer.Size.X / 2f) + ((i - 1.5f) * 40f), 104f);
            Color color = i >= _blows.Count ? new Color(1f, 1f, 1f, 0.18f) : _blows[i] ? Inks.Gold : new Color(0.42f, 0.42f, 0.46f);
            ItemSlot.DrawStar(_glimmer, at, i < _blows.Count && _blows[i] ? 15f : 11f, color);
        }

        // Dessous, les lueurs qu'on peut encore laisser passer : elles s'éteignent une à une.
        for (int i = 0; i < HammerWork.SpareGlimmers; i++)
        {
            var at = new Vector2((_glimmer.Size.X / 2f) + ((i - ((HammerWork.SpareGlimmers - 1) / 2f)) * 24f), 134f);
            _glimmer.DrawCircle(at, 5f, i < work.Spare ? Inks.Halo : new Color(1f, 1f, 1f, 0.16f));
        }
    }

    /// <summary>Ce qu'on frappe : le son et les éclats changent.</summary>
    private enum Matter
    {
        HotIron,
        Stone,
        Leaves,
    }

    private void Strike(Node3D set, Vector3 at, Matter matter, bool good)
    {
        bool hot = matter == Matter.HotIron;
        bool leaves = matter == Matter.Leaves;
        _kick = good ? 1.2f : 0.8f;
        if (good)
        {
            // La matière chante quand le coup est juste.
            Game.Instance.Audio.Play(leaves ? Sfx.Pluck : Sfx.Block, 2f, 1.5f);
        }

        if (!leaves)
        {
            Game.Instance.Audio.Play(Sfx.Mine);
        }

        Game.Instance.Audio.Play(hot ? Sfx.Block : Sfx.BodyStone);
        var sparks = new CpuParticles3D
        {
            Position = at,
            OneShot = true,
            Explosiveness = 1f,
            Amount = (hot ? 34 : 10) * (good ? 2 : 1),
            Lifetime = hot ? 0.55 : 0.32,
            Direction = Vector3.Up,
            Spread = 78f,
            InitialVelocityMin = 0.5f,
            InitialVelocityMax = hot ? 2.1f : 1.1f,
            Gravity = new Vector3(0f, -4.5f, 0f),
            ScaleAmountMin = 0.4f,
            ScaleAmountMax = 1f,
            Mesh = new BoxMesh
            {
                Size = Vector3.One * 0.0045f,
                Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = leaves ? new Color(0.22f, 0.50f, 0.14f) : new Color(3.2f, 1.5f, 0.45f) },
            },
        };
        set.AddChild(sparks);
        sparks.Emitting = true;
        if (leaves)
        {
            return;
        }

        var flash = new OmniLight3D { Position = at + new Vector3(0f, 0.05f, 0f), LightColor = new Color(1f, 0.62f, 0.25f), LightEnergy = hot ? 1.6f : 0.5f, OmniRange = 0.9f };
        set.AddChild(flash);
        flash.CreateTween().TweenProperty(flash, "light_energy", 0f, 0.16);
    }

    /// <summary>Remplace les matières de la pièce par celle qui sait plier et rougir.</summary>
    private void Heat(Node3D piece)
    {
        _piece.Clear();
        foreach (MeshInstance3D mesh in piece.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                var material = new ShaderMaterial { Shader = _data.PieceShader };
                if (mesh.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D source)
                {
                    material.SetShaderParameter("albedo", source.AlbedoColor);
                    material.SetShaderParameter("roughness", source.Roughness);
                    material.SetShaderParameter("metallic", source.ResourceName is "acier" or "cuivre" ? 0.55f : 0.1f);
                }

                mesh.SetSurfaceOverrideMaterial(i, material);
                _piece.Add(material);
            }
        }
    }

    private void SetPiece(float bend, float heat)
    {
        foreach (ShaderMaterial material in _piece)
        {
            material.SetShaderParameter("bend", bend);
            material.SetShaderParameter("heat", heat);
        }
    }

    // ───────────────────────────── Panser ─────────────────────────────

    /// <summary>Le héros enroule un bandage autour de sa main gauche. Tout seul : c'est court.</summary>
    /// <param name="before">Mains avant.</param>
    /// <param name="after">Mains après (bandées).</param>
    public async Task Dress(HandWear before, HandWear after)
    {
        if (IsOpen)
        {
            return;
        }

        Node3D set = Open(string.Empty, 0.2f);
        set.AddChild(Floor(true));
        Look(new Vector3(0f, 0.34f, 0.46f), new Vector3(0f, 0.12f, 0f));
        ArmView left = Arm(true, before with { Bandaged = false });
        left.Pose(HandPose.Plat, 0);
        ArmView right = Arm(false, before with { Bandaged = false });
        right.Pose(HandPose.Pince, 0);
        Node3D roll = _data.BandageRoll.Instantiate<Node3D>();
        set.AddChild(roll);
        var strip = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.052f, 0.0015f, 1f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.74f, 0.66f), Roughness = 1f },
        };
        set.AddChild(strip);

        // La paume, doigts vers la droite : le linge tourne autour, dans le plan YZ.
        var palm = new Vector3(0.02f, 0.13f, 0.02f);
        left.Reach(palm, new Vector3(0f, 0.055f, 0f), new Vector3(1f, 0.10f, -0.28f), new Vector3(0f, 0.55f, 1f), LeftShoulder);
        _hint.Text = $"{InputActions.KeyOf(InputActions.Cancel)} : PASSER";
        void Wind(float turns)
        {
            float a = (turns * Mathf.Tau) + 0.6f;
            float r = 0.095f;
            Vector3 at = palm + new Vector3(0.006f * Mathf.Sin(turns * 5f), Mathf.Sin(a) * r, (Mathf.Cos(a) * r) + 0.01f);
            Vector3 from = palm + new Vector3(0f, Mathf.Sin(a + 0.9f) * 0.030f, Mathf.Cos(a + 0.9f) * 0.024f);
            roll.Position = at;
            roll.Rotation = new Vector3(a * 2f, 0f, 0f);
            strip.Position = (at + from) * 0.5f;
            // Le linge reste à plat : sa largeur suit l'axe du rouleau, sa longueur va de la main au rouleau.
            Vector3 way = (at - from).Normalized();
            strip.Basis = new Basis(Vector3.Right, way.Cross(Vector3.Right), way * at.DistanceTo(from));
            right.Reach(at + new Vector3(0.035f, 0f, 0f), ArmView.PinchPoint, new Vector3(-0.85f, 0.25f, -0.55f), new Vector3(0.35f, 0.75f, 0.55f), RightShoulder);
        }

        Wind(0f);
        await FadeIn();
        Game.Instance.Audio.Play(Sfx.Equip);
        for (int turn = 0; turn < 3 && !_skipped; turn++)
        {
            float start = turn;
            await Play(0.44, t => Wind(start + Mathf.SmoothStep(0f, 1f, t)));
            Game.Instance.Audio.Play(Sfx.Pluck);
            if (turn == 0)
            {
                left.Wear(after with { Bandaged = true });
            }
        }

        if (!_skipped)
        {
            strip.Visible = false;
            left.Pose(HandPose.Poing, 0.25);
            await Play(0.6, t => right.Reach(palm + new Vector3(0.05f + (0.22f * t), 0.02f - (0.16f * t), 0.10f + (0.12f * t)), ArmView.PinchPoint, new Vector3(-0.85f, 0.25f, -0.55f), new Vector3(0.35f, 0.75f, 0.55f), RightShoulder), t => roll.Position = right.Transform * (right.HandTransform * ArmView.PinchPoint));
        }

        await Close();
    }

    // ───────────────────────────── Scène ─────────────────────────────

    private Node3D Open(string title, float fire, bool outdoors = false)
    {
        // Loin de la forge, il fait jour : le ciel éclaire, et le lointain se perd dans un vert pâle.
        _air.BackgroundColor = outdoors ? new Color(0.22f, 0.30f, 0.27f) : new Color(0.012f, 0.010f, 0.010f);
        _air.FogLightColor = outdoors ? new Color(0.22f, 0.30f, 0.27f) : new Color(0.030f, 0.022f, 0.020f);
        _air.AmbientLightColor = outdoors ? new Color(0.70f, 0.78f, 0.82f) : new Color(0.60f, 0.52f, 0.48f);
        _air.AmbientLightEnergy = outdoors ? 0.8f : 0.45f;
        _skipped = false;
        _blows.Clear();
        _work = null;
        _glow = -1;
        _kick = 0f;
        _fireEnergy = fire;
        _title.Text = title.ToUpperInvariant();
        _title.Modulate = Straw;
        _set = new Node3D();
        _view.AddChild(_set);
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        _frame.Modulate = new Color(1f, 1f, 1f, 0f);
        _fade.Color = new Color(0f, 0f, 0f, 0f);
        Visible = true;
        return _set;
    }

    private void Look(Vector3 from, Vector3 at) => _camera.LookAtFromPosition(from, at);

    private ArmView Arm(bool left, HandWear wear)
    {
        ArmView arm = ArmView.Create(_data.Hands, left, 1f);
        arm.Wear(wear);
        arm.Pole = new Vector3(left ? -0.55f : 0.55f, -1f, 0.1f);
        _set!.AddChild(arm);
        return arm;
    }

    /// <summary>Terre battue de l'atelier, ou herbe sombre en pleine nature.</summary>
    private static MeshInstance3D Floor(bool indoors) => new()
    {
        Position = new Vector3(0f, -0.76f, 0f),
        Mesh = new CylinderMesh { TopRadius = 9f, BottomRadius = 9f, Height = 0.02f, RadialSegments = 24 },
        MaterialOverride = new StandardMaterial3D { AlbedoColor = indoors ? new Color(0.16f, 0.115f, 0.08f) : new Color(0.10f, 0.13f, 0.07f), Roughness = 1f },
    };

    private async Task FadeIn() => await Play(0.22, t =>
    {
        _frame.Modulate = new Color(1f, 1f, 1f, t);
        _fade.Color = new Color(0f, 0f, 0f, t);
    });

    private async Task Close()
    {
        _hint.Text = string.Empty;
        await Play(_skipped ? 0.1 : 0.25, t =>
        {
            _frame.Modulate = new Color(1f, 1f, 1f, 1f - t);
            _fade.Color = new Color(0f, 0f, 0f, 1f - t);
            _title.Modulate = new Color(Straw, 1f - t);
        });
        Visible = false;
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _set?.QueueFree();
        _set = null;
    }

    /// <summary>Joue une courbe de 0 à 1, image par image.</summary>
    private async Task Play(double seconds, params Action<float>[] steps)
    {
        for (double t = 0; t < seconds; t += GetProcessDeltaTime())
        {
            foreach (Action<float> step in steps)
            {
                step((float)(t / seconds));
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        foreach (Action<float> step in steps)
        {
            step(1f);
        }
    }
}
