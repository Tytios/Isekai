using System;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Controls;

namespace Isekai.Presentation.Hands;

/// <summary>
/// La carte du monde, tenue à deux mains devant soi. La vue passe dans les yeux du héros, la carte monte ;
/// on la fait glisser, on l'approche, et on la range avec la même touche.
/// </summary>
/// <remarks>
/// Deux vues superposées : une caméra du monde à hauteur d'yeux (on voit encore où l'on est, derrière la
/// feuille), et une petite scène transparente avec les bras et le parchemin, toujours nets et bien éclairés.
/// </remarks>
public partial class MapInHands : CanvasLayer
{
    private const float Width = 0.84f;
    private const float Height = Width * 2f / 3f;
    private const float Rise = 0.42f;

    /// <summary>Où les mains tiennent la feuille : à cette distance du bord, un peu sous le milieu.</summary>
    private const float GripInset = 0.062f;
    private const float GripHeight = 0.35f;

    private static readonly Vector3 Center = new(0f, 0.005f, -0.73f);

    private readonly HandsResource _hands;
    private readonly MapSheet _sheet;
    private SubViewport _view = null!;
    private SubViewport _paper = null!;
    private Node3D _held = null!;
    private ArmView? _left;
    private ArmView? _right;
    private Camera3D _eyes = null!;
    private Camera3D? _world;
    private Transform3D _from;
    private Transform3D _to;
    private float _fromFov;
    private float _shown;
    private bool _wanted;
    private bool _dragging;
    private double _time;
    private Vector3 _sway;

    /// <param name="hands">Les mains du héros.</param>
    /// <param name="font">Son écriture.</param>
    /// <param name="fog">Brume des terres inconnues.</param>
    public MapInHands(HandsResource hands, Font font, Shader fog)
    {
        _hands = hands;
        _sheet = new MapSheet(font, fog);
    }

    /// <summary>La carte est rangée, la vue revient au héros.</summary>
    public event Action? Closed;

    public bool IsOpen => Visible;

    /// <summary>La feuille.</summary>
    public MapSheet Sheet => _sheet;

    public override void _Ready()
    {
        Layer = 4;
        Visible = false;
        _eyes = new Camera3D { Near = 0.05f };
        AddChild(_eyes);

        _paper = new SubViewport { Size = (Vector2I)MapSheet.Sheet, TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        AddChild(_paper);
        _paper.AddChild(_sheet);

        var frame = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(frame);
        _view = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, HandleInputLocally = false };
        frame.AddChild(_view);
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Colors.Black,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.78f, 0.80f, 0.90f),
                AmbientLightEnergy = 0.55f,
            },
        });
        _view.AddChild(new Camera3D { Fov = 52f, Near = 0.02f, Current = true });
        var light = new DirectionalLight3D { LightColor = new Color(1f, 0.94f, 0.84f), LightEnergy = 0.75f, ShadowEnabled = true };
        _view.AddChild(light);
        light.LookAtFromPosition(new Vector3(-0.5f, 1.2f, 0.7f), new Vector3(0f, 0f, -0.6f));
        _held = new Node3D();
        _view.AddChild(_held);
        _held.AddChild(new MeshInstance3D
        {
            Mesh = Curved(),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = _paper.GetTexture(),
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                AlphaScissorThreshold = 0.5f,
                Roughness = 0.95f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            },
        });

        var hint = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, Name = "Hint" };
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide, margin: 16);
        AddChild(hint);
    }

    /// <summary>Le héros déplie sa carte.</summary>
    /// <param name="facts">Ce qu'il y a dessus.</param>
    /// <param name="world">Caméra du monde, qui reprendra la vue ensuite.</param>
    /// <param name="eyes">Hauteur d'yeux du héros.</param>
    /// <param name="ahead">Direction de son regard.</param>
    /// <param name="wear">État de ses mains.</param>
    public void Open(MapFacts facts, Camera3D world, Vector3 eyes, Vector3 ahead, HandWear wear)
    {
        if (IsOpen)
        {
            return;
        }

        _left ??= Arm(true);
        _right ??= Arm(false);
        _left.Wear(wear);
        _right.Wear(wear);
        _sheet.Show(facts);
        GetNode<Label>("Hint").Text = InputActions.OnPad
            ? $"{InputActions.MoveKeys} : DÉPLACER   ·   {Game.Instance.Pad.NameOf(PadContext.Menu, PadOrder.PagePrevious)} ET {Game.Instance.Pad.NameOf(PadContext.Menu, PadOrder.PageNext)} : RECULER, APPROCHER   ·   {InputActions.KeyOf(InputActions.Cancel)} : RANGER LA CARTE"
            : $"GLISSER OU {InputActions.MoveKeys} : DÉPLACER   ·   MOLETTE : APPROCHER   ·   {InputActions.KeyOf(InputActions.WorldMap)} OU ÉCHAP : RANGER LA CARTE";
        _world = world;
        _from = world.GlobalTransform;
        _fromFov = world.Fov;
        _to = new Transform3D(Basis.LookingAt((ahead with { Y = 0f }).Normalized() + new Vector3(0f, -0.22f, 0f)), eyes);
        _eyes.Environment = world.Environment;
        _eyes.Attributes = world.Attributes;
        _eyes.CullMask = world.CullMask;
        _eyes.Far = world.Far;
        _shown = 0f;
        _wanted = true;
        Visible = true;
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        _paper.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        Settle();
        _eyes.MakeCurrent();
        Game.Instance.Audio.Play(Sfx.Page, 3f);
    }

    /// <summary>Range la carte.</summary>
    public void Close()
    {
        if (_wanted)
        {
            _wanted = false;
            _dragging = false;
            Game.Instance.Audio.Play(Sfx.Stow, 2f);
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        float dt = (float)delta;
        _time += delta;
        _shown = Mathf.MoveToward(_shown, _wanted ? 1f : 0f, dt * (_wanted ? 1.7f : 2.8f));
        if (_wanted)
        {
            Vector2 push = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack)
                + Input.GetVector(InputActions.CameraLeft, InputActions.CameraRight, InputActions.CameraForward, InputActions.CameraBack)
                + Game.Instance.Pad.Slide;
            if (push != Vector2.Zero)
            {
                _sheet.Pan(-push * 620f * dt);
            }
        }

        Settle();
        if (_shown <= 0f && !_wanted)
        {
            Visible = false;
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            _paper.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            _world?.MakeCurrent();
            Closed?.Invoke();
        }
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!Visible)
        {
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Cancel) || inputEvent.IsActionPressed(InputActions.WorldMap))
        {
            Close();
        }
        else if (inputEvent is InputEventKey { Pressed: true, PhysicalKeycode: Key.Pageup or Key.Pagedown } page)
        {
            _sheet.Zoom(page.PhysicalKeycode == Key.Pagedown ? 1.35f : 1f / 1.35f);
        }
        else if (inputEvent is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left)
            {
                _dragging = button.Pressed;
            }
            else if (button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                _sheet.Zoom(button.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1f / 1.18f);
            }
        }
        else if (inputEvent is InputEventMouseMotion motion && _dragging)
        {
            // Le terrain suit le curseur : la feuille est large d'environ 1,16 fois la hauteur de l'écran.
            _sheet.Pan(motion.Relative * (MapSheet.Sheet.X / (GetViewport().GetVisibleRect().Size.Y * 1.16f)));
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Place la vue, la feuille et les bras selon l'avancée du geste.</summary>
    private void Settle()
    {
        // D'abord la vue passe dans les yeux du héros, puis la carte monte.
        float look = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, _shown / 0.65f));
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((_shown - 0.35f) / 0.65f, 0f, 1f));
        _eyes.GlobalTransform = _from.InterpolateWith(_to, look);
        _eyes.Fov = Mathf.Lerp(_fromFov, 62f, look);

        _sway = new Vector3(Mathf.Sin((float)_time * 0.8f) * 0.0025f, Mathf.Sin((float)_time * 1.25f) * 0.0035f, 0f);
        _held.Position = Center + _sway + new Vector3(0f, -Rise * (1f - lift), 0.05f * (1f - lift));
        _held.Rotation = new Vector3(Mathf.DegToRad(-13f - (34f * (1f - lift))), 0f, Mathf.Sin((float)_time * 0.6f) * 0.004f);
        foreach (ArmView? arm in new[] { _left, _right })
        {
            if (arm is null)
            {
                continue;
            }

            // Doigts à plat derrière la feuille, pouce devant : la main suit la pente du papier là où elle le tient.
            float side = arm.IsLeft ? -1f : 1f;
            const float step = 0.05f;
            float u = side * (1f - (GripInset / (Width * 0.5f)));
            Vector3 at = SheetAt(u, GripHeight);
            Vector3 inward = (SheetAt(u - (side * step), GripHeight) - at).Normalized();
            Vector3 up = (SheetAt(u, GripHeight - step) - at).Normalized();
            Vector3 front = (up.Cross(inward) * side).Normalized();
            Basis turn = _held.Basis;
            arm.Reach(_held.Transform * at, ArmView.SheetPoint, turn * ((inward * 0.93f) + (up * 0.37f)), turn * -front, new Vector3(side * 0.34f, -0.42f - (0.2f * (1f - lift)), 0.10f));
        }
    }

    private ArmView Arm(bool left)
    {
        ArmView arm = ArmView.Create(_hands, left, 0.92f);
        arm.Pole = new Vector3(left ? -0.9f : 0.9f, -1f, 0.1f);
        arm.Pose(HandPose.Feuille, 0);
        _view.AddChild(arm);
        return arm;
    }

    /// <summary>Le parchemin se creuse un peu au milieu, comme toute feuille tenue par les côtés.</summary>
    /// <param name="u">−1 au bord gauche, 1 au bord droit.</param>
    private static float CurveAt(float u) => 0.045f * u * u;

    /// <summary>Un point de la feuille.</summary>
    /// <param name="u">−1 au bord gauche, 1 au bord droit.</param>
    /// <param name="v">−1 en haut, 1 en bas.</param>
    private static Vector3 SheetAt(float u, float v) => new(u * Width * 0.5f, -v * Height * 0.5f, CurveAt(u) - (0.012f * v * v));

    private static ArrayMesh Curved()
    {
        const int columns = 28;
        const int rows = 10;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int y = 0; y <= rows; y++)
        {
            for (int x = 0; x <= columns; x++)
            {
                float u = (x / (float)columns * 2f) - 1f;
                float v = (y / (float)rows * 2f) - 1f;
                // Plis de la carte, à peine marqués, et bas de feuille qui retombe.
                float fold = Mathf.Abs(Mathf.PosMod((u * 1.5f) + 0.5f, 1f) - 0.5f) * 0.008f;
                tool.SetUV(new Vector2((u + 1f) * 0.5f, (v + 1f) * 0.5f));
                tool.AddVertex(new Vector3(u * Width * 0.5f, -v * Height * 0.5f, CurveAt(u) + fold - (0.012f * v * v)));
            }
        }

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int a = (y * (columns + 1)) + x;
                foreach (int i in new[] { a, a + 1, a + columns + 1, a + 1, a + columns + 2, a + columns + 1 })
                {
                    tool.AddIndex(i);
                }
            }
        }

        tool.GenerateNormals();
        return tool.Commit();
    }
}
