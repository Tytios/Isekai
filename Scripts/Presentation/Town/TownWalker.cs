using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.UI;
using Isekai.Presentation.World;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.Town;

/// <summary>
/// Le héros à pied dans un lieu habité (hameau, hall de la guilde) : marche au clavier ou au clic,
/// invite « E : … », contour de ce qui est à portée.
/// </summary>
/// <remarks>Le lieu fournit ses obstacles et ses interactions ; le monde décide de ce qu'elles font.</remarks>
public partial class TownWalker : Node
{
    /// <summary>Un clic à moins de cette distance d'une interaction y mène, puis la déclenche.</summary>
    private const float ClickSnap = 1.8f;

    private readonly List<Vec2> _path = new();
    private readonly Contour _contour = new();
    private readonly List<TownInteraction> _fixed = new();

    /// <summary>Celles des décors qui changent (chantiers, fêtes).</summary>
    private readonly List<TownInteraction> _passing = new();

    /// <summary>Le modèle à souligner pour chaque interaction fixe (étal, tableau, enclume…).</summary>
    private readonly Dictionary<TownInteraction, Node3D> _models = new();
    private Node3D _frame = null!;
    private UnitView _hero = null!;
    private TacticalCamera _rig = null!;
    private readonly WalkHeading _heading = new();
    private Camera3D _camera = null!;
    private float _walkSpeed = 4f;
    private TownInteraction? _pending;
    private TownInteraction? _offered;

    /// <summary>Ce que propose la touche d'action, là où est le héros.</summary>
    public TownInteraction? Offered => _offered;
    private bool _visiting;
    private KeyBadge _badge = null!;

    /// <summary>Les gestes que le héros connaît déjà.</summary>
    public ActionHabits Habits { get; set; } = new();

    public TownNavigator Navigator { get; private set; } = null!;

    /// <summary>Interactions mobiles, recalculées à chaque image (habitants présents).</summary>
    public Func<IEnumerable<TownInteraction>> People { get; set; } = Enumerable.Empty<TownInteraction>;

    /// <summary>Le modèle d'un habitant, d'après son identifiant.</summary>
    public Func<string, Node3D?> PersonModel { get; set; } = _ => null;

    /// <summary>Vrai quand une fenêtre est ouverte : le héros ne bouge plus.</summary>
    public Func<bool> IsPaused { get; set; } = () => false;

    /// <summary>Le héros a choisi une interaction (touche E, ou arrivée après un clic).</summary>
    public event Action<TownInteraction>? Interacted;

    /// <summary>Nombre d'objets soulignés en ce moment.</summary>
    public int Outlined => _contour.Count;

    /// <summary>Allure du héros (fatigue, sprint).</summary>
    public void SetWalkSpeed(float speed) => _walkSpeed = speed;

    /// <param name="frame">Le lieu : tout se calcule dans son repère.</param>
    /// <param name="navigator">Obstacles et chemins.</param>
    /// <param name="interactions">Interactions fixes, avec le modèle à souligner.</param>
    public void SetUp(Node3D frame, TownNavigator navigator, IEnumerable<(TownInteraction Interaction, Node3D? Model)> interactions)
    {
        _frame = frame;
        Navigator = navigator;
        foreach ((TownInteraction interaction, Node3D? model) in interactions)
        {
            _fixed.Add(interaction);
            if (model is not null)
            {
                _models.TryAdd(interaction, model);
            }
        }
    }

    /// <summary>Le lieu a changé : nouveaux obstacles, et ce que les décors du moment proposent.</summary>
    public void Refresh(TownNavigator navigator, IEnumerable<(TownInteraction Interaction, Node3D? Model)> passing)
    {
        Navigator = navigator;
        _path.Clear();
        _pending = null;
        _passing.ForEach(i => _models.Remove(i));
        _passing.Clear();
        foreach ((TownInteraction interaction, Node3D? model) in passing)
        {
            _passing.Add(interaction);
            if (model is not null)
            {
                _models[interaction] = model;
            }
        }
    }

    public override void _Ready() => BuildPrompt();

    /// <summary>Le héros entre dans le lieu, là où il se trouve.</summary>
    public void Enter(UnitView hero, TacticalCamera rig, Camera3D camera)
    {
        _hero = hero;
        _rig = rig;
        _camera = camera;
        _path.Clear();
        _pending = null;
        _visiting = true;
    }

    /// <summary>Le héros quitte le lieu : ses touches et ses clics reviennent au monde.</summary>
    public void Leave()
    {
        _visiting = false;
        _path.Clear();
        _pending = null;
        _offered = null;
        _badge.Visible = false;
        _contour.Clear();
    }

    /// <summary>Marche jusqu'à ce point (repère du lieu), en contournant les obstacles.</summary>
    public void GoTo(Vec2 goal)
    {
        _path.Clear();
        if (Navigator.FindPath(HeroGround, goal) is { } path)
        {
            _path.AddRange(path);
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_visiting || IsPaused())
        {
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Interact) && _offered is { } offered)
        {
            Accept(offered);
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
            _badge.Visible = false;
            _contour.Clear();
            return;
        }

        if (!MoveWithKeyboard((float)delta))
        {
            FollowPath((float)delta);
        }

        _offered = TownInteractions.Nearest(HeroGround, AllInteractions());
        ShowBadge();

        RefreshContours();
    }

    /// <summary>Tout ce qui pourra être souligné ici, pour préparer les contours d'avance.</summary>
    public IEnumerable<Node3D> Outlinable => _models.Values;

    /// <summary>Trait fin sur ce qui est proche, épais sur ce que la touche « interagir » ouvrira.</summary>
    private void RefreshContours()
    {
        var wanted = new Dictionary<Node3D, (ContourKind Kind, bool Strong)>();
        foreach (TownInteraction near in AllInteractions().Where(i => Vec2.Distance(HeroGround, i.Position) <= 7f).OrderBy(i => i == _offered))
        {
            if ((IsPerson(near) ? PersonModel(near.Id) : _models.GetValueOrDefault(near)) is { } model)
            {
                // Une tablée ne se souligne que quand on y est : dix clients entourés de bleu, c'est une vitrine.
                if (near.Kind == TownInteractionKind.Table && near != _offered)
                {
                    continue;
                }

                wanted[model] = (ContourKind.Use, near == _offered);
            }
        }

        _contour.Show(wanted);
    }

    private Vec2 HeroGround => Flat(_frame.ToLocal(_hero.GlobalPosition));

    private IEnumerable<TownInteraction> AllInteractions() => _fixed.Concat(_passing).Concat(People());

    private bool MoveWithKeyboard(float delta)
    {
        Vector2 input = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack);
        if (input == Vector2.Zero || !(Game.Instance.Settings.KeyboardMovement || InputActions.OnPad))
        {
            _heading.Release(_rig);
            return false;
        }

        // Le clavier reprend la main sur un clic en cours.
        _path.Clear();
        _pending = null;
        // Dans une salle, la caméra ne tourne pas toute seule : les murs sont coupés du bon côté.
        Vector3 direction = _rig.FreeLook ? _heading.Read(input, _rig, Time.GetTicksMsec() / 1000.0) : new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, _rig.Yaw);
        // Le lieu peut être tourné vers son chemin : le pas se calcule dans son repère à lui.
        Vector3 inside = _frame.GlobalBasis.Inverse() * direction;
        Vec2 step = new Vec2(inside.X, inside.Z) * _walkSpeed * delta;
        Vec2 from = HeroGround;
        Vec2 to = Navigator.Slide(from, step);
        if (to != from)
        {
            _hero.FaceTowards(_hero.GlobalPosition + direction);
            _hero.GlobalPosition = _frame.ToGlobal(new Vector3(to.X, 0f, to.Y));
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

        _hero.FaceTowards(_frame.ToGlobal(new Vector3(next.X, 0f, next.Y)));
        _hero.GlobalPosition = _frame.ToGlobal(new Vector3(to.X, 0f, to.Y));

        if (_path.Count == 0)
        {
            if (_pending is { } pending && Vec2.Distance(HeroGround, pending.Position) <= pending.Reach + 0.5f)
            {
                _pending = null;
                Accept(pending);
            }
        }
    }

    /// <summary>Point du sol sous la souris (repère du lieu), s'il y en a un.</summary>
    private Vec2? PickGround()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        Vector3 origin = _camera.ProjectRayOrigin(mouse);
        Vector3 normal = _camera.ProjectRayNormal(mouse);
        if (Mathf.Abs(normal.Y) < 1e-4f)
        {
            return null;
        }

        float t = (_frame.GlobalPosition.Y - origin.Y) / normal.Y;
        return t > 0 ? Flat(_frame.ToLocal(origin + (normal * t))) : null;
    }

    private void BuildPrompt()
    {
        var layer = new CanvasLayer { Name = "Prompt", Layer = 5 };
        AddChild(layer);
        _badge = new KeyBadge { Name = "KeyBadge" };
        layer.AddChild(_badge);
    }

    /// <summary>La touche se pose sur la personne ou l'objet ; à une porte, à hauteur de poignée.</summary>
    private void ShowBadge()
    {
        if (_offered is not { } offered)
        {
            _badge.Visible = false;
            return;
        }

        Vector3 at = IsPerson(offered) && PersonModel(offered.Id) is { } person
            ? person.GlobalPosition + (Vector3.Up * 1.35f)
            : _frame.ToGlobal(new Vector3(offered.Position.X, 1.2f, offered.Position.Y));
        string word = ActionHabits.WordOf(offered.Prompt);
        _badge.PlaceOn(_camera, at, _hero.GlobalPosition, new BadgeLook(
            InputActions.KeyOf(InputActions.Interact), Habits.Knows(word) ? string.Empty : word, ActionHabits.PlaceOf(offered.Prompt), Inks.Halo, Inks.Faded));
    }

    private static bool IsPerson(TownInteraction interaction) => interaction.Kind is TownInteractionKind.Talk or TownInteractionKind.Table or TownInteractionKind.Brawl;

    private void Accept(TownInteraction interaction)
    {
        Habits.Did(ActionHabits.WordOf(interaction.Prompt));
        Interacted?.Invoke(interaction);
    }

    private static Vec2 Flat(Vector3 point) => new(point.X, point.Z);
}
