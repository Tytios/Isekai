using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Grands repères : un par région, vus de très loin. Ils ne dépendent ni des chunks chargés ni du voile des terres
/// inconnues, seulement de la brume du lointain : c'est eux qu'on vise quand on ne sait pas où aller.
/// </summary>
public partial class WorldController
{
    /// <summary>Le modèle, et les pieds où l'on ne passe pas (centre et rayon, avant rotation).</summary>
    private static readonly (string Model, (float X, float Z, float Radius)[] Feet)[] LandmarkKinds =
    {
        ("landmark_tree", new[] { (0f, 0f, 3f) }),
        ("landmark_tower", new[] { (0f, 0f, 3.9f) }),
        ("landmark_arch", new[] { (-9.5f, 0f, 4.2f), (9.5f, 0f, 4.2f) }),
        ("landmark_needle", new[] { (0f, 0f, 4.4f), (5.2f, -2f, 2.6f), (-3.8f, -3.4f, 2.2f), (1.5f, 5f, 1.7f) }),
        ("landmark_stones", Enumerable.Range(0, 7).Where(i => i != 4).Select(i => (Mathf.Cos(i / 7f * Mathf.Tau) * 9f, -Mathf.Sin(i / 7f * Mathf.Tau) * 9f, 1.6f)).Append((0f, 0f, 3f)).ToArray()),
    };

    private readonly List<(HexCoord Cell, Node3D View)> _landmarks = new();

    /// <summary>Les pieds de chacun, une fois posés : on y grimpe.</summary>
    private readonly Dictionary<Node3D, List<(Vector2 Center, float Radius)>> _landmarkFeet = new();

    /// <summary>À poser en dernier : tout le reste du monde garde sa place, y compris dans les parties commencées.</summary>
    private void RaiseLandmarks(IReadOnlyCollection<HexCoord> avoid)
    {
        IReadOnlyList<(int Region, HexCoord Cell)> marks = Landmarks.Place(_settlements.Select(s => s.Cell).ToList(), _world.CellAt, Seed,
            c => avoid.Concat(_ruins).Concat(_dungeonSites.Select(d => d.Cell)).All(a => a.DistanceTo(c) > 2) && !InVillage(c) && !c.Neighbors().Append(c).Any(OnAnyRoad)
                && Grid.FootingAt(Grid.CellToWorld(c), 6f, 0f).Drop < 1.6f && Grid.FootingAt(Grid.CellToWorld(c), 4.4f, 0f).IsDry);
        foreach ((int region, HexCoord cell) in marks)
        {
            // Un de chaque : quand sa sorte est déjà posée, il prend la première qui manque.
            (string model, (float X, float Z, float Radius)[] feet) = LandmarkKinds[region % LandmarkKinds.Length] is var usual && _landmarks.All(l => l.View.Name != usual.Model)
                ? usual : LandmarkKinds.FirstOrDefault(k => _landmarks.All(l => l.View.Name != k.Model), usual);
            if (GD.Load<PackedScene>($"res://Assets/Models/Generated/landmarks/{model}.glb")?.Instantiate<Node3D>() is not { } view)
            {
                continue;
            }

            view.Name = model;
            Grid.AddChild(view);
            float yaw = ProceduralTerrain.Hash(cell.Q, cell.R, 31) % 360;
            view.GlobalPosition = Grid.SetDown(Grid.CellToWorld(cell), 6f, 0f);
            view.RotationDegrees = new Vector3(0f, yaw, 0f);
            foreach (GeometryInstance3D part in view.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
            {
                // Au-delà, la brume l'a de toute façon avalé.
                part.VisibilityRangeEnd = 380f;
            }

            Grid.Tower(view);
            _landmarks.Add((cell, view));
            _landmarkFeet[view] = new();
            // Sa cime est large : aucun arbre dedans, même s'il reste de la place au pied.
            (Vector2 center, float reach) = FootOf(view);
            _rubble.Add((center, reach));
            foreach ((float x, float z, float radius) in feet)
            {
                Vector3 foot = view.Position + (view.Basis * new Vector3(x, 0f, z));
                _obstacles.Add((new Vector2(foot.X, foot.Z), radius));
                _landmarkFeet[view].Add((new Vector2(foot.X, foot.Z), radius));
            }

            RaiseClimb(cell, view, model);
            foreach (Drum post in _climbs[^1].Course.Drums.Where(d => d.Center.Y - d.Half < view.GlobalPosition.Y + 1.2f && d.Center.Y + d.Half > view.GlobalPosition.Y))
            {
                // Les piliers du parcours aussi se contournent, pour tout le monde.
                var at = new Vector2(post.Center.X, post.Center.Z);
                if (_landmarkFeet[view].All(f => f.Center.DistanceTo(at) + post.Radius > f.Radius + 0.3f))
                {
                    _obstacles.Add((at, post.Radius));
                    _landmarkFeet[view].Add((at, post.Radius));
                }
            }

            if (_map.Contains(cell))
            {
                RebuildChunkOf(cell);
            }
        }

        Log.Info(LogCategory, $"Grands repères : {string.Join(", ", _landmarks.Select(l => $"{l.View.Name} {l.Cell}"))}.");
    }

    /// <summary>Développement, « --show=landmark:1:6 » : face au repère 1, à six dalles.</summary>
    private async System.Threading.Tasks.Task ShowLandmark(string[] parts)
    {
        (HexCoord cell, Node3D view) = _landmarks[int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)];
        int away = parts.Length > 2 ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 4;
        _heroCell = HexCoord.Ring(cell, away).Where(c => IsLand(c) && !InVillage(c)).OrderBy(c => HexCoord.Line(cell, c).Count(l => l != cell && _world.CellAt(l).Feature != HexFeature.None)).First();
        RefreshChunks();
        _heroView.SnapTo(Grid.CellToWorld(_heroCell));
        RefreshFog(force: true);
        Vector3 to = view.GlobalPosition - _heroView.GlobalPosition;
        CameraRig.RestoreYaw(Mathf.Atan2(-to.X, -to.Z));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(9f);
        // Personne ne vient déranger la photo.
        _monsters.ToList().ForEach(m => m.NextThinkAt = double.MaxValue);
        await Frames(4);
        CameraRig.Gaze(-0.02f);
    }
}
