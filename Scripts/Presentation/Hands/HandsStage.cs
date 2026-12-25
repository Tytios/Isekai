using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Controls;

namespace Isekai.Presentation.Hands;

/// <summary>
/// Les gestes importants, vus par les yeux du héros : marteler une pièce, panser une plaie.
/// Une petite scène à part (sa caméra, ses lumières) qui couvre l'écran le temps du geste.
/// </summary>
/// <remarks>
/// Rien ne se décide ici : le résultat est acquis, on le montre. ÉCHAP passe toujours le geste, pour
/// qu'une centième lame ne soit jamais une corvée. Repère : X à droite, Y en haut, la table de
/// l'enclume à 0, le héros du côté +Z.
/// </remarks>
public partial class HandsStage : CanvasLayer
{
    /// <summary>Coups de marteau pour finir une pièce.</summary>
    public const int Blows = 4;

    private static readonly Color Straw = new(1f, 0.82f, 0.35f);
    private static readonly Vector3 RightShoulder = new(0.27f, 0.36f, 0.62f);
    private static readonly Vector3 LeftShoulder = new(-0.30f, 0.34f, 0.60f);

    // Le marteau est incliné dans le poing : à l'impact, le manche est à plat et la tête tombe droit.
    private const float HammerLean = -45f;
    private static readonly Vector3 HammerFace = ArmView.GripPoint + (new Basis(Vector3.Back, Mathf.DegToRad(HammerLean)) * new Vector3(-0.262f, 0.060f, 0f));

    private readonly GesturesResource _data;
    private readonly List<ShaderMaterial> _piece = new();
    private ColorRect _fade = null!;
    private SubViewportContainer _frame = null!;
    private SubViewport _view = null!;
    private Node3D? _set;
    private Camera3D _camera = null!;
    private OmniLight3D _fire = null!;
    private Label _hint = null!;
    private Label _title = null!;
    private TaskCompletionSource<bool>? _click;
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
        var air = new Godot.Environment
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
        _view.AddChild(new WorldEnvironment { Environment = air });
        _camera = new Camera3D { Fov = 52f, Near = 0.02f };
        _view.AddChild(_camera);
        var key = new SpotLight3D { LightColor = new Color(1f, 0.90f, 0.78f), LightEnergy = 2.1f, SpotRange = 4f, SpotAngle = 38f, ShadowEnabled = true, ShadowBias = 0.01f };
        _view.AddChild(key);
        key.LookAtFromPosition(new Vector3(-0.55f, 1.35f, 0.55f), Vector3.Zero);
        _view.AddChild(new OmniLight3D { LightColor = new Color(0.92f, 0.90f, 1f), LightEnergy = 0.45f, LightSpecular = 0f, OmniRange = 2f, Position = new Vector3(-0.15f, 0.55f, 0.75f) });
        _fire = new OmniLight3D { LightColor = new Color(1f, 0.46f, 0.16f), OmniRange = 3f, Position = new Vector3(-0.35f, 0.15f, -1.0f) };
        _view.AddChild(_fire);

        _title = new Label { ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _title.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide, margin: 46);
        AddChild(_title);
        _hint = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide, margin: 34);
        AddChild(_hint);
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _time += delta;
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
            _click?.TrySetResult(true);
        }
        else if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            || (inputEvent is InputEventKey { Pressed: true, Echo: false } && (inputEvent.IsActionPressed(InputActions.Interact) || inputEvent.IsActionPressed(InputActions.React))))
        {
            _click?.TrySetResult(true);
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
    /// <param name="auto">Sans attendre les clics (vérifications, captures).</param>
    public async Task Hammer(RecipeResource recipe, string title, HandWear wear, bool auto = false)
    {
        if (IsOpen || recipe.Piece is null)
        {
            return;
        }

        bool hot = recipe.NeedsMaster;
        Node3D set = Open(title, hot ? 2.6f : 0f);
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
        left.Pose(HandPose.Poing, 0);
        ArmView right = Arm(false, wear);
        right.Pose(HandPose.Poing, 0);
        right.Hold(_data.Hammer.Instantiate<Node3D>(), ArmView.GripPoint, new Vector3(0f, 0f, HammerLean));

        void Hold(float jolt) => left.Reach(held.Position + gripAt + new Vector3(0f, jolt, 0f), ArmView.GripPoint, new Vector3(0.10f, -0.18f, -1f), new Vector3(-0.25f, 1f, 0f), LeftShoulder);
        void Swing(float raise, float x)
        {
            // raise : 0 à l'impact, 1 bras levé. Le poing monte et la tête du marteau bascule en arrière.
            float turn = Mathf.DegToRad(45f + (62f * raise));
            var fingers = new Vector3(0f, -Mathf.Cos(turn), -Mathf.Sin(turn));
            right.Reach(new Vector3(x + (0.05f * raise), 0.016f + (0.24f * raise), 0.13f * raise), HammerFace, fingers, new Vector3(1f, 0.15f, 0f), RightShoulder);
        }

        Hold(0f);
        Swing(0.42f, 0f);
        _hint.Text = $"{(InputActions.OnPad ? Game.Instance.Pad.NameOf(PadContext.Menu, PadOrder.Confirm) : "CLIC")} : FRAPPER   ·   {InputActions.KeyOf(InputActions.Cancel)} : PASSER";
        await FadeIn();
        for (int blow = 0; blow < Blows && !_skipped; blow++)
        {
            float x = 0.03f + (0.035f * ((blow % 3) - 1));
            if (!auto)
            {
                await Click();
            }

            if (_skipped)
            {
                break;
            }

            // Le bras monte sans hâte, tombe vite, rebondit.
            await Play(0.20, t => Swing(Mathf.Lerp(0.42f, 1f, Mathf.Ease(t, 0.4f)), x));
            await Play(0.085, t => Swing(1f - (t * t), x));
            Strike(set, new Vector3(x, 0.014f, 0f), hot);
            float done = (blow + 1f) / Blows;
            float before = blow / (float)Blows;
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
            _hint.Text = string.Empty;
            await Play(0.75, t =>
            {
                float lift = Mathf.SmoothStep(0f, 1f, t);
                held.Position = new Vector3(recipe.PieceOffset, 0.001f + (0.10f * lift), 0.05f * lift);
                held.Rotation = new Vector3(0.55f * lift, 0f, 0.10f * lift);
                left.Reach(held.Transform * gripAt, ArmView.GripPoint, new Vector3(0.10f, -0.18f - (0.3f * lift), -1f), new Vector3(-0.25f, 1f, 0.2f * lift), LeftShoulder);
                Swing(0.42f - (0.25f * lift), 0.16f * lift);
            });
        }

        await Close();
    }

    private void Strike(Node3D set, Vector3 at, bool hot)
    {
        _kick = 1f;
        Game.Instance.Audio.Play(Sfx.Mine);
        Game.Instance.Audio.Play(hot ? Sfx.Block : Sfx.BodyStone);
        var sparks = new CpuParticles3D
        {
            Position = at,
            OneShot = true,
            Explosiveness = 1f,
            Amount = hot ? 46 : 12,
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
                Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(3.2f, 1.5f, 0.45f) },
            },
        };
        set.AddChild(sparks);
        sparks.Emitting = true;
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

    private Node3D Open(string title, float fire)
    {
        _skipped = false;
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

    private async Task Click()
    {
        _click = new TaskCompletionSource<bool>();
        await _click.Task;
        _click = null;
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
