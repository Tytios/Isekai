using System.Linq;
using Godot;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>Règle un modèle déjà en place selon son apparence : pièces montrées, formes dosées, couleurs.</summary>
/// <remarks>
/// Peut être rappelé sans recréer le modèle : l'écran de création s'en sert à chaque changement, et l'animation
/// en cours ne s'interrompt pas.
/// </remarks>
public static class ModelDresser
{
    /// <param name="root">Modèle, ou un de ses parents.</param>
    /// <param name="visual">Apparence voulue.</param>
    public static void Apply(Node root, UnitVisualResource visual)
    {
        foreach (MeshInstance3D mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
        {
            if (mesh.GetParent() is not Skeleton3D)
            {
                continue; // Ce qui est tenu en main garde son aspect.
            }

            if (visual.Parts.Length > 0)
            {
                mesh.Visible = visual.Parts.Contains(mesh.Name.ToString());
                if (!mesh.Visible)
                {
                    continue;
                }
            }

            foreach ((string shape, float amount) in visual.Shapes)
            {
                int index = mesh.FindBlendShapeByName(shape);
                if (index >= 0)
                {
                    mesh.SetBlendShapeValue(index, amount);
                }
            }

            Recolor(mesh, visual);
        }
    }

    /// <summary>Seule la couleur change : la matière (reflets, ombre peinte dans les sommets) reste celle du modèle.</summary>
    private static void Recolor(MeshInstance3D mesh, UnitVisualResource visual)
    {
        for (int surface = 0; surface < mesh.GetSurfaceOverrideMaterialCount(); surface++)
        {
            if (mesh.Mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D material || !visual.MaterialColors.TryGetValue(material.ResourceName, out Color color))
            {
                continue;
            }

            if (mesh.GetSurfaceOverrideMaterial(surface) is not BaseMaterial3D own)
            {
                own = (BaseMaterial3D)material.Duplicate();
                mesh.SetSurfaceOverrideMaterial(surface, own);
            }

            own.AlbedoColor = color;
        }
    }
}
