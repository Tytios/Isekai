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
/// pure (<see cref="TownNavigator"/>, <see cref="TownInteractions"/>) ; ici, on lit les entrées,
/// on anime le héros et on affiche l'invite. Ce qu'on fait d'une interaction (ouvrir la guilde,
/// parler…) appartient au monde : on le lui signale par <see cref="Interacted"/>.
/// </para>
/// </remarks>
public partial class HamletView : Node3D
{
    /// <summary>Un clic à moins de cette distance d'une interaction y mène, puis la déclenche.</summary>
    private const float ClickSnap = 1.8f;

    private readonly List<TownInteraction> _fixed = new();
    private readonly List<Vec2> _path = new();
    private UnitView _hero = null!;
    private TacticalCamera _rig = null!;
    private Camera3D _camera = null!;
    private float _walkSpeed = 4f;
    private TownInteraction? _pending;
    private bool _visiting;
    private TownInteraction? _offered;
    private Label _prompt = null!;

    private readonly Contour _contour = new();

    /// <summary>Le modèle à souligner pour chaque interaction fixe (étal, panneau, enclume…).</summary>
    private readonly Dictionary<TownInteraction, Node3D> _models = new();

    /// <summary>Le modèle d'un habitant, d'après son identifiant.</summary>
    public Func<string, Node3D?> PersonModel { get; set; } = _ => null;

    /// <summary>Le héros a choisi une interaction (touche E, ou arrivée après un clic).</summary>
    public event Action<TownInteraction>? Interacted;

    /// <summary>Vrai quand une fenêtre est ouverte : le héros ne bouge plus.</summary>
    public Func<bool> IsPaused { get; set; } = () => false;

    /// <summary>Allure du héros (fatigue, sprint).</summary>
    public void SetWalkSpeed(float speed) => _walkSpeed = speed;

    /// <summary>Interactions mobiles, recalculées à chaque image (habitants présents).</summary>
    public Func<IEnumerable<TownInteraction>> People { get; set; } = Enumerable.Empty<TownInteraction>;

    public TownNavigator Navigator { get; private set; } = null!;

    public override void _Ready()
    {
        AddChild(VillagePaving.Build(seed: 7));
        Navigator = new TownNavigator(new Vec2(-Bounds - 2f, -Bounds - 2f), new Vec2(Bounds + 2f, Bounds + 2f), CollectObstacles(), agentRadius: 0.45f, cellSize: 0.3f);

        foreach (Node3D marker in GetNode("Interactions").GetChildren().OfType<Node3D>())
        {
            string kind = marker.GetMeta("kind", "menu").AsString();
            var interaction = new TownInteraction(
                kind == "menu" ? marker.GetMeta("tab", 0).AsInt32().ToString(System.Globalization.CultureInfo.InvariantCulture) : marker.Name.ToString(),
                kind == "leave" ? TownInteractionKind.Leave : TownInteractionKind.OpenMenu,
                marker.GetMeta("prompt", marker.Name.ToString()).AsString(),
                Flat(marker.Position),
                2.2f);
            _fixed.Add(interaction);
            if (GetNode("Buildings").GetChildren().OfType<Node3D>().MinBy(b => b.Position.DistanceTo(marker.Position)) is { } model)
            {
                _models[interaction] = model;
            }
        }

        FadeNearCamera();
        BuildPrompt();
    }

    /// <summary>Un mur ou un arbre collé à la caméra se dissout : on ne regarde jamais l'intérieur d'un modèle.</summary>
    private void FadeNearCamera()
    {
        foreach (MeshInstance3D mesh in Descendants(this).OfType<MeshInstance3D>())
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

    /// <summary>Le héros entre dans le hameau, là où il se trouve.</summary>
    public void Enter(UnitView hero, TacticalCamera rig, Camera3D camera, float walkSpeed)
    {
        _hero = hero;
        _rig = rig;
        _camera = camera;
        _walkSpeed = walkSpeed;
        _path.Clear();
        _pending = null;
        _visiting = true;
    }

    /// <summary>Le héros quitte le hameau : ses touches et ses clics reviennent au monde.</summary>
    public void Leave()
    {
        _visiting = false;
        _path.Clear();
        _pending = null;
        _offered = null;
        _prompt.Visible = false;
        _contour.Clear();
        _rig.InteractKeyTaken = false;
    }

    /// <summary>Le héros continue sur sa lancée jusqu'au bout de l'allée (arrivée par un clic sur le village).</summary>
    public void WalkIn() => GoTo(Flat(GetNode<Node3D>("HeroStart").Position));

    private void GoTo(Vec2 goal)
    {
        _path.Clear();
        if (Navigator.FindPath(HeroGround, goal) is { } path)
        {
            _path.AddRange(path);
        }
    }

    /// <summary>Position (dans le monde) d'un lieu des habitants ; « home » : la porte de la maison n°.</summary>
    public Vector3 PlacePosition(string place, int homeIndex)
    {
        string name = place == "home" ? $"home_{(homeIndex % 3) + 1}" : place;
        Node3D? marker = GetNode("Places").GetNodeOrNull<Node3D>(name) ?? GetNode("Places").GetNodeOrNull<Node3D>("square");
        return ToGlobal(marker!.Position);
    }

    /// <summary>Chemin à pied entre deux points du monde (pour les habitants), arrivée incluse.</summary>
    public IReadOnlyList<Vector3> PathBetween(Vector3 from, Vector3 to)
        => Navigator.FindPath(Flat(ToLocal(from)), Flat(ToLocal(to)))?.Select(p => ToGlobal(new Vector3(p.X, 0f, p.Y))).ToList()
            ?? new List<Vector3> { to };

    /// <summary>Position au sol (repère du hameau) d'un nœud du monde.</summary>
    public Vec2 GroundOf(Node3D node) => Flat(ToLocal(node.GlobalPosition));

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_visiting || IsPaused())
        {
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Interact) && _offered is { } offered)
        {
            Interacted?.Invoke(offered);
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && PickGround() is { } point)
        {
            // Clic près d'une interaction : on y va, puis on la déclenche en arrivant.
            _pending = AllInteractions()
                .Where(i => Vec2.Distance(i.Position, point) <= ClickSnap)
                .OrderBy(i => Vec2.Distance(i.Position, point))
                .FirstOrDefault();
            GoTo(_pending?.Position ?? point);

            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!_visiting)
        {
            return;
        }

        if (IsPaused())
        {
            _prompt.Visible = false;
            _contour.Clear();
            return;
        }

        if (!MoveWithKeyboard((float)delta))
        {
            FollowPath((float)delta);
        }

        _offered = TownInteractions.Nearest(HeroGround, AllInteractions());
        _prompt.Visible = _offered is not null;
        _rig.InteractKeyTaken = _offered is not null;
        if (_offered is not null)
        {
            _prompt.Text = $"{InputActions.KeyOf(InputActions.Interact)} : {_offered.Prompt.ToUpperInvariant()}";
        }

        RefreshContours();
    }

    /// <summary>Trait fin sur ce qui est proche, épais sur ce que la touche « interagir » ouvrira.</summary>
    private void RefreshContours()
    {
        var wanted = new Dictionary<Node3D, (ContourKind Kind, bool Strong)>();
        foreach (TownInteraction near in AllInteractions().Where(i => Vec2.Distance(HeroGround, i.Position) <= 7f).OrderBy(i => i == _offered))
        {
            if ((near.Kind == TownInteractionKind.Talk ? PersonModel(near.Id) : _models.GetValueOrDefault(near)) is { } model)
            {
                wanted[model] = (ContourKind.Use, near == _offered);
            }
        }

        _contour.Show(wanted);
    }

    private Vec2 HeroGround => GroundOf(_hero);

    private IEnumerable<TownInteraction> AllInteractions() => _fixed.Concat(People());

    private bool MoveWithKeyboard(float delta)
    {
        Vector2 input = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack);
        if (input == Vector2.Zero || !Game.Instance.Settings.KeyboardMovement)
        {
            return false;
        }

        // Le clavier reprend la main sur un clic en cours.
        _path.Clear();
        _pending = null;
        Vector3 direction = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, _rig.Yaw);
        // Le hameau est tourné vers son chemin : le pas se calcule dans son repère à lui.
        Vector3 inside = GlobalBasis.Inverse() * direction;
        Vec2 step = new Vec2(inside.X, inside.Z) * _walkSpeed * delta;
        Vec2 from = HeroGround;
        Vec2 to = Navigator.Slide(from, step);
        if (to != from)
        {
            _hero.FaceTowards(_hero.GlobalPosition + direction);
            _hero.GlobalPosition = ToGlobal(new Vector3(to.X, 0f, to.Y));
        }

        return true;
    }

    private void FollowPath(float delta)
    {
        if (_path.Count == 0)
        {
            return;
        }

        Vec2 at = HeroGround;
        Vec2 next = _path[0];
        float travel = _walkSpeed * delta;
        Vec2 to = Vec2.Distance(at, next) <= travel ? next : at + (Vec2.Normalize(next - at) * travel);
        if (Vec2.Distance(at, next) <= travel)
        {
            _path.RemoveAt(0);
        }

        _hero.FaceTowards(ToGlobal(new Vector3(next.X, 0f, next.Y)));
        _hero.GlobalPosition = ToGlobal(new Vector3(to.X, 0f, to.Y));

        if (_path.Count == 0)
        {
            if (_pending is { } pending && Vec2.Distance(HeroGround, pending.Position) <= pending.Reach + 0.5f)
            {
                _pending = null;
                Interacted?.Invoke(pending);
            }
        }
    }

    /// <summary>Point du sol sous la souris (repère du hameau), s'il y en a un.</summary>
    private Vec2? PickGround()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        Vector3 origin = _camera.ProjectRayOrigin(mouse);
        Vector3 normal = _camera.ProjectRayNormal(mouse);
        if (Mathf.Abs(normal.Y) < 1e-4f)
        {
            return null;
        }

        float t = (GlobalPosition.Y - origin.Y) / normal.Y;
        return t > 0 ? Flat(ToLocal(origin + (normal * t))) : null;
    }

    /// <summary>Emprise au sol des modèles rangés dans les groupes d'obstacles (repère du hameau).</summary>
    private List<TownObstacle> CollectObstacles()
    {
        var obstacles = new List<TownObstacle>();
        foreach (Node3D node in GetNode("Buildings").GetChildren().OfType<Node3D>())
        {
            if (LocalBounds(node) is { Size.Y: > 4f } tall && node.IsInGroup("obstacle"))
            {
                _buildings.Add(tall.Grow(0.4f));
            }
        }

        foreach ((string group, Func<Aabb, TownObstacle> shape) in new (string, Func<Aabb, TownObstacle>)[]
        {
            // Bâtiments : on rogne un peu l'emprise (avancées de toit, marches) pour longer les murs.
            ("obstacle", box => TownObstacle.Box(new Vec2(box.Position.X, box.Position.Z) + (new Vec2(box.Size.X, box.Size.Z) * 0.06f), new Vec2(box.End.X, box.End.Z) - (new Vec2(box.Size.X, box.Size.Z) * 0.06f))),
            ("obstacle_round", box => TownObstacle.Circle(Flat(box.GetCenter()), Mathf.Min(box.Size.X, box.Size.Z) * 0.45f)),
            // Arbres : seul le tronc gêne (le feuillage passe au-dessus de la tête).
            ("obstacle_tree", box => TownObstacle.Circle(Flat(box.GetCenter()), Mathf.Max(box.Size.X, box.Size.Z) * 0.12f)),
        })
        {
            foreach (Node3D node in GetTree().GetNodesInGroup(group).OfType<Node3D>().Where(IsAncestorOf))
            {
                if (LocalBounds(node) is { } bounds)
                {
                    obstacles.Add(shape(bounds));
                }
            }
        }

        // Les mâts des lampes.
        obstacles.AddRange(GetNode("Lamps").GetChildren().OfType<Node3D>().Select(l => TownObstacle.Circle(Flat(l.Position), 0.2f)));
        return obstacles;
    }

    private Aabb? LocalBounds(Node3D root)
    {
        Aabb? total = null;
        Transform3D toLocal = GlobalTransform.AffineInverse();
        foreach (VisualInstance3D visual in Descendants(root).OfType<VisualInstance3D>())
        {
            Aabb box = toLocal * visual.GlobalTransform * visual.GetAabb();
            total = total is { } t ? t.Merge(box) : box;
        }

        return total;
    }

    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            yield return child;
            foreach (Node grandChild in Descendants(child))
            {
                yield return grandChild;
            }
        }
    }

    private void BuildPrompt()
    {
        var layer = new CanvasLayer { Name = "Prompt", Layer = 5 };
        AddChild(layer);
        _prompt = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -120f,
            OffsetBottom = -80f,
            Visible = false,
        };
        _prompt.AddThemeFontSizeOverride("font_size", 26);
        _prompt.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        _prompt.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.04f, 0.07f));
        _prompt.AddThemeConstantOverride("outline_size", 10);
        layer.AddChild(_prompt);
    }

    private static Vec2 Flat(Vector3 point) => new(point.X, point.Z);
}
