using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.World;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le héros en pied dans une fenêtre, avec ce qu'il porte : changer d'arme se voit tout de suite.
/// On le fait tourner en glissant la souris ; sinon il se balance lentement.
/// </summary>
/// <remarks>Une petite scène 3D à part (sa lumière, sa caméra), dessinée seulement quand la fenêtre est ouverte.</remarks>
public partial class HeroPreview : SubViewportContainer
{
    private readonly UnitVisualResource _visual;
    private UnitView _view = null!;
    private Camera3D _camera = null!;
    private float _close;
    private float _turn = 0.35f;
    private float _sway;
    private bool _held;

    public HeroPreview(UnitVisualResource visual)
    {
        _visual = visual;
        Stretch = true;
    }

    public override void _Ready()
    {
        var viewport = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible };
        AddChild(viewport);
        var environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = Colors.Transparent,
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.45f, 0.55f, 0.8f),
            AmbientLightEnergy = 0.9f,
            TonemapMode = Environment.ToneMapper.Agx,
        };
        // Un ciel qu'on ne voit pas, mais que les lames et les armures reflètent : sans lui, le métal serait éteint.
        GraphicsProfile.Hemisphere(environment, new Color(0.62f, 0.78f, 1f), new Color(0.30f, 0.22f, 0.16f), 0.3f);
        environment.ReflectedLightSource = Environment.ReflectionSource.Sky;
        viewport.AddChild(new WorldEnvironment { Environment = environment });
        // Lumière chaude de face, contre-jour bleu : la silhouette se détache de la nuit.
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35f, 35f, 0f), LightEnergy = 2.2f, LightColor = new Color(1f, 0.9f, 0.78f) });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20f, -150f, 0f), LightEnergy = 3f, LightColor = new Color(0.25f, 0.66f, 1f) });
        viewport.AddChild(_camera = new Camera3D { Position = new Vector3(0f, 1.25f, 5.2f), RotationDegrees = new Vector3(-3.5f, 0f, 0f), Fov = 26f });
        viewport.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.62f, BottomRadius = 0.7f, Height = 0.08f, RadialSegments = 6 },
            Position = new Vector3(0f, -0.04f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.09f, 0.18f), EmissionEnabled = true, Emission = new Color(0.06f, 0.20f, 0.42f), Roughness = 0.6f },
        });
        _view = UnitView.Create(_visual, "Preview");
        viewport.AddChild(_view);
        _view.SetLabel(string.Empty);
        Restyle(_visual);
    }

    /// <summary>Vrai : la caméra s'approche du visage. Faux : le héros en pied.</summary>
    public bool FaceView { get; set; }

    /// <summary>Ampleur du lent balancement (radians).</summary>
    public float Sway { get; set; } = 0.7f;

    /// <summary>Angle de départ (radians ; 0 : de face).</summary>
    public float Turn
    {
        get => _turn;
        set => _turn = value;
    }

    /// <summary>Hauteur des yeux, pour cadrer le visage (m).</summary>
    public float EyeHeight { get; set; } = 1.66f;

    /// <summary>Change l'apparence sans recréer le modèle, tant que c'est la même silhouette.</summary>
    public void Restyle(UnitVisualResource visual)
    {
        if (_view.GetChild(0) is Node3D model)
        {
            model.Scale = Vector3.One * visual.Scale;
            ModelDresser.Apply(model, visual);
        }
    }

    /// <summary>Habille le modèle comme le héros.</summary>
    public void Wear(IEnumerable<HeldItemResource> items, IEnumerable<HeldItemResource>? stowed = null) => _view.SetHeldItems(items, stowed);

    public override void _GuiInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            _held = button.Pressed;
        }
        else if (_held && inputEvent is InputEventMouseMotion motion)
        {
            _turn += motion.Relative.X * 0.012f;
        }
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        _close = Mathf.Lerp(_close, FaceView ? 1f : 0f, 1f - Mathf.Exp(-6f * (float)delta));
        _camera.Position = new Vector3(0f, 1.25f, 5.2f).Lerp(new Vector3(0f, EyeHeight - 0.03f, 1.75f), _close);
        _camera.RotationDegrees = new Vector3(Mathf.Lerp(-3.5f, -1f, _close), 0f, 0f);
        _sway += _held ? 0f : (float)delta;
        float angle = _turn + (Mathf.Lerp(Sway, Sway * 0.5f, _close) * Mathf.Sin(_sway * 0.4f));
        _view.FaceTowards(_view.GlobalPosition + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)));
    }
}
