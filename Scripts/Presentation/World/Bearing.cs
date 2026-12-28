using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Le port du héros, par-dessus toutes ses animations : épaules basses et tête rentrée au rang F, dos droit au rang S.
/// </summary>
/// <remarks>Quelques degrés suffisent : la même marche, le même repos, et pourtant ce n'est plus la même personne.</remarks>
public partial class Bearing : SkeletonModifier3D
{
    private const float Slump = 11f;
    private const float Pride = 6f;

    // La tête se redresse en partie : on regarde devant soi, même voûté.
    private const float HeadBack = 0.55f;

    private int _chest = -1;
    private int _head = -1;

    /// <summary>De -1 (voûté) à 1 (fier) ; 0 : l'animation telle quelle.</summary>
    public float Poise { get; set; }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } skeleton || Mathf.IsZeroApprox(Poise))
        {
            return;
        }

        if (_chest < 0)
        {
            _chest = skeleton.FindBone("chest");
            _head = skeleton.FindBone("head");
        }

        // Les personnages regardent vers +Z : un angle positif autour de X penche en avant.
        float lean = Mathf.DegToRad(Poise < 0f ? -Poise * Slump : -Poise * Pride);
        Tilt(skeleton, _chest, lean);
        Tilt(skeleton, _head, -lean * HeadBack);
    }

    private static void Tilt(Skeleton3D skeleton, int bone, float angle)
    {
        if (bone >= 0)
        {
            Transform3D pose = skeleton.GetBoneGlobalPose(bone);
            skeleton.SetBoneGlobalPose(bone, pose with { Basis = new Basis(Vector3.Right, angle) * pose.Basis });
        }
    }
}
