using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Le feu de camp du lieu sûr : une tente (KayKit) et un petit feu construit en code
/// (bûches, flammes lumineuses, lumière qui vacille), faute de modèle de feu dans les packs.
/// </summary>
public partial class CampfireView : Node3D
{
    private const string TentModel = "res://Assets/Models/KayKit_MedievalHexagon/decoration/props/tent.gltf";
    private const string SackModel = "res://Assets/Models/KayKit_MedievalHexagon/decoration/props/sack.gltf";
    private const string CrateModel = "res://Assets/Models/KayKit_MedievalHexagon/decoration/props/crate_A_small.gltf";

    private static readonly Color FireColor = new(1f, 0.55f, 0.18f);

    private OmniLight3D _light = null!;
    private Node3D _flames = null!;
    private double _time;

    /// <summary>Crée le camp ; le feu est au centre, la tente derrière.</summary>
    public static CampfireView Create()
    {
        // Les décors KayKit sont petits à l'échelle des tuiles : on agrandit tout le camp (comme les rochers).
        var camp = new CampfireView { Name = "Campfire", Scale = Vector3.One * 1.6f };
        camp.Build();
        return camp;
    }

    public override void _Process(double delta)
    {
        // Vacillement : deux sinusoïdes de fréquences différentes, pour éviter un rythme régulier.
        _time += delta;
        float flicker = 0.85f + 0.1f * Mathf.Sin((float)_time * 11f) + 0.05f * Mathf.Sin((float)_time * 23f + 1.3f);
        _light.LightEnergy = 2.6f * flicker;
        _flames.Scale = new Vector3(1f, flicker, 1f);
        _flames.RotateY((float)delta * 0.8f);
    }

    private void Build()
    {
        AddProp(TentModel, new Vector3(-0.15f, 0f, -0.55f), 0.9f, 20f);
        AddProp(SackModel, new Vector3(0.6f, 0f, -0.2f), 1f, -30f);
        AddProp(CrateModel, new Vector3(-0.65f, 0f, 0.35f), 1f, 15f);

        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.22f, 0.12f), Roughness = 0.9f };
        for (int i = 0; i < 3; i++)
        {
            var log = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 0.5f, RadialSegments = 8 },
                MaterialOverride = wood,
                Position = new Vector3(0f, 0.06f, 0.25f),
                RotationDegrees = new Vector3(90f, 60f * i, 0f),
            };
            AddChild(log);
        }

        var flame = new StandardMaterial3D
        {
            AlbedoColor = FireColor,
            EmissionEnabled = true,
            Emission = FireColor,
            EmissionEnergyMultiplier = 3f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _flames = new Node3D { Position = new Vector3(0f, 0.08f, 0.25f) };
        AddChild(_flames);
        for (int i = 0; i < 3; i++)
        {
            float size = 0.16f - 0.04f * i;
            _flames.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = size, Height = size * 3.2f, RadialSegments = 6 },
                MaterialOverride = flame,
                Position = new Vector3(0.05f * (i - 1), size * 1.6f, 0.04f * (i % 2)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        _light = new OmniLight3D { LightColor = FireColor, OmniRange = 6f, Position = new Vector3(0f, 0.6f, 0.25f), ShadowEnabled = false };
        AddChild(_light);
    }

    private void AddProp(string path, Vector3 position, float scale, float yawDegrees)
    {
        if (GD.Load<PackedScene>(path)?.Instantiate<Node3D>() is not { } prop)
        {
            return;
        }

        prop.Position = position;
        prop.Scale = Vector3.One * scale;
        prop.RotationDegrees = new Vector3(0f, yawDegrees, 0f);
        AddChild(prop);
    }
}
