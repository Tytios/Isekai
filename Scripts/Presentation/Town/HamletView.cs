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
/// <c>obstacle</c> (rectangle), <c>obstacle_round</c> (disque), <c>obstacle_tree</c> (le tronc seul), <c>obstacle_wall</c> (muraille de biais).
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
            AddChild(VillagePaving.Build(Plan, seed: 7));
        }

        Survey();
        Walker.SetUp(this, Navigator, TownLayout.Interactions(this, GetNode("Buildings")));
        AddChild(Walker);
        FadeNearCamera();
    }

    /// <summary>Relève les obstacles, et les murs où la caméra n'entre pas.</summary>
    private void Survey()
    {
        var corner = new Vec2(Plan.Edge + 2f);
        Navigator = new TownNavigator(-corner, corner, TownLayout.Obstacles(this, GetNode("Lamps")), agentRadius: 0.45f, cellSize: Plan.WalkCell);
        _buildings.Clear();
        foreach (Node3D node in GetNode("Buildings").GetChildren().Concat(_pieces.Values.SelectMany(p => p.GetChildren())).OfType<Node3D>())
        {
            if (node.IsInGroup("obstacle") && TownLayout.Bounds(this, node) is { Size.Y: > 4f } tall)
            {
                _buildings.Add(tall.Grow(0.4f));
            }
        }
    }

    // ───────────────────────────── Décors qui changent ─────────────────────────────

    /// <summary>Chantiers et décors de fête, par emplacement.</summary>
    private readonly Dictionary<string, Node3D> _pieces = new();

    /// <summary>Le décor posé à cet emplacement (<c>null</c> : rien).</summary>
    public Node3D? PieceAt(string key) => _pieces.GetValueOrDefault(key);

    /// <summary>
    /// Pose un décor à la place de celui qui s'y trouvait (<c>null</c> : l'enlève). Il s'exprime dans le repère du village,
    /// et apporte ses obstacles, ses lieux, ses interactions et ses lampes.
    /// </summary>
    /// <param name="key">Emplacement.</param>
    /// <param name="scene">Décor.</param>
    /// <param name="atmosphere"><c>null</c> : le monde se construit encore, <see cref="SetUpLamps"/> l'allumera avec le reste.</param>
    public void SetPiece(string key, PackedScene? scene, Atmosphere? atmosphere)
    {
        if (_pieces.Remove(key, out Node3D? old))
        {
            RemoveChild(old);
            old.QueueFree();
        }

        if (scene?.Instantiate<Node3D>() is { } piece)
        {
            piece.Name = "Piece_" + key;
            AddChild(piece);
            _pieces[key] = piece;
            FadeNearCamera(piece);
            Cap(piece);
            if (atmosphere is not null)
            {
                Light(piece, atmosphere, _pieces.Count * 5);
                atmosphere.AdoptWindows(piece);
            }
        }

        if (!_dressing)
        {
            Resurvey();
        }
    }

    private bool _dressing;

    /// <summary>Pose plusieurs décors d'un coup : les obstacles ne sont relevés qu'à la fin.</summary>
    public void Dress(Action place)
    {
        var before = new Dictionary<string, Node3D>(_pieces);
        _dressing = true;
        place();
        _dressing = false;
        if (before.Count != _pieces.Count || _pieces.Any(p => before.GetValueOrDefault(p.Key) != p.Value))
        {
            Resurvey();
        }
    }

    private void Resurvey()
    {
        Survey();
        Walker.Refresh(Navigator, _pieces.Values.Where(p => p.HasNode("Interactions")).SelectMany(p => TownLayout.Interactions(p, p)));
    }

    /// <summary>Le marqueur d'un lieu : ceux du village, puis ceux des décors du moment.</summary>
    private Node3D? Marker(string place) => GetNode("Places").GetNodeOrNull<Node3D>(place)
        ?? _pieces.Values.Select(p => p.GetNodeOrNull<Node3D>("Places/" + place)).FirstOrDefault(m => m is not null);

    /// <summary>Le lieu exact d'un habitant : à une fête, chacun a sa place.</summary>
    private string SpotName(string place, int index)
    {
        if (place != FestivalClock.Place)
        {
            return place;
        }

        int seats = FeastSeats;
        return seats == 0 ? "square" : $"feast_{index % seats}";
    }

    /// <summary>Places prévues par le décor de fête (0 : pas de fête).</summary>
    public int FeastSeats => _pieces.Values.Select(p => p.GetNodeOrNull("Places")).Where(p => p is not null).Sum(p => p!.GetChildren().Count(c => c.HasMeta("seat")));

    /// <summary>Un mur ou un arbre collé à la caméra se dissout : on ne regarde jamais l'intérieur d'un modèle.</summary>
    private void FadeNearCamera(Node? root = null)
    {
        foreach (MeshInstance3D mesh in (root ?? this).FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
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

    private Material? _snow;

    /// <summary>Neige sur les toits, les auvents et les murets (<c>null</c> : aucune).</summary>
    public void ShowSnow(Material? snow)
    {
        if (_snow == snow)
        {
            return;
        }

        _snow = snow;
        Cap(GetNode("Buildings"));
        foreach (Node3D piece in _pieces.Values)
        {
            Cap(piece);
        }
    }

    private Material? _veil;

    /// <summary>N'est-il encore qu'une silhouette ?</summary>
    public bool IsVeiled => _veil is not null;

    /// <summary>
    /// Village pas encore découvert : il n'est qu'une silhouette, comme les arbres autour. Sans cela, ses maisons
    /// paraîtraient suspendues dans le ciel, car le sol sous elles ne se voit pas.
    /// </summary>
    public void ShowVeil(Material? veil)
    {
        if (_veil == veil)
        {
            return;
        }

        _veil = veil;
        foreach (GeometryInstance3D part in FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
        {
            part.MaterialOverlay = veil;
        }

        if (veil is null)
        {
            Cap(GetNode("Buildings"));
            _pieces.Values.ToList().ForEach(Cap);
        }
    }

    private void Cap(Node root)
    {
        foreach (MeshInstance3D mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            mesh.MaterialOverlay = _veil ?? _snow;
        }
    }

    /// <summary>
    /// Allume le hameau : lampadaires et torches aux marqueurs de <c>Lamps</c>, fenêtres et lanternes
    /// des bâtiments. L'ambiance du monde les règle ensuite selon l'heure.
    /// </summary>
    public void SetUpLamps(Atmosphere atmosphere)
    {
        Light(this, atmosphere, 0);
        atmosphere.AdoptWindows(GetNode("Buildings"));
        foreach (Node3D piece in _pieces.Values)
        {
            Light(piece, atmosphere, 40);
            atmosphere.AdoptWindows(piece);
        }
    }

    private static void Light(Node3D place, Atmosphere atmosphere, int seed)
    {
        foreach (Node3D marker in place.GetNodeOrNull("Lamps")?.GetChildren().OfType<Node3D>() ?? Enumerable.Empty<Node3D>())
        {
            LampView lamp = LampView.Create(Enum.Parse<LampKind>(marker.GetMeta("kind").AsString()), seed++);
            marker.AddChild(lamp);
            atmosphere.AddLamp(lamp);
        }
    }

    /// <summary>Le point du monde est-il dans le hameau ? (une marge évite d'entrer et de sortir sans cesse)</summary>
    public bool Holds(Vector3 world, float margin = 0f) => Plan.Holds(Flat(ToLocal(world)), margin);

    /// <summary>Le point du monde est-il hors des bâtiments, des étals et des troncs ?</summary>
    public bool IsClear(Vector3 world, float radius = 0f)
    {
        Vec2 at = Flat(ToLocal(world));
        return Navigator.Obstacles.All(o => o.Distance(at) > radius);
    }

    /// <summary>Le porche, vu de l'extérieur (position dans le monde).</summary>
    public Vector3 GatePosition => ToGlobal(new Vector3(0f, 0f, Plan.Edge + 1f));

    /// <summary>D'où sonne la cloche : le beffroi du hameau, l'horloge du château à la capitale (<c>null</c> : ce lieu n'en a pas).</summary>
    public Vector3? BelfryPosition => (GetNodeOrNull<Node3D>("Buildings/Belfry") ?? ClockHand)?.GlobalPosition;

    /// <summary>L'aiguille de l'horloge : une seule au monde, à la capitale.</summary>
    private Node3D? ClockHand => GetNodeOrNull<Node3D>("Buildings/ClockHand");

    /// <summary>Met l'horloge à l'heure : un tour de cadran en douze heures.</summary>
    public void ShowHour(double hour)
    {
        if (ClockHand is { } hand)
        {
            hand.RotationDegrees = hand.RotationDegrees with { Z = (float)(hour % 12 * 30) };
        }
    }

    /// <summary>
    /// Les toits des lieux ouverts (groupe <c>canopy</c>) s'effacent quand le héros est dessous, sinon la caméra ne verrait
    /// que des tuiles.
    /// </summary>
    public void LiftCanopies(Vector3 hero, float delta)
    {
        _canopies ??= GetTree().GetNodesInGroup("canopy").OfType<Node3D>().Where(IsAncestorOf)
            .Select(c => (c, c.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>().ToArray())).ToList();
        foreach ((Node3D roof, GeometryInstance3D[] parts) in _canopies)
        {
            Vector3 away = roof.ToLocal(hero);
            float wanted = new Vector2(away.X, away.Z).Length() < roof.GetMeta("radius", 5f).AsSingle() ? 1f : 0f;
            foreach (GeometryInstance3D part in parts)
            {
                part.Transparency = Mathf.MoveToward(part.Transparency, wanted, delta * 3f);
            }
        }
    }

    private List<(Node3D Roof, GeometryInstance3D[] Parts)>? _canopies;

    /// <summary>Un bâtiment occupe-t-il ce point, à cette hauteur ? (bras de la caméra)</summary>
    public bool InsideBuilding(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return _buildings.Any(b => b.HasPoint(at));
    }

    /// <summary>
    /// Une maison toute proche de la caméra lui cache-t-elle le héros ? Elle s'y dissout en un voile qui couvre l'écran :
    /// mieux vaut passer devant. Plus loin, elle reste entière et le héros s'y voit en silhouette.
    /// </summary>
    public bool Veils(Vector3 camera, Vector3 hero)
    {
        (Vector3 from, Vector3 to) = (ToLocal(camera), ToLocal(hero));
        // Boîtes un peu rentrées : le héros collé à un mur n'est pas dedans.
        return _buildings.Any(b => b.Grow(3f).HasPoint(from) && b.Grow(-0.9f).IntersectsSegment(from, to));
    }

    private readonly List<Aabb> _buildings = new();

    /// <summary>Le héros continue sur sa lancée jusqu'au bout de l'allée (arrivée par un clic sur le village).</summary>
    public void WalkIn() => Walker.GoTo(Flat(GetNode<Node3D>("HeroStart").Position));

    /// <summary>Position (dans le monde) d'un lieu des habitants ; « home » : la porte de la maison n°.</summary>
    public Vector3 PlacePosition(string place, int homeIndex)
    {
        string name = place == "home" ? $"home_{(homeIndex % 3) + 1}" : SpotName(place, homeIndex);
        Node3D? marker = Marker(name) ?? Marker("square");
        return ToGlobal(marker!.Position);
    }

    /// <summary>
    /// Direction (dans le monde) où regarder en ce lieu, si le marqueur la fixe (métadonnée <c>yaw</c>, en degrés ;
    /// 0 : vers la route). Un tel lieu est un poste précis, tenu par une seule personne.
    /// </summary>
    /// <param name="place">Lieu.</param>
    /// <param name="index">Rang de l'habitant (sa place à une fête).</param>
    public Vector3? FacingAt(string place, int index = 0)
        => Marker(SpotName(place, index)) is { } marker && marker.HasMeta("yaw")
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
