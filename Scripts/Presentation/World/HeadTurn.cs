using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Tourne la tête (et un peu les épaules) vers quelqu'un, par-dessus l'animation en cours : on peut
/// hocher la tête ou rire tout en regardant son voisin.
/// </summary>
/// <remarks>
/// Les animations sont faites « droit devant ». Sans cela, il faudrait chaque geste en trois
/// exemplaires : vers la gauche, vers le milieu, vers la droite.
/// </remarks>
public partial class HeadTurn : SkeletonModifier3D
{
    /// <summary>Au-delà, le cou se tordrait : on regarde du coin de l'œil.</summary>
    private const float MaxYaw = 1.25f;
    private const float HeadShare = 0.80f;
    private const float ChestShare = 0.12f;

    private int _head = -1;
    private int _chest = -1;
    private float _yaw;

    /// <summary>Qui l'on regarde ; <c>null</c> : droit devant soi.</summary>
    public Node3D? Target { get; set; }

    /// <summary>Angle actuel, en radians (positif vers la gauche).</summary>
    public float Yaw => _yaw;

    public override void _Process(double delta)
    {
        float wanted = 0f;
        if (Target is not null && IsInstanceValid(Target) && Target.IsInsideTree() && GetSkeleton() is { } skeleton)
        {
            // Les personnages regardent vers +Z.
            Vector3 at = skeleton.GlobalTransform.AffineInverse() * Target.GlobalPosition;
            wanted = Mathf.Clamp(Mathf.Atan2(at.X, at.Z), -MaxYaw, MaxYaw);
        }

        _yaw = Mathf.Lerp(_yaw, wanted, 1f - Mathf.Exp(-5f * (float)delta));
        Active = Mathf.Abs(_yaw) > 0.01f;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } skeleton)
        {
            return;
        }

        if (_head < 0)
        {
            _head = skeleton.FindBone("head");
            _chest = skeleton.FindBone("chest");
        }

        // Les épaules d'abord : la tête, qui en dépend, se règle ensuite.
        Turn(skeleton, _chest, _yaw * ChestShare);
        Turn(skeleton, _head, _yaw * HeadShare);
    }

    private static void Turn(Skeleton3D skeleton, int bone, float angle)
    {
        if (bone >= 0)
        {
            Transform3D pose = skeleton.GetBoneGlobalPose(bone);
            skeleton.SetBoneGlobalPose(bone, pose with { Basis = new Basis(Vector3.Up, angle) * pose.Basis });
        }
    }
}
