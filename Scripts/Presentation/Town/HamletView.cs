using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.Town;

/// <summary>
/// Un hameau visitable (notes de conception §11.1), posé dans le monde : on y entre à pied, sans
/// chargement, on s'y promène librement et on y parle aux habitants (« E : parler »).
/// </summary>
/// <remarks>
/// <para>
/// L'agencement vient de la scène (<c>Scenes/Town/Hamlet.tscn</c>) : bâtiments et décor, lieux des
/// habitants (nœuds sous <c>Places</c>), interactions (marqueurs sous <c>Interactions</c>, avec
/// leurs métadonnées <c>kind</c>, <c>tab</c>, <c>prompt</c>). Les obstacles se déduisent tout
/// seuls de l'emprise des modèles, selon leur groupe :
/// <c>obstacle</c> (rectangle), <c>obstacle_round</c> (disque), <c>obstacle_tree</c> (le tronc seul).
/// </para>
/// <para>
/// La marche (clavier ou clic au sol) et le choix de l'interaction proposée sont de la logique
/// pure (<see cref="TownNavigator"/>, <see cref="TownInteractions"/>) ;
/// <see cref="TownWalker"/> lit les entrées, anime le héros et affiche l'invite. Ce qu'on fait d'une interaction (ouvrir la guilde,
/// parler…) appartient au monde : on le lui signale par <see cref="TownWalker.Interacted"/>.
/// </para>
/// </remarks>
public partial class HamletView : Node3D
{
    /// <summary>La marche du héros et ses interactions, communes à tous les lieux habités.</summary>
    public TownWalker Walker { get; } = new() { Name = "Walker" };

    public TownNavigator Navigator { get; private set; } = null!;

    /// <summary>Sa voirie, à donner avant de poser le village dans le monde.</summary>
    public VillagePlan Plan { get; set; } = VillagePlan.Of(VillageLayout.Crossroads);

    public override void _Ready()
    {
        if (Plan.IsPaved)
        {
            AddChild(VillagePaving.Build(seed: 7));
        }

        Navigator = new TownNavigator(new Vec2(-Bounds - 2f, -Bounds - 2f), new Vec2(Bounds + 2f, Bounds + 2f), TownLayout.Obstacles(this, GetNode("Lamps")), agentRadius: 0.45f, cellSize: 0.3f);

        foreach (Node3D node in GetNode("Buildings").GetChildren().OfType<Node3D>())
        {
            if (node.IsInGroup("obstacle") && TownLayout.Bounds(this, node) is { Size.Y: > 4f } tall)
            {
                _buildings.Add(tall.Grow(0.4f));
            }
        }

        Walker.SetUp(this, Navigator, TownLayout.Interactions(this, GetNode("Buildings")));
        AddChild(Walker);
        FadeNearCamera();
    }

    /// <summary>Un mur ou un arbre collé à la caméra se dissout : on ne regarde jamais l'intérieur d'un modèle.</summary>
    private void FadeNearCamera()
    {
        foreach (MeshInstance3D mesh in FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            for (int i = 0; i < (mesh.Mesh?.GetSurfaceCount() ?? 0); i++)
            {
                if (mesh.Mesh!.SurfaceGetMaterial(i) is BaseMaterial3D material)
                {
                    material.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
                    material.DistanceFadeMinDistance = 2f;
                    material.DistanceFadeMaxDistance = 6f;
                }
            }
        }
    }

    /// <summary>
    /// Allume le hameau : lampadaires et torches aux marqueurs de <c>Lamps</c>, fenêtres et lanternes
    /// des bâtiments. L'ambiance du monde les règle ensuite selon l'heure.
    /// </summary>
    public void SetUpLamps(Atmosphere atmosphere)
    {
        int seed = 0;
        foreach (Node3D marker in GetNode("Lamps").GetChildren().OfType<Node3D>())
        {
            LampView lamp = LampView.Create(Enum.Parse<LampKind>(marker.GetMeta("kind").AsString()), seed++);
            marker.AddChild(lamp);
            atmosphere.AddLamp(lamp);
        }

        atmosphere.AdoptWindows(GetNode("Buildings"));
    }

    /// <summary>Demi-côté du terrain du hameau : au-delà, le héros est de retour dans la nature.</summary>
    private const float Bounds = 27f;

    /// <summary>Le point du monde est-il dans le hameau ? (une marge évite d'entrer et de sortir sans cesse)</summary>
    public bool Holds(Vector3 world, float margin = 0f)
    {
        Vec2 at = Flat(ToLocal(world));
        return Mathf.Max(Mathf.Abs(at.X), Mathf.Abs(at.Y)) < Bounds - margin;
    }

    /// <summary>Le point du monde est-il hors des bâtiments, des étals et des troncs ?</summary>
    public bool IsClear(Vector3 world, float radius = 0f)
    {
        Vec2 at = Flat(ToLocal(world));
        return Navigator.Obstacles.All(o => o.Distance(at) > radius);
    }

    /// <summary>Le porche, vu de l'extérieur (position dans le monde).</summary>
    public Vector3 GatePosition => ToGlobal(new Vector3(0f, 0f, Bounds + 1f));

    /// <summary>Un bâtiment occupe-t-il ce point, à cette hauteur ? (bras de la caméra)</summary>
    public bool InsideBuilding(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return _buildings.Any(b => b.HasPoint(at));
    }

    private readonly List<Aabb> _buildings = new();

    /// <summary>Le héros continue sur sa lancée jusqu'au bout de l'allée (arrivée par un clic sur le village).</summary>
    public void WalkIn() => Walker.GoTo(Flat(GetNode<Node3D>("HeroStart").Position));

    /// <summary>Position (dans le monde) d'un lieu des habitants ; « home » : la porte de la maison n°.</summary>
    public Vector3 PlacePosition(string place, int homeIndex)
    {
        string name = place == "home" ? $"home_{(homeIndex % 3) + 1}" : place;
        Node3D? marker = GetNode("Places").GetNodeOrNull<Node3D>(name) ?? GetNode("Places").GetNodeOrNull<Node3D>("square");
        return ToGlobal(marker!.Position);
    }

    /// <summary>
    /// Direction (dans le monde) où regarder en ce lieu, si le marqueur la fixe (métadonnée <c>yaw</c>, en degrés ;
    /// 0 : vers la route). Un tel lieu est un poste précis, tenu par une seule personne.
    /// </summary>
    public Vector3? FacingAt(string place)
        => GetNode("Places").GetNodeOrNull<Node3D>(place) is { } marker && marker.HasMeta("yaw")
            ? GlobalBasis * Vector3.Back.Rotated(Vector3.Up, Mathf.DegToRad(marker.GetMeta("yaw").AsSingle()))
            : null;

    /// <summary>Peut-on aller à pied d'un point du monde à l'autre ?</summary>
    public bool CanReach(Vector3 from, Vector3 to) => Navigator.FindPath(Flat(ToLocal(from)), Flat(ToLocal(to))) is not null;

    /// <summary>Chemin à pied entre deux points du monde (pour les habitants), arrivée incluse.</summary>
    public IReadOnlyList<Vector3> PathBetween(Vector3 from, Vector3 to)
        => Navigator.FindPath(Flat(ToLocal(from)), Flat(ToLocal(to)))?.Select(p => ToGlobal(new Vector3(p.X, 0f, p.Y))).ToList()
            ?? new List<Vector3> { to };

    /// <summary>Position au sol (repère du hameau) d'un nœud du monde.</summary>
    public Vec2 GroundOf(Node3D node) => Flat(ToLocal(node.GlobalPosition));

    private static Vec2 Flat(Vector3 point) => new(point.X, point.Z);
}
