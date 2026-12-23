using System;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Un papier épinglé au tableau : une feuille usée, pliée, écrite à la main, avec le sceau de cire du
/// rang. Son origine est à la punaise, en haut ; il se balance quand on le frôle, et il se déchire.
/// </summary>
public partial class BoardPaper : Node3D
{
    /// <summary>Distance du bord haut à la punaise.</summary>
    private const float PinInset = 0.02f;

    private static readonly Color[] Sheets = { new(0.80f, 0.69f, 0.50f), new(0.86f, 0.78f, 0.62f), new(0.74f, 0.64f, 0.47f), new(0.82f, 0.75f, 0.64f) };
    private static readonly Color[] Pins = { new(0.70f, 0.50f, 0.18f), new(0.45f, 0.44f, 0.46f), new(0.52f, 0.16f, 0.12f) };
    private ShaderMaterial _look = null!;
    private MeshInstance3D _sheet = null!;
    private MeshInstance3D _shadow = null!;
    private MeshInstance3D _pin = null!;
    private Vector2 _size;
    private float _swing;
    private float _swingSpeed;
    private float _lift;

    public PaperText Text { get; private set; } = null!;

    /// <summary>Le papier est regardé : il passe devant les autres.</summary>
    public bool Hovered { get; set; }

    /// <summary>Place au tableau.</summary>
    public Vector3 Rest { get; set; }

    /// <summary>Inclinaison de repos : personne n'épingle droit.</summary>
    public float Lean { get; set; }

    /// <summary>Arraché (ou pas encore épinglé) : c'est la main qui le mène.</summary>
    public bool Loose { get; private set; }

    /// <summary>Centre de la feuille, dans son repère.</summary>
    public Vector3 Middle => new(0f, PinInset - (_size.Y * 0.5f), 0f);

    /// <summary>Coin du bas par où on l'attrape, dans son repère.</summary>
    /// <param name="side">1 : à droite ; −1 : à gauche.</param>
    public Vector3 Corner(float side) => new(side * _size.X * 0.42f, PinInset - (_size.Y * 0.88f), 0.004f);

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

    /// <summary>Teinte de la feuille selon sa graine.</summary>
    public static Color SheetColor(int seed) => Sheets[Mathf.PosMod(seed, Sheets.Length)];

    /// <summary>Usure de la feuille selon son histoire.</summary>
    public static float WearOf(PaperText text) => Mathf.Clamp(0.35f + (Mathf.PosMod(text.Seed, 5) * 0.09f) + (text.Dirt * 0.4f), 0f, 1f);

    public static BoardPaper Create(PaperText text, PaperPress press)
    {
        var paper = new BoardPaper { Name = $"Paper_{text.Id}", Text = text, _size = text.Size };
        paper.Build(press);
        return paper;
    }

    /// <summary>Un vieux bout de papier resté sous sa punaise : on a beaucoup arraché, ici.</summary>
    public static Node3D Remnant(int seed)
    {
        var random = new Random(seed);
        var size = new Vector2(0.32f, 0.46f);
        ShaderMaterial look = Look(size, SheetColor(seed) * 0.86f, seed, 0.9f);
        look.SetShaderParameter("piece", 2);
        look.SetShaderParameter("dirt", 0.6f);
        look.SetShaderParameter("scrap", 0.022f + ((float)random.NextDouble() * 0.028f));
        var remnant = new Node3D { Name = "Remnant" };
        remnant.AddChild(new MeshInstance3D { Mesh = Sheet(size, random, 0f), MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        remnant.AddChild(Pin(random));
        return remnant;
    }

    private void Build(PaperPress press)
    {
        var random = new Random(Text.Seed);
        // Une quête urgente se repère du fond de la salle : papier rougi.
        Color sheet = Text.Urgent ? new Color(0.93f, 0.62f, 0.50f) : SheetColor(Text.Seed);
        _look = Look(_size, sheet, Text.Seed, WearOf(Text));
        _look.SetShaderParameter("dirt", Text.Dirt);
        _look.SetShaderParameter("blood", Text.Blood);
        _look.SetShaderParameter("dim", Text.Doable || Text.IsAd ? 1f : 0.62f);
        _look.SetShaderParameter("scrap", Text.IsAd ? 0.02f : 0.034f + ((float)random.NextDouble() * 0.014f));
        _look.SetShaderParameter("pin", new Vector2(0.5f, PinInset / _size.Y));
        _sheet = new MeshInstance3D { Name = "Sheet", Mesh = Sheet(_size, random, 1f), MaterialOverride = _look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_sheet);
        var shade = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/soft_shadow.gdshader") };
        _shadow = new MeshInstance3D { Name = "Shadow", Mesh = new QuadMesh { Size = _size * 1.14f }, MaterialOverride = shade, Position = Middle + new Vector3(0.006f, -0.014f, -0.0012f) };
        AddChild(_shadow);
        _pin = Pin(random);
        AddChild(_pin);
        if (!Text.IsAd)
        {
            Seal(press.HandOf(Text.Hand), random);
        }

        Ink(press);
    }

    private async void Ink(PaperPress press)
    {
        if (await press.Print(Text) is { } words && IsInstanceValid(this))
        {
            _look.SetShaderParameter("ink", words);
        }
    }

    private static ShaderMaterial Look(Vector2 size, Color sheet, int seed, float wear)
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/paper.gdshader") };
        look.SetShaderParameter("size", size);
        look.SetShaderParameter("base", sheet);
        look.SetShaderParameter("seed", Mathf.PosMod(seed * 0.618f, 37f));
        look.SetShaderParameter("wear", wear);
        look.SetShaderParameter("pin", new Vector2(0.5f, PinInset / size.Y));
        return look;
    }

    /// <summary>Punaise de laiton, de fer, ou à tête de cire.</summary>
    private static MeshInstance3D Pin(Random random) => new()
    {
        Name = "Pin",
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        Mesh = new SphereMesh { Radius = 0.0115f, Height = 0.013f, RadialSegments = 9, Rings = 3 },
        RotationDegrees = new Vector3(90f + random.Next(-14, 15), 0f, random.Next(-14, 15)),
        Position = new Vector3(0f, 0f, 0.006f),
        MaterialOverride = new StandardMaterial3D { AlbedoColor = Pins[random.Next(Pins.Length)], Metallic = 0.55f, Roughness = 0.38f },
    };

    /// <summary>Sceau de cire : la couleur et la lettre du rang se lisent de loin.</summary>
    private void Seal(Font font, Random random)
    {
        Color wax = RankColor(Text.Rank) * (Text.Doable ? 1f : 0.6f);
        // Près de la prime ; plus haut si quelqu'un a écrit en bas.
        var at = new Vector3((_size.X * 0.5f) - 0.045f, PinInset - _size.Y + (Text.Note.Length > 0 ? 0.118f : 0.060f), 0.007f);
        _sheet.AddChild(new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.031f, Height = 0.008f, RadialSegments = 9, Rings = 1 },
            Position = at,
            Basis = new Basis(Vector3.Right, Mathf.Pi * 0.5f) * new Basis(Vector3.Up, random.Next(0, 60) * 0.0175f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = wax, Roughness = 0.35f },
        });
        _sheet.AddChild(new Label3D
        {
            Text = Text.Rank.ToString(),
            Font = font,
            FontSize = 76,
            PixelSize = 0.0005f,
            Modulate = new Color(1f, 0.95f, 0.85f) * (Text.Doable ? 1f : 0.7f),
            OutlineSize = 6,
            OutlineModulate = wax.Darkened(0.55f),
            Position = at + new Vector3(0f, 0f, 0.006f),
            RenderPriority = 2,
        });
    }

    /// <summary>Feuille souple : un coin qui rebique, un pli qui n'a jamais voulu s'aplatir, des ondulations.</summary>
    private static ArrayMesh Sheet(Vector2 size, Random random, float relief)
    {
        const int columns = 10;
        const int rows = 14;
        float left = (0.05f + ((float)random.NextDouble() * 0.20f)) * relief;
        float right = (float)random.NextDouble() * 0.05f * relief;
        float fold = (0.004f + ((float)random.NextDouble() * 0.007f)) * relief;
        float phase = (float)random.NextDouble() * 6f;
        Vector3 At(int x, int y)
        {
            float u = x / (float)columns;
            float v = y / (float)rows;
            float a = Mathf.Max(0f, v - u - 0.42f);
            float b = Mathf.Max(0f, v + u - 1.42f);
            float curl = (left * a * a) + (right * b * b);
            float ridge = fold * Mathf.Exp(-Mathf.Abs(v - 0.5f) * 14f);
            float wave = 0.0016f * relief * (1f + Mathf.Sin((u * 5f) + phase)) * v;
            return new Vector3((u - 0.5f) * size.X, PinInset - (v * size.Y), curl + ridge + wave);
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int y = 0; y <= rows; y++)
        {
            for (int x = 0; x <= columns; x++)
            {
                tool.SetUV(new Vector2(x / (float)columns, y / (float)rows));
                tool.AddVertex(At(x, y));
            }
        }

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int i = (y * (columns + 1)) + x;
                foreach (int k in new[] { i, i + 1, i + columns + 2, i, i + columns + 2, i + columns + 1 })
                {
                    tool.AddIndex(k);
                }
            }
        }

        tool.GenerateNormals();
        return tool.Commit();
    }

    /// <summary>Le point du tableau est-il sur la feuille ? Renvoie l'écart au centre (1 : au bord), ou <c>null</c>.</summary>
    public float? Covers(Vector3 point, float margin)
    {
        Vector3 at = (new Transform3D(new Basis(Vector3.Back, Lean).Scaled(Scale), Rest).AffineInverse() * (point with { Z = Rest.Z })) - Middle;
        float gap = Mathf.Max(Mathf.Abs(at.X) / ((_size.X * 0.5f) + margin), Mathf.Abs(at.Y) / ((_size.Y * 0.5f) + margin));
        return gap <= 1f ? gap : null;
    }

    /// <summary>On l'a frôlé : il se balance au bout de sa punaise.</summary>
    public void Brush(float push) => _swingSpeed += push;

    /// <summary>La main prend le papier en charge (sans le détacher).</summary>
    public void Grab()
    {
        Loose = true;
        Hovered = false;
        _shadow.Visible = false;
    }

    /// <summary>Le papier pend plus ou moins au bout des doigts (0 à 1).</summary>
    public void Bend(float limp) => _look.SetShaderParameter("limp", limp);

    /// <summary>Pose le papier au tableau et le lâche.</summary>
    public void Fix()
    {
        Loose = false;
        _shadow.Visible = true;
        Bend(0f);
        Brush(1.2f);
    }

    /// <summary>
    /// Le papier cède : la punaise et un bout irrégulier restent au tableau, il manque ce même bout à la feuille.
    /// </summary>
    /// <returns>Ce qui reste au mur, à accrocher au tableau.</returns>
    public Node3D Tear()
    {
        Grab();
        var left = new Node3D { Name = "Scrap", Transform = new Transform3D(new Basis(Vector3.Back, Lean).Scaled(Scale), Rest) };
        var look = (ShaderMaterial)_look.Duplicate();
        look.SetShaderParameter("piece", 2);
        look.SetShaderParameter("limp", 0f);
        left.AddChild(new MeshInstance3D { Mesh = _sheet.Mesh, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        RemoveChild(_pin);
        left.AddChild(_pin);
        _look.SetShaderParameter("piece", 1);
        return left;
    }

    public override void _Process(double delta)
    {
        if (Loose)
        {
            return;
        }

        float dt = Mathf.Min((float)delta, 0.05f);
        // Pendule amorti : il revient à sa place en deux ou trois balancements.
        _swingSpeed += ((-60f * _swing) - (3.2f * _swingSpeed)) * dt;
        _swing += _swingSpeed * dt;
        _lift = Mathf.Lerp(_lift, Hovered ? 1f : 0f, 1f - Mathf.Exp(-12f * dt));
        // Regardé, il passe devant ses voisins et se redresse un peu.
        Position = Rest + new Vector3(0f, 0f, _lift * 0.085f);
        Rotation = new Vector3(-_lift * 0.05f, 0f, Mathf.Lerp(Lean, Lean * 0.45f, _lift) + _swing);
    }
}
