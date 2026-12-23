using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Le tableau de quêtes, vu à la première personne (notes de conception §10.5) : la main du héros se
/// promène sur les papiers, on se penche pour lire, on arrache celui qu'on choisit. D'autres mains
/// se servent aussi quand on traîne.
/// </summary>
/// <remarks>
/// <para>
/// Ce nœud est au centre du tableau, face à +Z. Il montre les papiers même de loin, dans la salle ; la
/// vue de près a sa propre caméra. Les règles (qui peut prendre quoi) sont dans <c>QuestBoard</c> :
/// ici, on demande (<see cref="Take"/>) et on montre.
/// </para>
/// <para>
/// Se pencher ne doit pas faire glisser le papier sous le curseur : la caméra avance le long du regard
/// qui passe par le point visé, qui reste donc au même endroit de l'écran.
/// </para>
/// </remarks>
public partial class QuestBoardView : Node3D
{
    private const int Columns = 7;
    private const float HomeDistance = 1.9f;
    private const float LeanShare = 0.48f;
    private const float ViewFov = 50f;

    private readonly Dictionary<int, BoardPaper> _papers = new();
    private readonly RandomNumberGenerator _random = new();
    private Camera3D _camera = null!;
    private Camera3D? _worldCamera;
    private Node3D _hand = null!;
    private Node3D _open = null!;
    private Node3D _grab = null!;
    private CanvasLayer _layer = null!;
    private Label _caption = null!;
    private Label _hint = null!;
    private Vector3 _aim;
    private Vector3 _home;
    private int? _hovered;
    private int? _chosen;
    private bool _byKeyboard;
    private bool _busy;
    private float _lean;
    private double _time;
    private double _arrivedAt;

    /// <summary>Main au repos, et main qui pince.</summary>
    [Export]
    public PackedScene OpenHand { get; set; } = null!;

    [Export]
    public PackedScene GrabbingHand { get; set; } = null!;

    /// <summary>Écritures, dans l'ordre de <c>QuestResource.Hand</c>.</summary>
    [Export]
    public Godot.Collections.Array<Font> Handwriting { get; set; } = new();

    /// <summary>Texte d'un papier d'après l'identifiant de sa quête (<c>null</c> : quête inconnue).</summary>
    public Func<string, PaperText?> Read { get; set; } = _ => null;

    /// <summary>Le héros veut ce papier : <c>null</c> s'il est accepté, sinon la raison du refus.</summary>
    public Func<string, string?> Take { get; set; } = _ => string.Empty;

    /// <summary>Le héros s'éloigne du tableau.</summary>
    public event Action? Closed;

    public bool IsOpen { get; private set; }

    /// <summary>Papiers épinglés en ce moment.</summary>
    public IReadOnlyDictionary<int, BoardPaper> Papers => _papers;

    /// <summary>Un geste est en cours (papier arraché).</summary>
    public bool IsBusy => _busy;

    public override void _Ready()
    {
        _camera = new Camera3D { Name = "Eyes", Fov = ViewFov, Near = 0.03f, Far = 40f };
        AddChild(_camera);
        _hand = new Node3D { Name = "Hand", Visible = false };
        AddChild(_hand);
        _open = OpenHand.Instantiate<Node3D>();
        _grab = GrabbingHand.Instantiate<Node3D>();
        _hand.AddChild(_open);
        _hand.AddChild(_grab);
        _grab.Visible = false;
        BuildLabels();
    }

    // ───────────────────────────── Papiers ─────────────────────────────

    /// <summary>Met les papiers en accord avec le tableau (emplacement par emplacement).</summary>
    public void Show(IReadOnlyList<string?> papers)
    {
        for (int slot = 0; slot < papers.Count; slot++)
        {
            PaperText? wanted = papers[slot] is { } id ? Read(id) : null;
            BoardPaper? shown = _papers.GetValueOrDefault(slot);
            if (shown?.Text == wanted)
            {
                continue;
            }

            if (shown is not null)
            {
                shown.QueueFree();
                _papers.Remove(slot);
                _hovered = _hovered == slot ? null : _hovered;
            }

            if (wanted is not null)
            {
                Pin(slot, wanted);
            }
        }
    }

    private void Pin(int slot, PaperText text)
    {
        // Le même emplacement a toujours le même désordre : rien ne saute d'une visite à l'autre.
        var disorder = new Random((slot * 7919) + 13);
        float Jitter(float amount) => ((float)disorder.NextDouble() - 0.5f) * 2f * amount;
        int column = slot % Columns;
        int row = slot / Columns;
        BoardPaper paper = BoardPaper.Create(text, Handwriting, slot + 100);
        paper.Lean = Jitter(0.05f);
        AddChild(paper);
        paper.Position = new Vector3(((column - ((Columns - 1) * 0.5f)) * 0.375f) + Jitter(0.012f), (row == 0 ? 0.62f : -0.07f) + Jitter(0.02f), 0.022f + (0.0015f * (slot % 3)));
        _papers[slot] = paper;
    }

    // ───────────────────────────── Ouvrir, fermer ─────────────────────────────

    public void Open(Camera3D worldCamera)
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
        _worldCamera = worldCamera;
        _camera.Environment = worldCamera.Environment;
        _camera.GlobalTransform = worldCamera.GlobalTransform;
        _camera.Fov = worldCamera.Fov;
        _camera.MakeCurrent();
        _home = new Vector3(0f, 0f, HomeDistance);
        _aim = new Vector3(0.25f, -0.2f, 0f);
        _lean = 0f;
        _hovered = null;
        _chosen = null;
        _busy = false;
        _arrivedAt = _time + 0.9;
        SetGrip(false);
        _hand.Position = new Vector3(0.5f, -1.2f, 0.7f);
        _hand.Visible = true;
        _layer.Visible = true;
        Say(string.Empty, false);
        _hint.Visible = true;
        _hint.Text = $"{InputActions.KeyOf(InputActions.Interact)} ou clic : arracher   ·   flèches ou souris : choisir   ·   {InputActions.KeyOf(InputActions.Cancel)} : s'éloigner";
        Game.Instance.Audio.Play(Sfx.PaperTouch);
    }

    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        _hand.Visible = false;
        _layer.Visible = false;
        SetHovered(null);
        if (_worldCamera is not null && IsInstanceValid(_worldCamera))
        {
            _worldCamera.MakeCurrent();
        }

        Closed?.Invoke();
    }

    // ───────────────────────────── Regard et main ─────────────────────────────

    public override void _Process(double delta)
    {
        _time += delta;
        if (!IsOpen)
        {
            return;
        }

        float dt = Mathf.Min((float)delta, 0.05f);
        float quick = 1f - Mathf.Exp(-9f * dt);
        if (!_busy && _time > _arrivedAt)
        {
            Aim();
        }

        // On se penche vers ce qu'on lit. Le souffle fait à peine bouger la vue : on est quelqu'un.
        _lean = Mathf.Lerp(_lean, _hovered is not null || _busy ? LeanShare : 0f, 1f - Mathf.Exp(-5f * dt));
        var breath = new Vector3(Mathf.Sin((float)_time * 0.7f) * 0.006f, Mathf.Sin((float)_time * 1.3f) * 0.005f, 0f);
        Vector3 eyes = (_home + breath).Lerp(_aim, _lean);
        if (_time < _arrivedAt)
        {
            float walk = 1f - Mathf.Exp(-6f * dt);
            _camera.Position = _camera.Position.Lerp(eyes, walk);
            _camera.Quaternion = _camera.Quaternion.Slerp(Quaternion.Identity, walk).Normalized();
        }
        else
        {
            _camera.Position = _camera.Position.Lerp(eyes, 1f - Mathf.Exp(-16f * dt));
            _camera.Quaternion = _camera.Quaternion.Slerp(Quaternion.Identity, quick).Normalized();
        }

        _camera.Fov = Mathf.Lerp(_camera.Fov, ViewFov, quick);
        if (!_busy)
        {
            // La main tient le bas du papier qu'on lit : elle le montre sans le cacher.
            Vector3 rest = _hovered is { } slot && _papers.TryGetValue(slot, out BoardPaper? paper)
                ? paper.Position + new Vector3((BoardPaper.Width * 0.5f) - 0.01f, -BoardPaper.Height + 0.05f, 0.02f)
                : _aim + new Vector3(0f, 0f, 0.06f);
            _hand.Position = _hand.Position.Lerp(rest + (breath * 0.6f), quick);
            _hand.Rotation = new Vector3(0f, 0f, Mathf.Clamp(-_hand.Position.X * 0.16f, -0.25f, 0.25f));
        }
    }

    /// <summary>Cherche le papier visé, à la souris ou au clavier.</summary>
    private void Aim()
    {
        if (_byKeyboard)
        {
            if (_chosen is { } chosen && _papers.TryGetValue(chosen, out BoardPaper? paper))
            {
                _aim = _aim.Lerp(paper.Position + (Vector3.Down * BoardPaper.Drop), 0.2f);
                SetHovered(chosen);
            }
            else
            {
                SetHovered(null);
            }

            return;
        }

        Vector2 mouse = GetViewport().GetMousePosition();
        Vector3 origin = ToLocal(_camera.ProjectRayOrigin(mouse));
        Vector3 direction = GlobalBasis.Inverse() * _camera.ProjectRayNormal(mouse);
        if (direction.Z > -0.01f)
        {
            return;
        }

        Vector3 point = origin + (direction * (-origin.Z / direction.Z));
        _aim = new Vector3(Mathf.Clamp(point.X, -1.45f, 1.45f), Mathf.Clamp(point.Y, -0.85f, 0.85f), 0f);
        SetHovered(_papers.Where(p => !p.Value.Loose && Covers(p.Value, _aim, p.Key == _hovered ? 0.02f : 0f)).Select(p => (int?)p.Key).FirstOrDefault());
    }

    private static bool Covers(BoardPaper paper, Vector3 point, float margin)
    {
        Vector3 at = point - paper.Position - (Vector3.Down * BoardPaper.Drop);
        return Mathf.Abs(at.X) < (BoardPaper.Width * 0.5f) + margin && Mathf.Abs(at.Y) < (BoardPaper.Height * 0.5f) + margin;
    }

    private void SetHovered(int? slot)
    {
        if (slot == _hovered)
        {
            return;
        }

        if (_hovered is { } before && _papers.TryGetValue(before, out BoardPaper? left))
        {
            left.Hovered = false;
            left.Brush(_random.RandfRange(-0.5f, 0.5f));
        }

        _hovered = slot;
        // Penché sur un papier, on n'a plus besoin du mode d'emploi.
        _hint.Visible = slot is null;
        if (slot is { } now && _papers.TryGetValue(now, out BoardPaper? paper))
        {
            paper.Hovered = true;
            paper.Brush(_random.RandfRange(0.3f, 0.7f) * (_random.Randf() < 0.5f ? -1f : 1f));
            Game.Instance.Audio.Play(Sfx.PaperTouch);
            Say(paper.Text.Doable ? string.Empty : $"Rang {paper.Text.Rank} : plus d'un rang d'écart avec le tien. La guilde ne te la confiera pas.", false);
        }
        else
        {
            Say(string.Empty, false);
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!IsOpen)
        {
            return;
        }

        switch (inputEvent)
        {
            case InputEventMouseMotion:
                _byKeyboard = false;
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }:
                TakeHovered();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                LeaveBoard();
                break;
            default:
                if (inputEvent.IsActionPressed(InputActions.Cancel))
                {
                    LeaveBoard();
                }
                else if (inputEvent.IsActionPressed(InputActions.Interact) || inputEvent.IsActionPressed("ui_accept"))
                {
                    TakeHovered();
                }
                else if (Step(inputEvent) is { } step)
                {
                    Choose(step);
                }

                break;
        }

        // Rien ne passe au monde tant qu'on est devant le tableau.
        GetViewport().SetInputAsHandled();
    }

    private static Vector2I? Step(InputEvent inputEvent)
        => inputEvent.IsActionPressed("ui_left") || inputEvent.IsActionPressed(InputActions.MoveLeft) ? Vector2I.Left
            : inputEvent.IsActionPressed("ui_right") || inputEvent.IsActionPressed(InputActions.MoveRight) ? Vector2I.Right
            : inputEvent.IsActionPressed("ui_up") || inputEvent.IsActionPressed(InputActions.MoveForward) ? Vector2I.Up
            : inputEvent.IsActionPressed("ui_down") || inputEvent.IsActionPressed(InputActions.MoveBack) ? Vector2I.Down
            : null;

    private void LeaveBoard()
    {
        if (!_busy)
        {
            Close();
        }
    }

    /// <summary>Au clavier : le papier le plus proche dans cette direction.</summary>
    public void Choose(Vector2I step)
    {
        if (_busy)
        {
            return;
        }

        _byKeyboard = true;
        Vector3 from = (_chosen ?? _hovered) is { } slot && _papers.TryGetValue(slot, out BoardPaper? current) ? current.Position : _aim;
        var way = new Vector3(step.X, -step.Y, 0f);
        _chosen = _papers.Where(p => !p.Value.Loose && (p.Value.Position - from).Dot(way) > 0.1f)
            .OrderBy(p => (p.Value.Position - from).Dot(way) + (2.5f * (p.Value.Position - from).Cross(way).Length()))
            .Select(p => (int?)p.Key).FirstOrDefault() ?? _chosen ?? _papers.Keys.Cast<int?>().FirstOrDefault();
    }

    // ───────────────────────────── Arracher ─────────────────────────────

    private void TakeHovered()
    {
        if (!_busy && _time > _arrivedAt && _hovered is { } slot)
        {
            TakePaper(slot);
        }
    }

    /// <summary>Le héros arrache ce papier, si la guilde le lui accorde.</summary>
    public async void TakePaper(int slot)
    {
        if (!_papers.TryGetValue(slot, out BoardPaper? paper) || paper.Loose || _busy)
        {
            return;
        }

        if (Take(paper.Text.Id) is { } refusal)
        {
            paper.Brush(2.4f);
            Game.Instance.Audio.PlayUi(UiSound.Error);
            Say(refusal, true);
            return;
        }

        _busy = true;
        _papers.Remove(slot);
        _hovered = null;
        Say(string.Empty, false);
        SetGrip(true);
        Tear(paper);

        // Un coup sec vers soi, puis on tient la feuille devant les yeux.
        Vector3 grip = _hand.Position - paper.Position;
        Tween pull = CreateTween();
        pull.TweenMethod(Callable.From<float>(t =>
        {
            paper.Position += new Vector3(0.0015f, -0.002f, 0.006f) * t;
            paper.Rotation = new Vector3(-0.25f * t, 0.12f * t, paper.Lean - (0.18f * t));
            _hand.Position = paper.Position + grip;
        }), 0f, 1f, 0.16).SetEase(Tween.EaseType.Out);
        await ToSignal(pull, Tween.SignalName.Finished);
        Vector3 from = paper.Position;
        Vector3 fromAngle = paper.Rotation;
        Vector3 before = _camera.Position + new Vector3(0f, BoardPaper.Drop - 0.01f, -0.62f);
        Say($"QUÊTE ACCEPTÉE  ·  {paper.Text.Goal}", false);
        Tween hold = CreateTween();
        hold.TweenMethod(Callable.From<float>(t =>
        {
            paper.Position = from.Lerp(before, t);
            paper.Rotation = fromAngle.Lerp(new Vector3(-0.04f, 0f, 0.02f), t);
            _hand.Position = paper.Position + grip;
        }), 0f, 1f, 0.42).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        hold.TweenInterval(1.1);
        // Dans la poche.
        hold.TweenMethod(Callable.From<float>(t =>
        {
            paper.Position = before + (new Vector3(0.12f, -0.75f, 0.05f) * t);
            paper.Rotation = new Vector3(-0.9f * t, 0f, 0.3f * t);
            _hand.Position = paper.Position + grip;
        }), 0f, 1f, 0.34).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        await ToSignal(hold, Tween.SignalName.Finished);
        paper.QueueFree();
        SetGrip(false);
        _busy = false;
    }

    /// <summary>Un autre aventurier se sert : sa main surgit, arrache le papier et disparaît avec.</summary>
    /// <param name="slot">Emplacement du papier, déjà retiré du tableau.</param>
    public async void TakenByOther(int slot)
    {
        if (!_papers.Remove(slot, out BoardPaper? paper))
        {
            return;
        }

        if (_hovered == slot)
        {
            _hovered = null;
        }

        bool fromLeft = paper.Position.X < 0f;
        float side = fromLeft ? -1f : 1f;
        Node3D arm = OtherArm(fromLeft, out Node3D open, out Node3D grab);
        AddChild(arm);
        Vector3 grip = new(side * BoardPaper.Width * 0.38f, -BoardPaper.Height + 0.08f, 0.015f);
        Vector3 away = new(side * 1.7f, paper.Position.Y - 0.9f, 0.55f);
        arm.Position = away;
        arm.Rotation = new Vector3(0f, 0f, side * 0.55f);
        Tween reach = CreateTween();
        reach.TweenProperty(arm, "position", paper.Position + grip + new Vector3(0f, 0f, 0.03f), 0.5).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        reach.TweenInterval(0.12);
        await ToSignal(reach, Tween.SignalName.Finished);
        open.Visible = false;
        grab.Visible = true;
        Tear(paper);
        if (IsOpen && !_busy)
        {
            Say($"Quelqu'un a pris « {paper.Text.Title} ».", false);
        }

        Vector3 from = paper.Position;
        Tween pull = CreateTween();
        pull.TweenMethod(Callable.From<float>(t =>
        {
            paper.Position = from.Lerp(away - grip, t) + new Vector3(0f, 0f, Mathf.Sin(t * Mathf.Pi) * 0.10f);
            paper.Rotation = new Vector3(-0.5f * t, 0f, paper.Lean + (side * 0.7f * t));
            arm.Position = paper.Position + grip;
        }), 0f, 1f, 0.55).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        await ToSignal(pull, Tween.SignalName.Finished);
        paper.QueueFree();
        arm.QueueFree();
    }

    /// <summary>Le bras d'un inconnu : sa manche, son cuir et sa peau ne sont pas les nôtres.</summary>
    private Node3D OtherArm(bool left, out Node3D open, out Node3D grab)
    {
        Color[] sleeves = { new(0.36f, 0.14f, 0.13f), new(0.16f, 0.24f, 0.19f), new(0.15f, 0.18f, 0.31f), new(0.33f, 0.25f, 0.13f), new(0.20f, 0.19f, 0.20f) };
        Color[] skins = { new(0.72f, 0.54f, 0.42f), new(0.56f, 0.39f, 0.28f), new(0.36f, 0.24f, 0.17f), new(0.80f, 0.63f, 0.53f) };
        var colors = new Dictionary<string, Color>
        {
            ["lin"] = sleeves[_random.RandiRange(0, sleeves.Length - 1)],
            ["peau"] = skins[_random.RandiRange(0, skins.Length - 1)],
            ["cuir"] = new Color(0.20f, 0.14f, 0.10f).Lerp(new Color(0.34f, 0.33f, 0.34f), _random.Randf()),
        };
        var arm = new Node3D { Name = "OtherArm" };
        open = OpenHand.Instantiate<Node3D>();
        grab = GrabbingHand.Instantiate<Node3D>();
        grab.Visible = false;
        foreach (Node3D hand in new[] { open, grab })
        {
            // Une main gauche est une main droite dans un miroir.
            hand.Scale = new Vector3(left ? -1f : 1f, 1f, 1f) * _random.RandfRange(0.95f, 1.12f);
            arm.AddChild(hand);
            foreach (MeshInstance3D mesh in hand.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                {
                    if (mesh.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D material && colors.TryGetValue(material.ResourceName, out Color color))
                    {
                        var dyed = (StandardMaterial3D)material.Duplicate();
                        dyed.AlbedoColor = color;
                        mesh.SetSurfaceOverrideMaterial(i, dyed);
                    }
                }
            }
        }

        return arm;
    }

    /// <summary>Le papier cède : le bruit, et un coin qui reste sous le clou.</summary>
    private void Tear(BoardPaper paper)
    {
        paper.Loose = true;
        paper.Hovered = false;
        Game.Instance.Audio.Play(Sfx.PaperRip);
        var scrap = new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.05f, 0.035f, 0.002f), LeftToRight = _random.Randf() },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.78f, 0.62f), Roughness = 1f },
            Position = paper.Position + new Vector3(0f, -0.002f, 0.002f),
            RotationDegrees = new Vector3(0f, 0f, 180f + _random.RandfRange(-25f, 25f)),
        };
        AddChild(scrap);
        paper.Nail.Reparent(scrap);
        GetTree().CreateTimer(90.0).Timeout += () =>
        {
            if (IsInstanceValid(scrap))
            {
                scrap.QueueFree();
            }
        };
    }

    private void SetGrip(bool grabbing)
    {
        _open.Visible = !grabbing;
        _grab.Visible = grabbing;
    }

    // ───────────────────────────── Textes ─────────────────────────────

    private void Say(string text, bool refused)
    {
        _caption.Text = text;
        _caption.Visible = text.Length > 0;
        _caption.AddThemeColorOverride("font_color", refused ? new Color(1f, 0.45f, 0.42f) : new Color(1f, 0.86f, 0.5f));
    }

    private void BuildLabels()
    {
        _layer = new CanvasLayer { Name = "Words", Layer = 4, Visible = false };
        AddChild(_layer);
        _caption = Line(26, -112f, -72f, new Color(1f, 0.86f, 0.5f));
        _hint = Line(18, -52f, -22f, new Color(0.80f, 0.78f, 0.74f));
    }

    private Label Line(int size, float top, float bottom, Color color)
    {
        var label = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _layer.AddChild(label);
        // Une bande sombre, juste de la largeur du texte : il reste lisible par-dessus un papier.
        label.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.03f, 0.03f, 0.05f, 0.72f), ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 4, ContentMarginBottom = 4, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 });
        label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        label.GrowHorizontal = Control.GrowDirection.Both;
        label.OffsetTop = top;
        label.OffsetBottom = bottom;
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.04f, 0.07f));
        label.AddThemeConstantOverride("outline_size", 10);
        return label;
    }
}
