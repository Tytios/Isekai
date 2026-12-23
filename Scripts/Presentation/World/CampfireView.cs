using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Le feu de camp du lieu sûr : une tente et des caisses autour d'un foyer
/// (modèles de <c>Tools/blender/generer_decor.py</c>), avec une lumière qui vacille.
/// </summary>
public partial class CampfireView : Node3D
{
    private const string TentModel = "res://Assets/Models/Generated/props/tent.glb";
    private const string SackModel = "res://Assets/Models/Generated/props/sack.glb";
    private const string CrateModel = "res://Assets/Models/Generated/props/crate.glb";
    private const string FireModel = "res://Assets/Models/Generated/props/campfire.glb";

    private static readonly Color FireColor = new(1f, 0.55f, 0.18f);
    private static readonly Vector3 FireSpot = new(0f, 0f, 0.25f);

    private OmniLight3D _light = null!;
    private double _time;

    /// <summary>Crée le camp ; le feu est au centre, la tente derrière.</summary>
    public static CampfireView Create()
    {
        // Les accessoires sont petits à l'échelle des tuiles : on agrandit tout le camp (comme les rochers).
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
    }

    private void Build()
    {
        AddProp(TentModel, new Vector3(-0.2f, 0f, -0.8f), 1.35f, 20f);
        AddProp(SackModel, new Vector3(0.7f, 0f, -0.2f), 1.5f, -30f);
        AddProp(CrateModel, new Vector3(-0.65f, 0f, 0.35f), 1f, 15f);
        AddProp(FireModel, FireSpot, 1f, 0f);

        _light = new OmniLight3D { LightColor = FireColor, OmniRange = 6f, Position = FireSpot + new Vector3(0f, 0.6f, 0f), ShadowEnabled = false };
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
