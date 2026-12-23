using System.Collections.Generic;
using Godot;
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
        viewport.AddChild(new WorldEnvironment { Environment = environment });
        // Lumière chaude de face, contre-jour bleu : la silhouette se détache du fond sombre.
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35f, 35f, 0f), LightEnergy = 2.2f, LightColor = new Color(1f, 0.9f, 0.78f) });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20f, -150f, 0f), LightEnergy = 3f, LightColor = new Color(0.25f, 0.66f, 1f) });
        viewport.AddChild(new Camera3D { Position = new Vector3(0f, 1.25f, 5.2f), RotationDegrees = new Vector3(-3.5f, 0f, 0f), Fov = 26f });
        viewport.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.62f, BottomRadius = 0.7f, Height = 0.08f, RadialSegments = 6 },
            Position = new Vector3(0f, -0.04f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.09f, 0.18f), EmissionEnabled = true, Emission = new Color(0.06f, 0.20f, 0.42f), Roughness = 0.6f },
        });
        _view = UnitView.Create(_visual, "Preview");
        viewport.AddChild(_view);
        _view.SetLabel(string.Empty);
    }

    /// <summary>Habille le modèle comme le héros.</summary>
    public void Wear(IEnumerable<HeldItemResource> items) => _view.SetHeldItems(items);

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

        _sway += _held ? 0f : (float)delta;
        float angle = _turn + (0.7f * Mathf.Sin(_sway * 0.4f));
        _view.FaceTowards(_view.GlobalPosition + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)));
    }
}
