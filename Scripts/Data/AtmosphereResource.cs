using Godot;

namespace Isekai.Data;

/// <summary>Journée complète d'une région : ses ambiances, dans l'ordre des heures (§5).</summary>
[GlobalClass]
public partial class AtmosphereResource : Resource
{
    [Export]
    public Godot.Collections.Array<SkyMoodResource> Moods { get; set; } = new();

    /// <summary>Les ambiances de lieux ; la première sert partout où rien d'autre n'est dit.</summary>
    [Export]
    public Godot.Collections.Array<PlaceLookResource> Looks { get; set; } = new();

    /// <summary>Lumière d'ambiance minimale en combat : la nuit reste lisible sur les cases.</summary>
    [Export]
    public float CombatAmbientFloor { get; set; } = 1.5f;

    [Export]
    public Color LampColor { get; set; } = new(1f, 0.62f, 0.27f);

    [Export]
    public float LampEnergy { get; set; } = 3.4f;

    [Export]
    public float LampRange { get; set; } = 11f;
}
