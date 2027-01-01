using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Les zones périlleuses de la route de la capitale (notes de conception §11.9). Rien ne surgit à l'écran : un
/// écriteau, planté au bord de la route, dit où l'on met les pieds.
/// </summary>
public partial class WorldController
{
    private const string SignpostModel = "res://Assets/Models/Generated/capital/signpost.glb";

    /// <summary>Échelle des modèles de la capitale (Tools/blender/generer_capitale.py).</summary>
    private const float CapitalScale = 8f;

    private static readonly Color PaintColor = new(0.70f, 0.64f, 0.50f);

    private readonly List<Node3D> _signposts = new();

    /// <summary>Plante un écriteau aux deux bouts de chaque zone, face à celui qui arrive.</summary>
    private void PlantSignposts()
    {
        if (_settlements.FirstOrDefault(s => s.Data.IsRemote && s.Index > 0) is not { } city || GD.Load<PackedScene>(SignpostModel) is not { } model)
        {
            return;
        }

        Vec2 from = Grid.Layout.HexToWorld(_settlements[city.Index - 1].Cell), to = Grid.Layout.HexToWorld(city.Cell);
        foreach (PerilZoneResource peril in Perils)
        {
            var center = new HexCoord(peril.Cell.X, peril.Cell.Y);
            List<Vec2> inside = Enumerable.Range(0, 401).Select(i => Grid.Terrain!.Relief.RoadPoint(from, to, i / 400f))
                .Where(p => Grid.Layout.WorldToHex(p).DistanceTo(center) <= peril.Radius).ToList();
            if (inside.Count < 8)
            {
                Core.Log.Error(LogCategory, $"La route ne traverse pas {peril.Name}.");
                continue;
            }

            Plant(inside[0], inside[6] - inside[0]);
            Plant(inside[^1], inside[^7] - inside[^1]);

            void Plant(Vec2 at, Vec2 way)
            {
                way = Vec2.Normalize(way);
                // À droite de la route, à trois mètres : on le lit sans quitter le chemin.
                Vec2 side = at + (new Vec2(-way.Y, way.X) * 3.2f), other = at - (new Vec2(-way.Y, way.X) * 3.2f);
                // À gauche si la droite est dans l'eau.
                if (!Grid.FootingAt(new Vector3(side.X, 0f, side.Y), 1.1f, 1.4f).IsDry && Grid.FootingAt(new Vector3(other.X, 0f, other.Y), 1.1f, 1.4f).IsDry)
                {
                    side = other;
                }

                var post = model.Instantiate<Node3D>();
                Grid.AddChild(post);
                post.Name = $"Signpost{_signposts.Count}";
                post.GlobalPosition = Grid.SetDown(new Vector3(side.X, 0f, side.Y), footprint: 1.1f, reach: 1.4f);
                // La planche (vers -Z) regarde celui qui arrive.
                post.Rotation = new Vector3(0f, Mathf.Atan2(way.X, way.Y), 0f);
                post.Scale = Vector3.One * CapitalScale;
                Carve(post, peril.Name.ToUpperInvariant(), 0.185f, 40, 0.30f);
                Carve(post, peril.Warning, 0.115f, 30, 0.29f);
                _signposts.Add(post);
            }
        }
    }

    /// <summary>Écrit sur une planche de l'écriteau (cotes en unités du modèle).</summary>
    private void Carve(Node3D post, string text, float height, int size, float width)
    {
        const float pixel = 0.0009f;
        text = GameTranslation.Say(text);
        float wide = (MapFont ?? ThemeDB.FallbackFont).GetStringSize(text, fontSize: size).X * pixel;
        post.AddChild(new Label3D
        {
            Text = text,
            Font = MapFont,
            FontSize = size,
            OutlineSize = 5,
            OutlineModulate = PaintColor,
            // Un nom trop long se serre, plutôt que de dépasser de la planche.
            PixelSize = pixel * Mathf.Min(1f, width / Mathf.Max(wide, 0.01f)),
            Modulate = PaintColor,
            Shaded = false,
            DoubleSided = false,
            Position = new Vector3(0f, height, -0.030f),
            Rotation = new Vector3(0f, Mathf.Pi, 0f),
        });
    }

    /// <summary>Les zones dont on a vu au moins un bout.</summary>
    private IEnumerable<MapPlace> PerilsOnMap()
        => Perils.Where(p => HexCoord.Range(new HexCoord(p.Cell.X, p.Cell.Y), p.Radius).Any(_fog.Explored.Contains)).Select(p =>
        {
            Vec2 at = Grid.Layout.HexToWorld(new HexCoord(p.Cell.X, p.Cell.Y));
            return new MapPlace(new Vector2(at.X, at.Y), p.Name, MapSign.Peril);
        });
}
