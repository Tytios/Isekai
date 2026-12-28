using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Le pas vif, entre la marche et la course : fabriqué une fois à partir des deux, au même moment de la foulée. Sans lui,
/// l'allure ordinaire du héros (4 m/s) tombait dans la course, buste jeté en avant, alors qu'il ne fait que marcher.
/// </summary>
public static class GaitMix
{
    public const string Name = "Gait_Trot";

    private const int Samples = 24;

    // Part de course : les jambes en ont besoin pour couvrir le terrain, le buste reste droit comme à la marche.
    private const float LegShare = 0.68f;
    private const float ArmShare = 0.45f;
    private const float TorsoShare = 0.12f;

    // Les enregistrements d'origine jettent le buste en avant (23° en marchant, 47° en courant) : on en retire cette part.
    private const float WalkUpright = 0.7f;
    private const float RunUpright = 0.5f;

    /// <summary>Les os qui portent l'inclinaison ; le bassin, lui, tient les jambes : on n'y touche pas.</summary>
    private static readonly string[] Leaning = { "spine", "chest", "head" };

    private static readonly string[] Torso = { "hips", "spine", "chest", "neck", "head", "root" };
    private static readonly Dictionary<(ulong Walk, ulong Run), Animation> Made = new();
    private static readonly Dictionary<ulong, Animation> Raised = new();

    /// <summary>Ajoute le pas vif à une bibliothèque qui a la marche et la course.</summary>
    public static void AddTo(AnimationLibrary library, string walkName, string runName)
    {
        if (library.HasAnimation(Name) || !library.HasAnimation(walkName) || !library.HasAnimation(runName))
        {
            return;
        }

        Animation walk = library.GetAnimation(walkName), run = library.GetAnimation(runName);
        if (walkName.StartsWith("Gait_", System.StringComparison.Ordinal))
        {
            walk = Raise(library, walkName, WalkUpright);
            run = Raise(library, runName, RunUpright);
        }

        (ulong, ulong) pair = (walk.GetInstanceId(), run.GetInstanceId());
        if (!Made.TryGetValue(pair, out Animation? mixed) || !GodotObject.IsInstanceValid(mixed))
        {
            Made[pair] = mixed = Mix(walk, run);
        }

        library.AddAnimation(Name, mixed);
    }

    /// <summary>Remplace une allure par la même, buste redressé. Seule l'inclinaison moyenne change : le balancement reste.</summary>
    private static Animation Raise(AnimationLibrary library, string name, float part)
    {
        Animation leaning = library.GetAnimation(name);
        if (!Raised.TryGetValue(leaning.GetInstanceId(), out Animation? upright) || !GodotObject.IsInstanceValid(upright))
        {
            upright = (Animation)leaning.Duplicate(true);
            for (int track = 0; track < upright.GetTrackCount(); track++)
            {
                if (upright.TrackGetType(track) != Animation.TrackType.Rotation3D || !Leaning.Contains(upright.TrackGetPath(track).GetConcatenatedSubNames()))
                {
                    continue;
                }

                float mean = 0f;
                for (int i = 0; i < Samples; i++)
                {
                    mean += Pitch(upright.RotationTrackInterpolate(track, i / (double)Samples * upright.Length)) / Samples;
                }

                var back = new Quaternion(Vector3.Right, -mean * part);
                var turns = Enumerable.Range(0, Samples + 1).Select(i => back * upright.RotationTrackInterpolate(track, i / (double)Samples * upright.Length).Normalized()).ToList();
                for (int key = upright.TrackGetKeyCount(track) - 1; key >= 0; key--)
                {
                    upright.TrackRemoveKey(track, key);
                }

                for (int i = 0; i <= Samples; i++)
                {
                    upright.RotationTrackInsertKey(track, i / (double)Samples * upright.Length, turns[i].Normalized());
                }
            }

            Raised[leaning.GetInstanceId()] = upright;
        }

        library.RemoveAnimation(name);
        library.AddAnimation(name, upright);
        return upright;
    }

    /// <summary>Inclinaison en avant (radians).</summary>
    private static float Pitch(Quaternion q) => Mathf.Atan2(2f * ((q.W * q.X) + (q.Y * q.Z)), 1f - (2f * ((q.X * q.X) + (q.Y * q.Y))));

    private static Animation Mix(Animation walk, Animation run)
    {
        var mixed = new Animation { Length = Mathf.Sqrt((float)walk.Length * (float)run.Length), LoopMode = Animation.LoopModeEnum.Linear };
        for (int track = 0; track < walk.GetTrackCount(); track++)
        {
            NodePath path = walk.TrackGetPath(track);
            Animation.TrackType type = walk.TrackGetType(track);
            int other = run.FindTrack(path, type);
            float share = ShareOf(path);
            int added = mixed.AddTrack(type);
            mixed.TrackSetPath(added, path);
            for (int i = 0; i <= Samples; i++)
            {
                double at = i / (double)Samples, time = at * mixed.Length, onWalk = at * walk.Length, onRun = at * run.Length;
                switch (type)
                {
                    case Animation.TrackType.Rotation3D:
                        Quaternion turn = walk.RotationTrackInterpolate(track, onWalk).Normalized();
                        mixed.RotationTrackInsertKey(added, time, other < 0 ? turn : turn.Slerp(run.RotationTrackInterpolate(other, onRun).Normalized(), share));
                        break;
                    case Animation.TrackType.Position3D:
                        Vector3 place = walk.PositionTrackInterpolate(track, onWalk);
                        // Le bassin suit les jambes : c'est lui qui les garde au sol.
                        mixed.PositionTrackInsertKey(added, time, other < 0 ? place : place.Lerp(run.PositionTrackInterpolate(other, onRun), LegShare));
                        break;
                    case Animation.TrackType.Scale3D:
                        mixed.ScaleTrackInsertKey(added, time, walk.ScaleTrackInterpolate(track, onWalk));
                        break;
                }
            }
        }

        return mixed;
    }

    private static float ShareOf(NodePath path)
    {
        string bone = path.GetConcatenatedSubNames();
        return Torso.Contains(bone) ? TorsoShare : bone.Contains("leg") || bone.Contains("foot") || bone.Contains("toes") ? LegShare : ArmShare;
    }
}
