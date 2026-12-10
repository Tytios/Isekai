using System.Collections.Generic;
using System.Linq;
using Godot;
using Issekai.Simulation.Hex;

namespace Issekai.Presentation.World;

/// <summary>
/// Affiche une zone de tuiles hexagonales provisoires (formes de couleur) et la surbrillance
/// de la case survolée.
/// </summary>
/// <remarks>
/// <para>
/// Toutes les tuiles sont dessinées par UN SEUL <see cref="MultiMeshInstance3D"/> : une seule
/// commande de dessin pour des centaines de tuiles, au lieu d'un nœud par tuile. C'est la base
/// de la technique prévue pour les chunks (voir notes de conception §5).
/// </para>
/// <para>
/// Les tuiles sont des prismes hexagonaux générés (<see cref="CylinderMesh"/> à 6 côtés).
/// Godot place le premier sommet d'un cylindre sur l'axe Z : les hexagones sont donc
/// « pointe en haut » vers -Z (le nord), ce qui correspond à <see cref="HexLayout"/>.
/// Ils seront remplacés par les modèles low poly de l'auteur.
/// </para>
/// </remarks>
public partial class HexGridView : Node3D
{
    /// <summary>Rayon de la zone affichée, en cases autour de l'origine.</summary>
    [Export(PropertyHint.Range, "1,60")]
    public int Radius { get; set; } = 12;

    /// <summary>Épaisseur des tuiles provisoires, en mètres.</summary>
    [Export]
    public float TileHeight { get; set; } = 0.25f;

    /// <summary>Espace laissé entre deux tuiles pour bien les distinguer (fraction de la taille).</summary>
    [Export(PropertyHint.Range, "0,0.3")]
    public float Gap { get; set; } = 0.06f;

    private readonly HexLayout _layout = HexLayout.Standard;
    private readonly HashSet<HexCoord> _cells = new();
    private MeshInstance3D _highlight = null!;

    /// <summary>Disposition utilisée pour convertir cases et positions.</summary>
    public HexLayout Layout => _layout;

    /// <summary>Hauteur du dessus des tuiles (Y), utile pour viser une case à la souris.</summary>
    public float TopY => TileHeight;

    public override void _Ready()
    {
        BuildTiles();
        _highlight = CreateHighlight();
        AddChild(_highlight);
        SetHighlight(null);
    }

    /// <summary>Vrai si la case fait partie de la zone affichée.</summary>
    public bool Contains(HexCoord hex) => _cells.Contains(hex);

    /// <summary>Met en surbrillance la case donnée, ou retire la surbrillance si <c>null</c>.</summary>
    public void SetHighlight(HexCoord? hex)
    {
        if (hex is not { } cell || !Contains(cell))
        {
            _highlight.Visible = false;
            return;
        }

        System.Numerics.Vector2 center = _layout.HexToWorld(cell);
        _highlight.Position = new Vector3(center.X, TopY + 0.01f, center.Y);
        _highlight.Visible = true;
    }

    private void BuildTiles()
    {
        List<HexCoord> cells = HexCoord.Range(HexCoord.Zero, Radius).ToList();
        _cells.UnionWith(cells);

        float radius = _layout.CircumRadius * (1f - Gap);
        var mesh = new CylinderMesh
        {
            TopRadius = radius,
            BottomRadius = radius,
            Height = TileHeight,
            RadialSegments = 6,
            Rings = 1,
            // Les couleurs par instance du MultiMesh servent de couleur de base.
            Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.9f },
        };

        var multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = cells.Count,
        };

        for (int i = 0; i < cells.Count; i++)
        {
            System.Numerics.Vector2 center = _layout.HexToWorld(cells[i]);
            // Le cylindre est centré sur son milieu : on le remonte d'une demi-hauteur pour que
            // le dessous soit à Y = 0 et le dessus à Y = TileHeight.
            multiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(center.X, TileHeight / 2f, center.Y)));
            multiMesh.SetInstanceColor(i, ColorFor(cells[i]));
        }

        AddChild(new MultiMeshInstance3D { Name = "Tiles", Multimesh = multiMesh });
    }

    private MeshInstance3D CreateHighlight()
    {
        var mesh = new CylinderMesh
        {
            TopRadius = _layout.CircumRadius,
            BottomRadius = _layout.CircumRadius,
            Height = 0.02f,
            RadialSegments = 6,
            Rings = 1,
            Material = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.85f, 0.3f, 0.55f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };

        return new MeshInstance3D { Name = "Highlight", Mesh = mesh };
    }

    /// <summary>
    /// Couleur provisoire d'une case : une variation de vert déterministe (même case = même couleur),
    /// avec l'anneau extérieur plus sombre pour visualiser le bord de la zone (futures cases de fuite).
    /// </summary>
    private Color ColorFor(HexCoord hex)
    {
        if (hex.DistanceTo(HexCoord.Zero) == Radius)
        {
            return new Color(0.55f, 0.35f, 0.32f);
        }

        // Petit hachage entier stable, sans aléatoire : la grille est identique à chaque lancement.
        int hash = (hex.Q * 73856093) ^ (hex.R * 19349663);
        float variation = (hash & 0xFF) / 255f;
        return new Color(0.30f + 0.08f * variation, 0.52f + 0.10f * variation, 0.28f);
    }
}
