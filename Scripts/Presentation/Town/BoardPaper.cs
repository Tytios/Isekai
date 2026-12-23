using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>Ce qui est écrit sur un papier du tableau.</summary>
/// <param name="Id">Identifiant de la quête.</param>
/// <param name="Title">Titre, écrit gros.</param>
/// <param name="Text">Le message de celui qui demande de l'aide.</param>
/// <param name="Goal">Ce qu'il faut faire (« 3 × Slime vert »).</param>
/// <param name="Reward">Ce qu'on y gagne.</param>
/// <param name="Author">Signature.</param>
/// <param name="Hand">Écriture (0 greffière, 1 main lente, 2 main pressée).</param>
/// <param name="Rank">Rang de la quête.</param>
/// <param name="Doable">À la portée du héros (un rang d'écart au plus).</param>
public sealed record PaperText(string Id, string Title, string Text, string Goal, string Reward, string Author, int Hand, AdventurerRank Rank, bool Doable);

/// <summary>
/// Un papier épinglé au tableau : une feuille un peu gondolée, écrite à la main, avec le sceau de cire
/// du rang. Son origine est au clou, en haut ; il se balance quand on le frôle.
/// </summary>
public partial class BoardPaper : Node3D
{
    public const float Width = 0.32f;
    public const float Height = 0.46f;

    /// <summary>Distance du clou au centre de la feuille.</summary>
    public const float Drop = (Height * 0.5f) - 0.02f;

    private const float InkSize = 0.0005f;
    private const float LineSpacing = -4f;

    /// <summary>Largeur écrite, en pixels de texte.</summary>
    private const float LineWidth = (Width - 0.036f) / InkSize;
    private static readonly Color Ink = new(0.075f, 0.065f, 0.085f);
    private static readonly Color[] Sheets = { new(0.86f, 0.77f, 0.60f), new(0.90f, 0.84f, 0.70f), new(0.80f, 0.72f, 0.56f) };
    private float _swing;
    private float _swingSpeed;
    private float _tilt;

    public PaperText Text { get; private set; } = null!;

    /// <summary>Le clou, qui reste au tableau quand on arrache la feuille.</summary>
    public MeshInstance3D Nail { get; private set; } = null!;

    /// <summary>Le papier est regardé : il se relève un peu.</summary>
    public bool Hovered { get; set; }

    /// <summary>Cire du rang, du plus humble au plus prestigieux.</summary>
    public static Color RankColor(AdventurerRank rank) => rank switch
    {
        AdventurerRank.F => new Color(0.46f, 0.42f, 0.38f),
        AdventurerRank.E => new Color(0.26f, 0.50f, 0.32f),
        AdventurerRank.D => new Color(0.20f, 0.42f, 0.72f),
        AdventurerRank.C => new Color(0.45f, 0.28f, 0.78f),
        AdventurerRank.B => new Color(0.80f, 0.42f, 0.14f),
        AdventurerRank.A => new Color(0.75f, 0.13f, 0.18f),
        _ => new Color(0.92f, 0.68f, 0.20f),
    };

    public static BoardPaper Create(PaperText text, IReadOnlyList<Font> handwriting, int seed)
    {
        var paper = new BoardPaper { Name = $"Paper_{text.Id}", Text = text };
        paper.Build(handwriting, new Random(seed));
        return paper;
    }

    private void Build(IReadOnlyList<Font> handwriting, Random random)
    {
        Color sheet = Sheets[random.Next(Sheets.Length)];
        AddChild(new MeshInstance3D
        {
            Mesh = Sheet(random),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Text.Doable ? sheet : sheet * 0.62f, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        });
        // Le clou.
        Nail = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.009f, BottomRadius = 0.006f, Height = 0.02f, RadialSegments = 6, Rings = 1 },
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Position = new Vector3(0f, 0f, 0.012f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.22f, 0.25f), Metallic = 0.7f, Roughness = 0.45f },
        };
        AddChild(Nail);

        Font font = handwriting[Mathf.Clamp(Text.Hand, 0, handwriting.Count - 1)];
        // Les écritures n'ont pas la même chasse : on les ramène à une taille comparable.
        float size = Text.Hand switch { 0 => 1.02f, 1 => 0.95f, _ => 0.94f };
        float top = -0.030f;
        top -= Write(font, Text.Title, (int)(62 * size), top, HorizontalAlignment.Center) + 0.008f;
        const float foot = -Height + 0.02f;
        const float goal = foot + 0.112f;
        // On écrit aussi gros que la feuille le permet, comme tout le monde.
        int body = (int)(54 * size);
        while (body > 28 && HeightOf(font, Text.Text, body) > top - goal - 0.012f)
        {
            body--;
        }

        Write(font, Text.Text, body, top, HorizontalAlignment.Left);
        Write(font, Text.Goal, (int)(48 * size), goal, HorizontalAlignment.Left, wrap: false);
        Write(font, Text.Reward, (int)(40 * size), foot + 0.080f, HorizontalAlignment.Left, wrap: false);
        Write(font, $"— {Text.Author}", (int)(38 * size), foot + 0.046f, HorizontalAlignment.Left, wrap: false);
        Seal(font, new Vector3((Width * 0.5f) - 0.042f, foot + 0.034f, 0.004f), random);
    }

    /// <summary>Écrit un texte et renvoie la hauteur prise.</summary>
    private float Write(Font font, string text, int size, float top, HorizontalAlignment align, bool wrap = true)
    {
        var label = new Label3D
        {
            Text = text,
            Font = font,
            FontSize = size,
            PixelSize = InkSize,
            Modulate = Text.Doable ? Ink : Ink with { A = 0.75f },
            OutlineSize = 0,
            Width = LineWidth,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Top,
            LineSpacing = LineSpacing,
            Position = new Vector3(align == HorizontalAlignment.Left ? -LineWidth * InkSize * 0.5f : 0f, top, 0.0045f),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            RenderPriority = 1,
        };
        AddChild(label);
        return HeightOf(font, text, size);
    }

    /// <summary>Hauteur d'un texte une fois coupé en lignes.</summary>
    private static float HeightOf(Font font, string text, int size)
    {
        Vector2 block = font.GetMultilineStringSize(text, HorizontalAlignment.Left, LineWidth, size);
        int lines = Mathf.RoundToInt(block.Y / font.GetHeight(size));
        return (block.Y + (lines * LineSpacing)) * InkSize;
    }

    /// <summary>Sceau de cire : la couleur et la lettre du rang se lisent de loin.</summary>
    private void Seal(Font font, Vector3 at, Random random)
    {
        Color wax = RankColor(Text.Rank);
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.031f, Height = 0.008f, RadialSegments = 9, Rings = 1 },
            Position = at,
            Basis = new Basis(Vector3.Right, Mathf.Pi * 0.5f) * new Basis(Vector3.Up, random.Next(0, 60) * 0.0175f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Text.Doable ? wax : wax * 0.6f, Roughness = 0.35f },
        });
        AddChild(new Label3D
        {
            Text = Text.Rank.ToString(),
            Font = font,
            FontSize = 76,
            PixelSize = InkSize,
            Modulate = new Color(1f, 0.95f, 0.85f),
            OutlineSize = 6,
            OutlineModulate = wax.Darkened(0.55f),
            Position = at + new Vector3(0f, 0f, 0.006f),
            RenderPriority = 2,
        });
    }

    /// <summary>Feuille low poly : le bas rebique et les bords sont un peu irréguliers.</summary>
    private static ArrayMesh Sheet(Random random)
    {
        const int columns = 4;
        const int rows = 6;
        var points = new Vector3[columns + 1, rows + 1];
        float curlLeft = 0.006f + ((float)random.NextDouble() * 0.022f);
        float curlRight = 0.006f + ((float)random.NextDouble() * 0.022f);
        for (int x = 0; x <= columns; x++)
        {
            for (int y = 0; y <= rows; y++)
            {
                float u = x / (float)columns;
                // Dernier rang étroit : seul le bord du bas rebique, l'écriture et le sceau restent à plat.
                float v = y == rows ? 1f : y * 0.955f / (rows - 1);
                bool edge = x is 0 or columns || y is 0 or rows;
                float jitter = edge ? ((float)random.NextDouble() - 0.5f) * 0.006f : 0f;
                // Seul le dernier rang rebique : le texte reste à plat.
                float curl = y == rows ? Mathf.Lerp(curlLeft, curlRight, u) * Mathf.Abs((u * 2f) - 1f) : 0f;
                points[x, y] = new Vector3(((u - 0.5f) * Width) + jitter, 0.02f - (v * Height) + jitter, curl);
            }
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetSmoothGroup(uint.MaxValue);
        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                foreach ((int dx, int dy) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
                {
                    tool.AddVertex(points[x + dx, y + dy]);
                }
            }
        }

        tool.GenerateNormals();
        return tool.Commit();
    }

    /// <summary>On l'a frôlé : il se balance au bout de son clou.</summary>
    public void Brush(float push) => _swingSpeed += push;

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        // Pendule amorti : il revient à sa place en deux ou trois balancements.
        _swingSpeed += ((-60f * _swing) - (3.2f * _swingSpeed)) * dt;
        _swing += _swingSpeed * dt;
        _tilt = Mathf.Lerp(_tilt, Hovered ? 0.05f : 0f, 1f - Mathf.Exp(-10f * dt));
        if (GetChildCount() > 0 && !Loose)
        {
            Rotation = new Vector3(-_tilt, 0f, Lean + _swing);
        }
    }

    /// <summary>Inclinaison de repos : personne n'épingle droit.</summary>
    public float Lean { get; set; }

    /// <summary>Arraché : c'est la main qui le mène.</summary>
    public bool Loose { get; set; }
}
