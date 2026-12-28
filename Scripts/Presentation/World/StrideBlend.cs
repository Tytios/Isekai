using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.World;

/// <summary>
/// Mélange les allures en continu, os par os, par-dessus l'animation en cours. Le lecteur ne joue que la marche, qui
/// donne l'instant de la foulée ; ce qui s'en écarte (pas vif, course, sprint, pas raccourcis) s'ajoute ici.
/// </summary>
/// <remarks>
/// Un AnimationTree aurait remplacé le lecteur, dont dépendent tous les gestes, les cavaliers et les chutes. Ici, un
/// simple marcheur ne coûte rien : le mélange dort tant que la marche suffit.
/// </remarks>
public partial class StrideBlend : SkeletonModifier3D
{
    private const float FadeSeconds = 0.22f;
    private const float Nothing = 0.004f;

    private static readonly Dictionary<(ulong Clip, ulong Skeleton), Baked> Known = new();

    private AnimationPlayer _player = null!;
    private string _carrier = string.Empty;
    private Baked? _lower;
    private Baked? _upper;
    private Baked? _rest;
    private float _share;
    private float _still;
    private float _presence;
    private float _cadence = 1f;
    private bool _striding;
    private int _watched = -1;

    /// <summary>Instant de la foulée, de 0 à 1.</summary>
    public float Phase { get; private set; }

    /// <summary>Force du mélange : 0 au repos ou pendant un geste.</summary>
    public float Presence => _presence;

    /// <summary>Hauteur de l'os surveillé une fois le mélange fait (dos d'une monture) ; <c>null</c> : rien n'est mélangé.</summary>
    public float? WatchedHeight { get; private set; }

    public static StrideBlend? AddTo(Node3D model, AnimationPlayer player)
    {
        if (model.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault() is not { } skeleton)
        {
            return null;
        }

        var blend = new StrideBlend { Name = "StrideBlend", Active = false, _player = player, _watched = skeleton.FindBone("Torso") };
        skeleton.AddChild(blend);
        // Avant le regard, qui tourne la tête par-dessus tout le reste.
        skeleton.MoveChild(blend, 0);
        return blend;
    }

    /// <summary>En marche : dosage voulu cette image, et animation que joue le lecteur.</summary>
    public void Stride(StrideMix mix, string carrier, string rest, float cadence, float dt, bool seen)
    {
        // Debout ou accroupi : on quitte d'abord les anciennes allures, sinon la posture sauterait.
        bool changed = _carrier != carrier && _presence > Nothing && _lower is not null;
        Fade(changed ? 0f : 1f, dt);
        _cadence = cadence;
        _striding = true;
        if (_player.CurrentAnimationLength > 0)
        {
            Phase = (float)(_player.CurrentAnimationPosition / _player.CurrentAnimationLength);
        }

        if (!changed)
        {
            _carrier = carrier;
            _lower = mix.Lower == carrier ? null : Bake(mix.Lower);
            _upper = mix.Upper == mix.Lower || mix.Share < Nothing ? null : Bake(mix.Upper);
            _rest = mix.Still < Nothing ? null : Bake(rest);
            _share = mix.Share;
            _still = mix.Still;
        }

        Active = seen && (_lower is not null || _upper is not null || _rest is not null);
    }

    /// <summary>Arrêt ou geste : le dernier dosage s'efface pendant que le lecteur passe à la suite.</summary>
    public void Release(float dt, bool seen)
    {
        if (_presence <= 0f)
        {
            return;
        }

        _striding = false;
        Fade(0f, dt);
        Phase = Mathf.PosMod(Phase + (_cadence * _presence * dt), 1f);
        Active = seen && _presence > 0f && (_lower is not null || _upper is not null || _rest is not null);
    }

    /// <summary>Mort ou couché : plus rien, tout de suite.</summary>
    public void Drop()
    {
        _presence = 0f;
        Active = false;
        WatchedHeight = null;
    }

    private void Fade(float towards, float dt)
    {
        _presence = Mathf.MoveToward(_presence, towards, dt / FadeSeconds);
        WatchedHeight = Active ? WatchedHeight : null;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } skeleton)
        {
            return;
        }

        if (_striding && _player.CurrentAnimationLength > 0)
        {
            Phase = (float)(_player.CurrentAnimationPosition / _player.CurrentAnimationLength);
        }

        float eased = _presence * _presence * (3f - (2f * _presence));
        // Dans cet ordre : celle du dessous, vers celle du dessus, puis vers le repos.
        Lay(skeleton, _lower, Phase, eased, _upper, _share * eased, _rest, _still * eased);
        if (_watched >= 0)
        {
            WatchedHeight = skeleton.GetBoneGlobalPose(_watched).Origin.Y;
        }
    }

    private static void Lay(Skeleton3D skeleton, Baked? lower, float phase, float lowerShare, Baked? upper, float upperShare, Baked? rest, float restShare)
    {
        int bones = skeleton.GetBoneCount();
        for (int bone = 0; bone < bones; bone++)
        {
            bool turns = (lower?.Turns[bone] ?? upper?.Turns[bone] ?? rest?.Turns[bone]) is not null;
            bool moves = (lower?.Places[bone] ?? upper?.Places[bone] ?? rest?.Places[bone]) is not null;
            if (turns)
            {
                Quaternion turn = skeleton.GetBonePoseRotation(bone);
                turn = Towards(turn, lower?.Turns[bone], phase, lowerShare);
                turn = Towards(turn, upper?.Turns[bone], phase, upperShare);
                skeleton.SetBonePoseRotation(bone, Towards(turn, rest?.Turns[bone], 0f, restShare));
            }

            if (moves)
            {
                Vector3 place = skeleton.GetBonePosePosition(bone);
                place = Towards(place, lower?.Places[bone], phase, lowerShare);
                place = Towards(place, upper?.Places[bone], phase, upperShare);
                skeleton.SetBonePosePosition(bone, Towards(place, rest?.Places[bone], 0f, restShare));
            }
        }
    }

    private static Quaternion Towards(Quaternion from, Quaternion[]? keys, float phase, float share)
    {
        if (keys is null || share <= 0f)
        {
            return from;
        }

        float at = phase * (keys.Length - 1);
        int key = Mathf.Min((int)at, keys.Length - 2);
        return from.Slerp(keys[key].Slerp(keys[key + 1], at - key), share).Normalized();
    }

    private static Vector3 Towards(Vector3 from, Vector3[]? keys, float phase, float share)
    {
        if (keys is null || share <= 0f)
        {
            return from;
        }

        float at = phase * (keys.Length - 1);
        int key = Mathf.Min((int)at, keys.Length - 2);
        return from.Lerp(keys[key].Lerp(keys[key + 1], at - key), share);
    }

    /// <summary>Une animation relevée d'avance, os par os : la relire dans le moteur à chaque image coûterait des dizaines d'appels.</summary>
    private sealed record Baked(Quaternion[]?[] Turns, Vector3[]?[] Places);

    private readonly Dictionary<string, Baked?> _mine = new();

    private Baked? Bake(string name)
    {
        if (_mine.TryGetValue(name, out Baked? baked))
        {
            return baked;
        }

        if (GetSkeleton() is not { } skeleton || !_player.HasAnimation(name))
        {
            return _mine[name] = null;
        }

        // Partagé entre tous ceux qui ont ce geste et les mêmes os, dans le même ordre.
        Animation clip = _player.GetAnimation(name);
        (ulong, ulong) key = (clip.GetInstanceId(), string.Join('|', Enumerable.Range(0, skeleton.GetBoneCount()).Select(skeleton.GetBoneName)).Hash());
        if (!Known.TryGetValue(key, out baked))
        {
            Known[key] = baked = Bake(clip, skeleton);
        }

        return _mine[name] = baked;
    }

    private static Baked Bake(Animation clip, Skeleton3D skeleton)
    {
        int samples = Mathf.Clamp(Mathf.CeilToInt(clip.Length * 30f), 8, 60);
        var turns = new Quaternion[]?[skeleton.GetBoneCount()];
        var places = new Vector3[]?[skeleton.GetBoneCount()];
        for (int track = 0; track < clip.GetTrackCount(); track++)
        {
            int bone = skeleton.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames());
            if (bone < 0)
            {
                continue;
            }

            double Time(int sample) => sample / (double)samples * clip.Length;
            switch (clip.TrackGetType(track))
            {
                case Animation.TrackType.Rotation3D:
                    turns[bone] = Enumerable.Range(0, samples + 1).Select(i => clip.RotationTrackInterpolate(track, Time(i)).Normalized()).ToArray();
                    break;
                case Animation.TrackType.Position3D:
                    places[bone] = Enumerable.Range(0, samples + 1).Select(i => clip.PositionTrackInterpolate(track, Time(i))).ToArray();
                    break;
            }
        }

        return new Baked(turns, places);
    }
}
