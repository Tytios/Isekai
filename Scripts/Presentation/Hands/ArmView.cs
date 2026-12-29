using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Data;

namespace Isekai.Presentation.Hands;

/// <summary>Pose des doigts ; le nom est celui de l'animation du modèle.</summary>
public enum HandPose
{
    Repos,
    Montre,
    Pince,
    Poing,

    /// <summary>La main serre un manche posé en travers de la paume.</summary>
    Manche,

    /// <summary>La même, le manche incliné de 30° : un outil qui frappe.</summary>
    Marteau,
    Plat,
    Feuille,
}

/// <summary>Traces visibles sur une main.</summary>
/// <param name="Scars">Cicatrices (0 à 3).</param>
/// <param name="Soot">Suie (0 à 1).</param>
/// <param name="Bandaged">Main bandée.</param>
public readonly record struct HandWear(int Scars, float Soot, bool Bandaged);

/// <summary>
/// Un bras entier vu à la première personne : main articulée, avant-bras, bras. On dit où va la main ;
/// le coude se place tout seul et l'épaule, hors de vue, suit s'il le faut. Rien ne flotte.
/// </summary>
/// <remarks>
/// <para>
/// Les positions sont dans le repère du parent. La main a les doigts vers +Y et le dos vers +Z ; une
/// main gauche est une main droite dans un miroir.
/// </para>
/// <para>
/// Le coude vient de la loi des cosinus : connaissant l'épaule, le poignet et les deux longueurs, il
/// est sur un cercle ; on prend le point du cercle le plus proche de <see cref="Pole"/>.
/// </para>
/// </remarks>
public partial class ArmView : Node3D
{
    private const float ForeLength = 0.27f;
    private const float UpperLength = 0.32f;

    /// <summary>Bout de l'index dans la pose « Montre », et point de pincement dans la pose « Pince ».</summary>
    public static readonly Vector3 IndexTip = new(-0.043f, 0.180f, -0.015f);
    public static readonly Vector3 PinchPoint = new(-0.012f, 0.082f, -0.083f);

    /// <summary>Dans la pose « Feuille », un point de la feuille, entre le pouce et les doigts.</summary>
    public static readonly Vector3 SheetPoint = new(0f, 0.130f, -0.0205f);

    /// <summary>Centre du poing fermé : ce qu'on y tient passe par là.</summary>
    public static readonly Vector3 GripPoint = new(-0.004f, 0.078f, -0.040f);

    /// <summary>Axe du manche dans les poses « Manche » et « Marteau ».</summary>
    public static readonly Vector3 HandlePoint = new(-0.004f, 0.072f, -0.036f);
    public static readonly Vector3 ToolPoint = new(-0.004f, 0.080f, -0.040f);

    private Node3D _hand = null!;
    private Node3D _fore = null!;
    private Node3D _upper = null!;
    private AnimationPlayer? _fingers;
    private ShaderMaterial? _skin;
    private HandPose _pose = HandPose.Repos;
    private float _size = 1f;
    private float _mirror = 1f;

    /// <summary>Main gauche.</summary>
    public bool IsLeft => _mirror < 0f;

    /// <summary>De quel côté part le coude : vers le bas et vers l'extérieur.</summary>
    public Vector3 Pole { get; set; } = Vector3.Down;

    /// <param name="data">Modèles.</param>
    /// <param name="left">Main gauche.</param>
    /// <param name="size">Échelle.</param>
    /// <param name="stranger">Le bras d'un autre : manche, peau et cuir tirés au sort.</param>
    public static ArmView Create(HandsResource data, bool left, float size, Random? stranger = null)
    {
        var arm = new ArmView { Name = left ? "LeftArm" : "RightArm", _size = size, _mirror = left ? -1f : 1f };
        arm.Build(data, stranger);
        return arm;
    }

    private void Build(HandsResource data, Random? stranger)
    {
        _hand = data.Hand.Instantiate<Node3D>();
        _fore = data.Forearms[stranger?.Next(data.Forearms.Count) ?? 0].Instantiate<Node3D>();
        _upper = data.UpperArm.Instantiate<Node3D>();
        var colors = new Dictionary<string, Color>();
        if (stranger is not null)
        {
            Color sleeve = data.Sleeves[stranger.Next(data.Sleeves.Length)];
            colors["manche"] = sleeve;
            colors["manche_ombre"] = sleeve.Darkened(0.28f);
            colors["peau"] = data.Skins[stranger.Next(data.Skins.Length)];
            colors["ongle"] = colors["peau"].Lightened(0.12f);
        }

        foreach (Node3D part in new[] { _hand, _fore, _upper })
        {
            AddChild(part);
            foreach (MeshInstance3D mesh in part.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                // Une peau déformée par ses os sort vite de sa boîte d'origine.
                mesh.ExtraCullMargin = 0.5f;
                for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                {
                    if (mesh.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D material)
                    {
                        continue;
                    }

                    Color color = colors.GetValueOrDefault(material.ResourceName, material.AlbedoColor);
                    if (material.ResourceName == "peau")
                    {
                        _skin ??= Skin(data, color);
                        mesh.SetSurfaceOverrideMaterial(i, _skin);
                    }
                    else if (color != material.AlbedoColor || (_mirror < 0f && material.CullMode == BaseMaterial3D.CullModeEnum.Disabled))
                    {
                        // Le bras gauche est le droit en miroir : visible des deux côtés, une matière y serait éclairée à l'envers.
                        var dyed = (StandardMaterial3D)material.Duplicate();
                        dyed.CullMode = BaseMaterial3D.CullModeEnum.Back;
                        dyed.AlbedoColor = color;
                        mesh.SetSurfaceOverrideMaterial(i, dyed);
                    }
                }
            }
        }

        _fingers = _hand.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>().FirstOrDefault();
        _fingers?.Play(nameof(HandPose.Repos));
        Wear(stranger is null ? default : new HandWear(stranger.Next(0, 3), stranger.Next(0, 4) == 0 ? 0.6f : 0f, stranger.Next(0, 6) == 0));
    }

    private static ShaderMaterial Skin(HandsResource data, Color color)
    {
        var skin = new ShaderMaterial { Shader = data.SkinShader };
        skin.SetShaderParameter("albedo", color);
        return skin;
    }

    /// <summary>Cicatrices, suie, bandage.</summary>
    public void Wear(HandWear wear)
    {
        for (int i = 1; i <= 3; i++)
        {
            Show($"cicatrice_{i}", wear.Scars >= i);
        }

        Show("bandage", wear.Bandaged);
        _skin?.SetShaderParameter("soot", wear.Soot);
    }

    private void Show(string part, bool visible)
    {
        if (_hand.FindChild(part, true, false) is Node3D node)
        {
            node.Visible = visible;
        }
    }

    /// <summary>Change la pose des doigts, en douceur.</summary>
    public void Pose(HandPose pose, double seconds = 0.16)
    {
        if (pose != _pose)
        {
            _pose = pose;
            _fingers?.Play(pose.ToString(), seconds);
        }
    }

    /// <summary>
    /// Amène un point de la main (bout de l'index, pincement…) à un endroit.
    /// </summary>
    /// <param name="target">Où.</param>
    /// <param name="point">Quel point de la main (<see cref="IndexTip"/>, <see cref="PinchPoint"/>…).</param>
    /// <param name="fingers">Direction des doigts.</param>
    /// <param name="back">Direction du dos de la main.</param>
    /// <param name="shoulder">Épaule.</param>
    public void Reach(Vector3 target, Vector3 point, Vector3 fingers, Vector3 back, Vector3 shoulder)
    {
        Vector3 y = fingers.Normalized();
        Vector3 z = (back - (y * back.Dot(y))).Normalized();
        var hand = new Basis(y.Cross(z), y, z);
        Vector3 wrist = target - (hand * (point * new Vector3(_mirror, 1f, 1f) * _size));
        Vector3 to = wrist - shoulder;
        float reach = (ForeLength + UpperLength) * _size;
        float distance = to.Length();
        if (distance > reach * 0.985f)
        {
            // Trop loin : c'est le corps qui se penche, pas le bras qui s'allonge.
            distance = reach * 0.985f;
            shoulder = wrist - (to.Normalized() * distance);
        }

        Vector3 along = (wrist - shoulder).Normalized();
        float a = UpperLength * _size;
        float b = ForeLength * _size;
        float foot = Mathf.Clamp(((a * a) - (b * b) + (distance * distance)) / (2f * Mathf.Max(distance, 0.01f)), -a, a);
        float height = Mathf.Sqrt(Mathf.Max(0f, (a * a) - (foot * foot)));
        Vector3 side = (Pole - (along * Pole.Dot(along))).Normalized();
        Vector3 elbow = shoulder + (along * foot) + (side * height);

        _hand.Transform = Part(hand, wrist);
        _fore.Transform = Part(Along(wrist - elbow, z), wrist);
        _upper.Transform = Part(Along(elbow - shoulder, z), elbow);
    }

    /// <summary>Accroche un objet à la main (outil).</summary>
    public void Hold(Node3D thing, Vector3 at, Vector3 rotationDegrees)
    {
        _hand.AddChild(thing);
        thing.Position = at;
        thing.RotationDegrees = rotationDegrees;
    }

    /// <summary>Repère de la main (doigts vers +Y), pour y placer ce qu'elle tient.</summary>
    public Transform3D HandTransform => _hand.Transform;

    private Transform3D Part(Basis basis, Vector3 at) => new(basis.ScaledLocal(new Vector3(_mirror * _size, _size, _size)), at);

    private static Basis Along(Vector3 way, Vector3 back)
    {
        Vector3 y = way.Normalized();
        Vector3 z = (back - (y * back.Dot(y))).Normalized();
        return new Basis(y.Cross(z), y, z);
    }
}
