using Godot;
using Isekai.Simulation.World;
using Vec3 = System.Numerics.Vector3;

namespace Isekai.Data;

/// <summary>
/// Parcours d'un grand repère, écrit par Tools/blender/parcours.py en même temps que son modèle : ne pas le retoucher à la main,
/// les prises ne seraient plus sous les pieds.
/// </summary>
[GlobalClass]
public partial class ClimbResource : Resource
{
    /// <summary>Le dessus de chaque prise, et son rayon (W). La dernière est le sommet.</summary>
    [Export]
    public Vector4[] Ledges { get; set; } = System.Array.Empty<Vector4>();

    /// <summary>Les prises où l'on reprend après une chute.</summary>
    [Export]
    public int[] Rests { get; set; } = System.Array.Empty<int>();

    /// <summary>La paroi, en cylindres empilés (centre et rayon), avec leur demi-hauteur.</summary>
    [Export]
    public Vector4[] Drums { get; set; } = System.Array.Empty<Vector4>();

    [Export]
    public float[] DrumHeights { get; set; } = System.Array.Empty<float>();

    /// <summary>Où attend le coffre, au sommet.</summary>
    [Export]
    public Vector3 Chest { get; set; }

    [Export]
    public Godot.Collections.Array<ItemResource> RewardItems { get; set; } = new();

    [Export]
    public int[] RewardCounts { get; set; } = System.Array.Empty<int>();

    /// <summary>Pièces du coffre, en cuivre.</summary>
    [Export]
    public int RewardCopper { get; set; }

    /// <summary>Le parcours, là où le repère est posé (il tourne, mais ne penche pas).</summary>
    public ClimbCourse At(Transform3D place)
    {
        var ledges = new Ledge[Ledges.Length];
        for (int i = 0; i < ledges.Length; i++)
        {
            ledges[i] = new Ledge(Point(place, Ledges[i]), Ledges[i].W, System.Array.IndexOf(Rests, i) >= 0);
        }

        var drums = new Drum[Drums.Length];
        for (int i = 0; i < drums.Length; i++)
        {
            drums[i] = new Drum(Point(place, Drums[i]), Drums[i].W, DrumHeights[i]);
        }

        return new ClimbCourse(ledges, drums);
    }

    private static Vec3 Point(Transform3D place, Vector4 at)
    {
        Vector3 world = place * new Vector3(at.X, at.Y, at.Z);
        return new Vec3(world.X, world.Y, world.Z);
    }
}
