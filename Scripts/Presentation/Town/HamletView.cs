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
/// Un hameau visitable (notes de conception §11.1) : scène à part, sans dalles, où le héros se
/// promène librement et interagit avec les lieux et les habitants (« E : parler »).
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
    private bool _walking;
    private TownInteraction? _pending;
    private TownInteraction? _offered;
    private Label _prompt = null!;

    /// <summary>Le héros a choisi une interaction (touche E, ou arrivée après un clic).</summary>
    public event Action<TownInteraction>? Interacted;

    /// <summary>Vrai quand une fenêtre est ouverte : le héros ne bouge plus.</summary>
    public Func<bool> IsPaused { get; set; } = () => false;

    /// <summary>Interactions mobiles, recalculées à chaque image (habitants présents).</summary>
    public Func<IEnumerable<TownInteraction>> People { get; set; } = Enumerable.Empty<TownInteraction>;

    public TownNavigator Navigator { get; private set; } = null!;

    public override void _Ready()
    {
        Navigator = new TownNavigator(new Vec2(-26f, -24f), new Vec2(26f, 23.4f), CollectObstacles(), agentRadius: 0.45f, cellSize: 0.3f);

        foreach (Node3D marker in GetNode("Interactions").GetChildren().OfType<Node3D>())
        {
            string kind = marker.GetMeta("kind", "menu").AsString();
            _fixed.Add(new TownInteraction(
                kind == "menu" ? marker.GetMeta("tab", 0).AsInt32().ToString(System.Globalization.CultureInfo.InvariantCulture) : marker.Name.ToString(),
                kind == "leave" ? TownInteractionKind.Leave : TownInteractionKind.OpenMenu,
                marker.GetMeta("prompt", marker.Name.ToString()).AsString(),
                Flat(marker.Position),
                2.2f));
        }

        BuildPrompt();
    }

    /// <summary>Le héros entre : il apparaît au porche, la caméra le suit de plus près.</summary>
    public void Enter(UnitView hero, TacticalCamera rig, Camera3D camera, float walkSpeed)
    {
        _hero = hero;
        _rig = rig;
        _camera = camera;
        _walkSpeed = walkSpeed;
        _path.Clear();
        _pending = null;
        hero.SnapTo(ToGlobal(GetNode<Node3D>("HeroStart").Position));
        hero.FaceTowards(ToGlobal(Vector3.Zero));
        hero.PlayIdle();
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
        if (IsPaused())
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
            Vec2 goal = _pending?.Position ?? point;
            _path.Clear();
            if (Navigator.FindPath(HeroGround, goal) is { } path)
            {
                _path.AddRange(path);
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (_hero is null)
        {
            return;
        }

        if (IsPaused())
        {
            SetWalking(false);
            _prompt.Visible = false;
            return;
        }

        if (!MoveWithKeyboard((float)delta))
        {
            FollowPath((float)delta);
        }

        _offered = TownInteractions.Nearest(HeroGround, AllInteractions());
        _prompt.Visible = _offered is not null;
        if (_offered is not null)
        {
            _prompt.Text = $"E : {_offered.Prompt.ToUpperInvariant()}";
        }
    }

    private Vec2 HeroGround => GroundOf(_hero);

    private IEnumerable<TownInteraction> AllInteractions() => _fixed.Concat(People());

    private bool MoveWithKeyboard(float delta)
    {
        Vector2 input = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack);
        if (input == Vector2.Zero)
        {
            return false;
        }

        // Le clavier reprend la main sur un clic en cours.
        _path.Clear();
        _pending = null;
        Vector3 direction = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, _rig.Yaw);
        Vec2 step = new Vec2(direction.X, direction.Z) * _walkSpeed * delta;
        Vec2 from = HeroGround;
        Vec2 to = Navigator.Slide(from, step);
        SetWalking(to != from);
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
            SetWalking(false);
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

        SetWalking(true);
        _hero.FaceTowards(ToGlobal(new Vector3(next.X, 0f, next.Y)));
        _hero.GlobalPosition = ToGlobal(new Vector3(to.X, 0f, to.Y));

        if (_path.Count == 0)
        {
            SetWalking(false);
            if (_pending is { } pending && Vec2.Distance(HeroGround, pending.Position) <= pending.Reach + 0.5f)
            {
                _pending = null;
                Interacted?.Invoke(pending);
            }
        }
    }

    private void SetWalking(bool walking)
    {
        if (walking == _walking)
        {
            return;
        }

        _walking = walking;
        if (walking)
        {
            _hero.PlayWalk();
        }
        else
        {
            _hero.PlayIdle();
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
