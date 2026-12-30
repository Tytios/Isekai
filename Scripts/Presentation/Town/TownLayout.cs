using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.Town;

/// <summary>Lit l'agencement d'un lieu dans sa scène : emprise des modèles, obstacles, interactions.</summary>
public static class TownLayout
{
    /// <summary>
    /// Obstacles au sol, déduits de l'emprise des modèles selon leur groupe : <c>obstacle</c>
    /// (rectangle), <c>obstacle_round</c> (disque), <c>obstacle_tree</c> (le tronc seul),
    /// <c>obstacle_wall</c> (muraille qui n'est pas dans l'axe du lieu), <c>obstacle_feet</c> (disques notés dans la scène).
    /// </summary>
    /// <param name="frame">Le lieu.</param>
    /// <param name="posts">Nœuds dont chaque enfant est un mât (lampes).</param>
    /// <param name="trim">Part de l'emprise rognée de chaque côté (avancées de toit, marches), pour longer les murs.</param>
    public static List<TownObstacle> Obstacles(Node3D frame, Node? posts = null, float trim = 0.06f)
    {
        var obstacles = new List<TownObstacle>();
        foreach ((string group, Func<Aabb, TownObstacle> shape) in new (string, Func<Aabb, TownObstacle>)[]
        {
            ("obstacle", box => TownObstacle.Box(new Vec2(box.Position.X, box.Position.Z) + (new Vec2(box.Size.X, box.Size.Z) * trim), new Vec2(box.End.X, box.End.Z) - (new Vec2(box.Size.X, box.Size.Z) * trim))),
            ("obstacle_round", box => TownObstacle.Circle(Flat(box.GetCenter()), Mathf.Min(box.Size.X, box.Size.Z) * 0.45f)),
            // Arbres : seul le tronc gêne (le feuillage passe au-dessus de la tête).
            ("obstacle_tree", box => TownObstacle.Circle(Flat(box.GetCenter()), Mathf.Max(box.Size.X, box.Size.Z) * 0.12f)),
        })
        {
            foreach (Node3D node in frame.GetTree().GetNodesInGroup(group).OfType<Node3D>().Where(frame.IsAncestorOf))
            {
                if (Bounds(frame, node) is { } bounds)
                {
                    obstacles.Add(shape(bounds));
                }
            }
        }

        // Muraille de biais : une file de disques le long de son axe, faute de rectangle tourné.
        foreach (Node3D wall in frame.GetTree().GetNodesInGroup("obstacle_wall").OfType<Node3D>().Where(frame.IsAncestorOf))
        {
            if (Bounds(wall, wall) is { } box)
            {
                Transform3D place = frame.GlobalTransform.AffineInverse() * wall.GlobalTransform;
                float scale = place.Basis.Scale.Z, radius = box.Size.Z * scale / 2f;
                int count = Mathf.CeilToInt(box.Size.X * place.Basis.Scale.X / radius);
                for (int i = 0; i <= count; i++)
                {
                    obstacles.Add(TownObstacle.Circle(Flat(place * new Vector3(box.Position.X + (box.Size.X * i / count), 0f, box.GetCenter().Z)), radius));
                }
            }
        }

        // Lieu ouvert où l'on entre : chaque mur et chaque banc a son disque, noté dans la scène (x, 0, z, rayon).
        foreach (Node3D hall in frame.GetTree().GetNodesInGroup("obstacle_feet").OfType<Node3D>().Where(n => frame.IsAncestorOf(n) && n.HasMeta("feet")))
        {
            float[] feet = hall.GetMeta("feet").AsFloat32Array();
            Transform3D place = frame.GlobalTransform.AffineInverse() * hall.GlobalTransform;
            for (int i = 0; i + 3 < feet.Length; i += 4)
            {
                obstacles.Add(TownObstacle.Circle(Flat(place * new Vector3(feet[i], feet[i + 1], feet[i + 2])), feet[i + 3]));
            }
        }

        obstacles.AddRange((posts?.GetChildren().OfType<Node3D>() ?? Enumerable.Empty<Node3D>()).Select(l => TownObstacle.Circle(Flat(l.Position), 0.2f)));
        return obstacles;
    }

    /// <summary>
    /// Interactions fixes : marqueurs sous <c>Interactions</c> (métadonnées <c>kind</c>, <c>tab</c>,
    /// <c>prompt</c>), chacune avec le modèle à souligner : celui que nomme sa métadonnée <c>model</c>, sinon le plus proche.
    /// </summary>
    public static IEnumerable<(TownInteraction Interaction, Node3D? Model)> Interactions(Node3D frame, Node models)
    {
        foreach (Node3D marker in frame.GetNode("Interactions").GetChildren().OfType<Node3D>())
        {
            var kind = Enum.Parse<TownInteractionKind>(marker.GetMeta("kind", nameof(TownInteractionKind.OpenMenu)).AsString());
            var interaction = new TownInteraction(
                kind == TownInteractionKind.OpenMenu ? marker.GetMeta("tab", 0).AsInt32().ToString(CultureInfo.InvariantCulture) : marker.Name.ToString(),
                kind,
                marker.GetMeta("prompt", marker.Name.ToString()).AsString(),
                Flat(marker.Position),
                2.2f);
            Node3D? named = marker.HasMeta("model") ? frame.GetNodeOrNull<Node3D>(marker.GetMeta("model").AsString()) : null;
            // Un sanctuaire ne se souligne pas : le trait dessinerait tout l'édifice, jusqu'au toit effacé.
            yield return (interaction, interaction.Kind == TownInteractionKind.Shrine ? null : named ?? models.GetChildren().OfType<Node3D>().MinBy(b => b.Position.DistanceTo(marker.Position)));
        }
    }

    /// <summary>Boîte englobante d'un modèle, dans le repère du lieu.</summary>
    public static Aabb? Bounds(Node3D frame, Node3D root)
    {
        Aabb? total = null;
        Transform3D toLocal = frame.GlobalTransform.AffineInverse();
        foreach (VisualInstance3D visual in root.FindChildren("*", nameof(VisualInstance3D), true, false).OfType<VisualInstance3D>())
        {
            Aabb box = toLocal * visual.GlobalTransform * visual.GetAabb();
            total = total is { } t ? t.Merge(box) : box;
        }

        return total;
    }

    private static Vec2 Flat(Vector3 point) => new(point.X, point.Z);
}
