using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Garnit les murs d'une salle : les emplacements sont les marqueurs du nœud <c>Decor</c> (métadonnées
/// <c>width</c> et <c>floor</c>, l'axe +Z du marqueur vers la salle), le tirage vient de <see cref="TavernDecor"/>.
/// </summary>
public static class TavernFurnisher
{
    /// <summary>Le tableau, juste devant le fond du cadre.</summary>
    private const float PictureDepth = 0.034f;

    /// <returns>Ce qui a été posé : emplacement → objet.</returns>
    public static IReadOnlyDictionary<string, string> Furnish(Node3D room, DecorSetResource? set, int seed)
    {
        List<Node3D> markers = room.GetNodeOrNull("Decor")?.GetChildren().OfType<Node3D>().ToList() ?? new List<Node3D>();
        if (set is null || markers.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        List<DecorSlot> slots = markers.Select(m => new DecorSlot(m.Name, m.GetMeta("floor", false).AsBool(), m.GetMeta("width", 1f).AsDouble())).ToList();
        IReadOnlyDictionary<string, string> picked = TavernDecor.Pick(slots, set.Items.Select(i => i.ToItem()).ToList(), seed);
        var random = new SeededRandom(seed * 7);
        var pictures = new List<Texture2D>();
        foreach (Node3D marker in markers.Where(m => picked.ContainsKey(m.Name)))
        {
            DecorItemResource item = set.Items.First(i => i.Id == picked[marker.Name]);
            if (item.Model?.Instantiate() is not Node3D node)
            {
                continue;
            }

            marker.AddChild(node);
            if (item.OnFloor)
            {
                node.AddToGroup("obstacle");
            }

            if (item.Pictures.Count > 0)
            {
                // Pas deux fois le même tableau dans une salle.
                List<Texture2D> fresh = item.Pictures.Where(p => !pictures.Contains(p)).ToList();
                Texture2D picture = fresh.Count > 0 ? fresh[random.Next(0, fresh.Count)] : item.Pictures[0];
                pictures.Add(picture);
                node.AddChild(Canvas(picture, item.Opening));
            }
        }

        return picked;
    }

    /// <summary>La toile : l'image recadrée au format du cadre, peinte (ni reflet, ni lumière propre).</summary>
    private static MeshInstance3D Canvas(Texture2D picture, Vector2 opening)
    {
        float image = (float)picture.GetWidth() / picture.GetHeight();
        float frame = opening.X / opening.Y;
        Vector3 scale = image > frame ? new Vector3(frame / image, 1f, 1f) : new Vector3(1f, image / frame, 1f);
        var paint = new StandardMaterial3D
        {
            AlbedoTexture = picture,
            // Nos images sont sombres ; un vernis clair les rend lisibles à la bougie.
            AlbedoColor = new Color(1.9f, 1.8f, 1.65f),
            Roughness = 0.85f,
            Uv1Scale = scale,
            Uv1Offset = new Vector3((1f - scale.X) / 2f, (1f - scale.Y) / 2f, 0f),
        };
        return new MeshInstance3D { Name = "Canvas", Mesh = new QuadMesh { Size = opening }, MaterialOverride = paint, Position = new Vector3(0f, 0f, PictureDepth) };
    }
}
