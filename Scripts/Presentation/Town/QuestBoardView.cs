using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Hands;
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
/// Le tableau est plus grand que le regard : la vue glisse avec la souris. Se pencher ne doit pas faire
/// glisser le papier sous le curseur : la caméra avance le long du regard qui passe par le point visé,
/// qui reste donc au même endroit de l'écran.
/// </para>
/// </remarks>
public partial class QuestBoardView : Node3D
{
    private const float HalfWidth = 2.05f;
    private const float HalfHeight = 1.25f;
    private const float HomeDistance = 1.55f;
    private const float LeanShare = 0.57f;
    private const float ViewFov = 60f;
    private const float ArmSize = 1.22f;

    /// <summary>Longueur de bras : plus loin, la main montre sans toucher.</summary>
    private const float ArmLength = 0.66f;

    /// <summary>Bouts déchirés gardés au tableau ; les plus vieux tombent.</summary>
    private const int MaxScraps = 14;

    private static readonly IReadOnlyList<Vector3> Spots = Scatter();

    private readonly Dictionary<int, BoardPaper> _papers = new();
    private readonly List<BoardPaper> _ads = new();
    private readonly Queue<Node3D> _scraps = new();
    private readonly RandomNumberGenerator _random = new();
    private Camera3D _camera = null!;
    private Camera3D? _worldCamera;
    private ArmView _arm = null!;
    private CanvasLayer _layer = null!;
    private Label _caption = null!;
    private Label _hint = null!;
    private PanelContainer _rank = null!;
    private Label _seal = null!;
    private Label _rankLine = null!;
    private ProgressBar _rankBar = null!;
    private Vector3 _aim;
    private Vector2 _look;
    private Vector3 _tip;
    private BoardPaper? _hovered;
    private int? _chosen;
    private bool _byKeyboard;
    private bool _busy;
    private float _lean;
    private double _time;
    private double _arrivedAt;

    /// <summary>Bras du héros et des autres.</summary>
    [Export]
    public HandsResource Hands { get; set; } = null!;

    /// <summary>Écritures, dans l'ordre de <c>QuestResource.Hand</c>.</summary>
    [Export]
    public Godot.Collections.Array<Font> Handwriting { get; set; } = new();

    /// <summary>Petites annonces et mots laissés sur les papiers.</summary>
    [Export]
    public QuestNotesResource Notes { get; set; } = null!;

    /// <summary>Texte d'un papier d'après l'identifiant de sa quête (<c>null</c> : quête inconnue).</summary>
    public Func<string, PaperText?> Read { get; set; } = _ => null;

    /// <summary>Le héros veut ce papier : <c>null</c> s'il est accepté, sinon la raison du refus.</summary>
    public Func<string, string?> Take { get; set; } = _ => string.Empty;

    /// <summary>Traces sur les mains du héros.</summary>
    public Func<HandWear> Wear { get; set; } = () => default;

    /// <summary>La guilde du héros, pour rappeler son rang dans un coin.</summary>
    public Func<Guild?> Membership { get; set; } = () => null;

    /// <summary>Le héros s'éloigne du tableau.</summary>
    public event Action? Closed;

    public bool IsOpen { get; private set; }

    /// <summary>Quêtes épinglées en ce moment, par emplacement.</summary>
    public IReadOnlyDictionary<int, BoardPaper> Papers => _papers;

    /// <summary>Punaises qui retiennent encore un bout de papier arraché.</summary>
    public int Scraps => _scraps.Count;

    /// <summary>Un geste est en cours (papier arraché).</summary>
    public bool IsBusy => _busy;

    /// <summary>L'imprimerie des papiers, partagée avec le carnet du héros.</summary>
    public PaperPress Press { get; private set; } = null!;

    public override void _Ready()
    {
        Press = new PaperPress(Handwriting);
        AddChild(Press);
        _camera = new Camera3D { Name = "Eyes", Fov = ViewFov, Near = 0.03f, Far = 40f };
        AddChild(_camera);
        _arm = ArmView.Create(Hands, left: false, ArmSize);
        _arm.Visible = false;
        _arm.Pole = new Vector3(0.7f, -1f, 0.15f);
        AddChild(_arm);
        BuildLabels();
        PinOldThings();
    }

    // ───────────────────────────── Papiers ─────────────────────────────

    /// <summary>
    /// Places des quêtes, puis des petites annonces : en paquets qui se chevauchent, avec du liège nu
    /// entre eux, comme un tableau où chacun a épinglé là où il restait de la place.
    /// </summary>
    /// <remarks>
    /// Chaque papier est tiré parmi beaucoup de points au hasard. Un papier sur cinq part loin des autres
    /// et commence un paquet ; les suivants se collent aux précédents, sans jamais en cacher le centre :
    /// tous restent lisibles et cliquables.
    /// </remarks>
    private static List<Vector3> Scatter()
    {
        var random = new Random(20);
        var spots = new List<Vector3>();
        int total = QuestBoard.Capacity + 9;
        for (int i = 0; i < total; i++)
        {
            bool ad = i >= QuestBoard.Capacity;
            Vector3 best = Vector3.Zero;
            float bestScore = float.MaxValue;
            for (int k = 0; k < 260; k++)
            {
                var at = new Vector3(((float)random.NextDouble() - 0.5f) * 2f * (HalfWidth - 0.2f), (((float)random.NextDouble() - 0.5f) * 2f * (HalfHeight - 0.27f)) + 0.20f, 0f);
                // Écart au plus proche, en largeurs et hauteurs de papier.
                float gap = spots.Count == 0 ? 9f : spots.Min(o => Mathf.Max(Mathf.Abs(o.X - at.X) / 0.32f, Mathf.Abs(o.Y - at.Y) / 0.46f));
                float score = ad ? -Mathf.Min(gap, 1.4f) : gap < 0.74f ? 10f - gap : i % 5 == 0 ? -Mathf.Min(gap, 3f) : Mathf.Abs(gap - 0.86f);
                if (score < bestScore)
                {
                    (best, bestScore) = (at, score);
                }
            }

            spots.Add(best);
        }

        return spots;
    }

    /// <summary>Ce qui traîne depuis toujours : bouts de papier sous leur punaise, petites annonces.</summary>
    private void PinOldThings()
    {
        AddChild(new MeshInstance3D { Name = "Cork", Mesh = new QuadMesh { Size = new Vector2(HalfWidth, HalfHeight) * 2f }, MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/cork.gdshader") }, Position = new Vector3(0f, 0f, 0.0008f) });
        var random = new Random(4);
        for (int i = 0; i < 34; i++)
        {
            Node3D remnant = BoardPaper.Remnant(i + 300);
            AddChild(remnant);
            remnant.Position = new Vector3(((float)random.NextDouble() - 0.5f) * 2f * (HalfWidth - 0.06f), ((float)random.NextDouble() - 0.5f) * 2f * (HalfHeight - 0.06f), 0.003f);
            remnant.Rotation = new Vector3(0f, 0f, ((float)random.NextDouble() - 0.5f) * 1.1f);
        }

        for (int i = 0; i < Notes.SmallAds.Length && QuestBoard.Capacity + i < Spots.Count; i++)
        {
            var text = new PaperText($"ad_{i}", string.Empty, Notes.SmallAds[i], string.Empty, string.Empty, string.Empty, i, AdventurerRank.F, true) { IsAd = true, Seed = (i * 37) + 5, Dirt = i % 3 * 0.2f };
            _ads.Add(Place(QuestBoard.Capacity + i, text));
        }
    }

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
                _hovered = _hovered == shown ? null : _hovered;
                shown.QueueFree();
                _papers.Remove(slot);
            }

            if (wanted is not null)
            {
                _papers[slot] = Place(slot, wanted);
            }
        }
    }

    /// <summary>Un nouveau jour : quelqu'un a ramassé les bouts déchirés de la veille.</summary>
    public void Sweep()
    {
        while (_scraps.TryDequeue(out Node3D? scrap))
        {
            scrap.QueueFree();
        }
    }

    private BoardPaper Place(int slot, PaperText text)
    {
        // Le même emplacement a toujours le même désordre : rien ne saute d'une visite à l'autre.
        var disorder = new Random((slot * 7919) + 13);
        BoardPaper paper = BoardPaper.Create(text, Press);
        paper.Lean = ((float)disorder.NextDouble() - 0.5f) * (slot % 4 == 0 ? 0.62f : 0.32f);
        paper.Scale = Vector3.One * (0.92f + ((float)disorder.NextDouble() * 0.16f));
        // Les annonces dessous ; les quêtes empilées dans un ordre quelconque, celles d'un paquet se couvrent.
        paper.Rest = Spots[slot] with { Z = text.IsAd ? 0.006f + (0.001f * (slot % 3)) : 0.012f + (0.0026f * (slot * 7 % QuestBoard.Capacity)) };
        paper.Position = paper.Rest;
        AddChild(paper);
        return paper;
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
        _aim = Vector3.Zero;
        _look = Vector2.Zero;
        _lean = 0f;
        _hovered = null;
        _chosen = null;
        _busy = false;
        _arrivedAt = _time + 0.9;
        _tip = new Vector3(0.4f, -1.2f, 0.9f);
        _arm.Wear(Wear());
        _arm.Pose(HandPose.Repos, 0);
        _arm.Visible = true;
        _layer.Visible = true;
        Say(string.Empty, false);
        ShowRank();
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

        SetHovered(null);
        IsOpen = false;
        _arm.Visible = false;
        // Celui qui se servait finit son geste sans nous : vu de la salle, son bras flottait seul devant le tableau.
        foreach (ArmView arm in _neighbours.Where(IsInstanceValid))
        {
            arm.Visible = false;
        }

        _neighbours.Clear();
        _layer.Visible = false;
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

        // On se penche vers ce qu'on lit ; on se redresse plus lentement, pour passer d'un papier à l'autre.
        bool reading = _hovered is not null || _busy;
        _lean = Mathf.Lerp(_lean, reading ? LeanShare : 0f, 1f - Mathf.Exp((reading ? -5f : -2.2f) * dt));
        // Le souffle fait à peine bouger la vue : on est quelqu'un.
        var breath = new Vector3(Mathf.Sin((float)_time * 0.7f) * 0.006f, Mathf.Sin((float)_time * 1.3f) * 0.005f, 0f);
        Vector3 home = new Vector3(_look.X * 0.62f, _look.Y * 0.42f, HomeDistance) + breath;
        Vector3 eyes = home.Lerp(_aim, _lean);
        if (_time < _arrivedAt)
        {
            float walk = 1f - Mathf.Exp(-6f * dt);
            _camera.Position = _camera.Position.Lerp(eyes, walk);
            _camera.Quaternion = _camera.Quaternion.Slerp(Quaternion.Identity, walk).Normalized();
        }
        else
        {
            _camera.Position = _camera.Position.Lerp(eyes, 1f - Mathf.Exp(-12f * dt));
            _camera.Quaternion = _camera.Quaternion.Slerp(Quaternion.Identity, quick).Normalized();
        }

        _camera.Fov = Mathf.Lerp(_camera.Fov, ViewFov, quick);
        if (!_busy)
        {
            PointAt(_hovered, quick, breath);
        }
    }

    /// <summary>Épaule droite du héros, juste hors du champ.</summary>
    private Vector3 Shoulder => _camera.Position + new Vector3(0.34f, -0.50f, -0.02f);

    /// <summary>La main montre ce qu'on regarde ; sur un papier, elle se pose au bord du texte sans le cacher.</summary>
    private void PointAt(BoardPaper? paper, float quick, Vector3 breath)
    {
        Vector3 target = paper is not null ? paper.Transform * (paper.Corner(1f) + new Vector3(0.015f, 0.015f, 0.012f)) : _aim + new Vector3(0.05f, -0.06f, 0.05f);
        Vector3 way = target - _camera.Position;
        if (way.Length() > ArmLength)
        {
            target = _camera.Position + (way.Normalized() * ArmLength);
        }

        _tip = _tip.Lerp(target + (breath * 0.8f), quick);
        _arm.Pose(paper is null ? HandPose.Repos : HandPose.Montre, 0.22);
        Vector3 fingers = (_tip - Shoulder).Normalized() + new Vector3(-0.10f, 0.35f, 0f);
        _arm.Reach(_tip, ArmView.IndexTip, fingers, new Vector3(0.15f, 0.35f, 1f), Shoulder);
    }

    /// <summary>Cherche le papier visé, à la souris ou au clavier.</summary>
    private void Aim()
    {
        if (_byKeyboard)
        {
            if (_chosen is { } chosen && _papers.TryGetValue(chosen, out BoardPaper? paper))
            {
                Vector3 middle = paper.Transform * paper.Middle;
                _aim = _aim.Lerp(middle with { Z = 0f }, 0.2f);
                _look = _look.Lerp(new Vector2(middle.X / HalfWidth, middle.Y / HalfHeight), 0.2f);
                SetHovered(paper);
            }
            else
            {
                SetHovered(null);
            }

            return;
        }

        Vector2 mouse = GetViewport().GetMousePosition();
        Vector2 half = GetViewport().GetVisibleRect().Size * 0.5f;
        _look = _look.Lerp(((mouse - half) / half * new Vector2(1f, -1f)).Clamp(-Vector2.One, Vector2.One), 0.12f);
        Vector3 origin = ToLocal(_camera.ProjectRayOrigin(mouse));
        Vector3 direction = GlobalBasis.Inverse() * _camera.ProjectRayNormal(mouse);
        if (direction.Z > -0.01f)
        {
            return;
        }

        Vector3 point = origin + (direction * (-origin.Z / direction.Z));
        _aim = new Vector3(Mathf.Clamp(point.X, -HalfWidth, HalfWidth), Mathf.Clamp(point.Y, -HalfHeight, HalfHeight), 0f);
        // Des papiers se chevauchent : le plus centré sous le doigt l'emporte, avec un avantage à celui qu'on lit déjà.
        SetHovered(_papers.Values.Concat(_ads)
            .Where(p => !p.Loose)
            .Select(p => (Paper: p, Gap: p.Covers(_aim, p == _hovered ? 0.02f : 0f) - (p == _hovered ? 0.22f : 0f)))
            .Where(p => p.Gap is not null)
            .OrderBy(p => p.Gap)
            .Select(p => p.Paper)
            .FirstOrDefault());
    }

    private void SetHovered(BoardPaper? paper)
    {
        if (paper == _hovered)
        {
            return;
        }

        if (_hovered is { } left)
        {
            left.Hovered = false;
            left.Brush(_random.RandfRange(-0.5f, 0.5f));
        }

        _hovered = paper;
        // Penché sur un papier, on n'a plus besoin du mode d'emploi.
        _hint.Visible = paper is null;
        if (paper is null)
        {
            Say(string.Empty, false);
            return;
        }

        paper.Hovered = true;
        paper.Brush(_random.RandfRange(0.3f, 0.7f) * (_random.Randf() < 0.5f ? -1f : 1f));
        Game.Instance.Audio.Play(Sfx.PaperTouch);
        Say(paper.Text.Doable ? string.Empty : $"Rang {paper.Text.Rank} : plus d'un rang d'écart avec le tien. La guilde ne te la confiera pas.", false);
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

    /// <summary>Regarde ce papier-là.</summary>
    public void Choose(int slot)
    {
        _byKeyboard = true;
        _chosen = slot;
    }

    /// <summary>Au clavier : le papier le plus proche dans cette direction.</summary>
    public void Choose(Vector2I step)
    {
        if (_busy)
        {
            return;
        }

        _byKeyboard = true;
        Vector3 from = _chosen is { } slot && _papers.TryGetValue(slot, out BoardPaper? current) ? current.Rest : _hovered?.Rest ?? _aim;
        var way = new Vector3(step.X, -step.Y, 0f);
        _chosen = _papers.Where(p => !p.Value.Loose && (p.Value.Rest - from).Dot(way) > 0.06f)
            .OrderBy(p => (p.Value.Rest - from).Dot(way) + (2.2f * (p.Value.Rest - from).Cross(way).Length()))
            .Select(p => (int?)p.Key).FirstOrDefault() ?? _chosen ?? _papers.Keys.Cast<int?>().FirstOrDefault();
    }

    // ───────────────────────────── Arracher ─────────────────────────────

    private void TakeHovered()
    {
        if (_busy || _time <= _arrivedAt || _hovered is not { } paper)
        {
            return;
        }

        if (paper.Text.IsAd)
        {
            paper.Brush(1.2f);
            Say("Une petite annonce. Autant la laisser à son propriétaire.", false);
        }
        else if (_papers.FirstOrDefault(p => p.Value == paper) is { Value: not null } pinned)
        {
            TakePaper(pinned.Key);
        }
    }

    /// <summary>Avance une étape d'un geste, de 0 à 1.</summary>
    private SignalAwaiter Over(double seconds, Tween.EaseType ease, Tween.TransitionType shape, Action<float> step)
    {
        Tween tween = CreateTween();
        tween.TweenMethod(Callable.From(step), 0f, 1f, seconds).SetEase(ease).SetTrans(shape);
        return ToSignal(tween, Tween.SignalName.Finished);
    }

    /// <summary>
    /// Tient le papier par un coin : la main est au coin, la feuille suit.
    /// </summary>
    private static void Carry(ArmView arm, BoardPaper paper, float side, Vector3 corner, Basis sheet, Vector3 fingers, Vector3 shoulder)
    {
        Basis scaled = sheet * Basis.FromScale(paper.Scale);
        paper.Transform = new Transform3D(scaled, corner - (scaled * paper.Corner(side)));
        arm.Reach(corner + (sheet * new Vector3(0f, 0f, 0.004f)), ArmView.PinchPoint, fingers, (sheet.Z * 0.8f) + new Vector3(0f, 0.45f, 0f), shoulder);
    }

    private static Basis Turned(float x, float y, float z) => Basis.FromEuler(new Vector3(x, y, z));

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

        // On saisit le coin…
        var fingers = new Vector3(-0.35f, 1f, -0.15f);
        Vector3 corner = paper.Transform * paper.Corner(1f);
        Vector3 fromTip = _tip;
        _arm.Pose(HandPose.Pince, 0.14);
        await Over(0.15, Tween.EaseType.Out, Tween.TransitionType.Quad, t =>
            _arm.Reach(fromTip.Lerp(corner, t), ArmView.IndexTip.Lerp(ArmView.PinchPoint, t), fingers, new Vector3(0.1f, 0.45f, 0.9f), Shoulder));

        // … on tire : le papier se tend, la punaise résiste.
        paper.Grab();
        Game.Instance.Audio.Play(Sfx.PaperTouch, 6f, 0.8f);
        float lean = paper.Rotation.Z;
        Vector3 pulled = corner + new Vector3(0.003f, -0.004f, 0.058f);
        await Over(0.20, Tween.EaseType.Out, Tween.TransitionType.Cubic, t =>
        {
            // La punaise tient encore le haut : seule la feuille bascule.
            Carry(_arm, paper, 1f, corner.Lerp(pulled, t), Turned(-0.14f * t, 0f, lean), fingers, Shoulder);
        });

        // Il cède d'un coup sec.
        Rip(paper);
        Vector3 free = pulled + new Vector3(0.05f, -0.10f, 0.14f);
        await Over(0.13, Tween.EaseType.Out, Tween.TransitionType.Quart, t =>
        {
            Carry(_arm, paper, 1f, pulled.Lerp(free, t), Turned(-0.14f - (0.30f * t), 0.32f * t, lean - (0.25f * t)), fingers, Shoulder);
            paper.Bend(t);
        });

        // On tient la feuille devant les yeux.
        Say($"QUÊTE ACCEPTÉE  ·  {paper.Text.Goal}", false);
        Vector3 middle = _camera.Position + new Vector3(-0.01f, 0.015f, -0.50f);
        Basis held = Turned(-0.10f, 0.05f, -0.03f);
        Vector3 reading = middle + (held * (paper.Scale * (paper.Corner(1f) - paper.Middle)));
        await Over(0.40, Tween.EaseType.Out, Tween.TransitionType.Cubic, t =>
        {
            Carry(_arm, paper, 1f, free.Lerp(reading, t), new Basis(Turned(-0.44f, 0.32f, lean - 0.25f).GetRotationQuaternion().Slerp(held.GetRotationQuaternion(), t)), fingers, Shoulder);
            paper.Bend(1f - (0.72f * t));
        });
        await Over(1.25, Tween.EaseType.InOut, Tween.TransitionType.Sine, t =>
        {
            float sway = Mathf.Sin(t * Mathf.Pi * 2f) * 0.006f;
            Carry(_arm, paper, 1f, reading + new Vector3(sway, sway * 0.6f, 0f), held * Turned(sway * 3f, 0f, sway * 2f), fingers, Shoulder);
        });

        // Dans la sacoche.
        Vector3 pocket = reading + new Vector3(0.10f, -0.72f, 0.12f);
        Game.Instance.Audio.Play(Sfx.PaperTouch, 4f, 1.1f);
        await Over(0.36, Tween.EaseType.In, Tween.TransitionType.Quad, t =>
        {
            Carry(_arm, paper, 1f, reading.Lerp(pocket, t), held * Turned(-0.8f * t, 0f, 0.35f * t), fingers + new Vector3(0f, -0.7f * t, -0.5f * t), Shoulder);
            paper.Bend(0.28f + (0.7f * t));
        });
        paper.QueueFree();
        _tip = pocket;
        _arm.Pose(HandPose.Repos);
        _busy = false;
    }

    /// <summary>Un autre aventurier se sert : son bras passe devant nous, arrache le papier et disparaît avec.</summary>
    /// <param name="slot">Emplacement du papier, déjà retiré du tableau.</param>
    /// <param name="who">Nom de son groupe.</param>
    public async void TakenByOther(int slot, string who)
    {
        if (!_papers.Remove(slot, out BoardPaper? paper))
        {
            return;
        }

        SetHovered(_hovered == paper ? null : _hovered);
        if (!IsOpen)
        {
            // Vu de la salle : c'est le personnage devant le tableau qui fait le geste, pas un bras seul.
            Rip(paper);
            Vector3 from = paper.Position;
            await Over(0.35, Tween.EaseType.In, Tween.TransitionType.Quad, t =>
            {
                paper.Position = from + (new Vector3(0f, -0.5f, 0.55f) * t);
                paper.Bend(t);
            });
            paper.QueueFree();
            return;
        }

        Neighbour other = CallNeighbour(paper.Rest.X);
        float side = other.Side;
        Vector3 corner = paper.Transform * paper.Corner(side);
        Vector3 away = corner + new Vector3(side * 1.5f, -0.45f, 0.5f);
        other.Arm.Pose(HandPose.Repos, 0);
        await Over(0.55, Tween.EaseType.Out, Tween.TransitionType.Cubic, t =>
            other.Arm.Reach(away.Lerp(corner + new Vector3(0f, 0f, 0.012f), t), ArmView.PinchPoint, other.Fingers, other.Back, other.Shoulder));
        other.Arm.Pose(HandPose.Pince, 0.12);
        await Over(0.16, Tween.EaseType.In, Tween.TransitionType.Linear, _ => { });
        paper.Grab();
        float lean = paper.Rotation.Z;
        await Over(0.12, Tween.EaseType.Out, Tween.TransitionType.Cubic, t =>
            Carry(other.Arm, paper, side, corner + (new Vector3(side * 0.015f, -0.008f, 0.03f) * t), Turned(-0.1f * t, 0f, lean), other.Fingers, other.Shoulder));
        Rip(paper);
        if (!_busy)
        {
            Say($"{who} : « {paper.Text.Title} », c'est pour eux.", false);
        }

        await Over(0.62, Tween.EaseType.In, Tween.TransitionType.Quad, t =>
        {
            Vector3 at = corner.Lerp(away, t) + new Vector3(0f, 0f, 0.03f + (Mathf.Sin(t * Mathf.Pi) * 0.12f));
            Carry(other.Arm, paper, side, at, Turned(-0.5f * t, side * -0.5f * t, lean + (side * 0.7f * t)), other.Fingers, other.Shoulder);
            paper.Bend(Mathf.Min(1f, t * 2.5f));
        });
        paper.QueueFree();
        other.Arm.QueueFree();
    }

    /// <summary>Quelqu'un ré-épingle une quête ratée, devant nous.</summary>
    /// <param name="slot">Emplacement choisi par le tableau.</param>
    /// <param name="questId">Quête.</param>
    /// <param name="who">Ce qu'on en dit.</param>
    public async void PinnedByOther(int slot, string questId, string who)
    {
        if (Read(questId) is not { } text || _papers.ContainsKey(slot))
        {
            return;
        }

        BoardPaper paper = Place(slot, text);
        _papers[slot] = paper;
        if (!IsOpen)
        {
            return;
        }

        paper.Grab();
        Neighbour other = CallNeighbour(paper.Rest.X);
        float side = other.Side;
        Basis rest = Turned(0f, 0f, paper.Lean);
        Vector3 corner = paper.Rest + (rest * (paper.Scale * paper.Corner(side)));
        Vector3 away = corner + new Vector3(side * 1.5f, -0.45f, 0.5f);
        other.Arm.Pose(HandPose.Pince, 0);
        await Over(0.75, Tween.EaseType.Out, Tween.TransitionType.Cubic, t =>
        {
            Carry(other.Arm, paper, side, away.Lerp(corner + new Vector3(0f, 0f, 0.02f), t), Turned(-0.3f * (1f - t), side * -0.4f * (1f - t), paper.Lean + (side * 0.5f * (1f - t))), other.Fingers, other.Shoulder);
            paper.Bend(1f - t);
        });
        await Over(0.10, Tween.EaseType.In, Tween.TransitionType.Quad, t =>
            Carry(other.Arm, paper, side, corner + new Vector3(0f, 0f, 0.02f * (1f - t)), rest, other.Fingers, other.Shoulder));
        Game.Instance.Audio.Play(Sfx.StepWood, 0f, 1.7f);
        paper.Fix();
        if (!_busy)
        {
            Say(who, false);
        }

        other.Arm.Pose(HandPose.Repos, 0.15);
        await Over(0.55, Tween.EaseType.In, Tween.TransitionType.Quad, t =>
            other.Arm.Reach(corner.Lerp(away, t) + new Vector3(0f, 0f, 0.03f), ArmView.PinchPoint, other.Fingers, other.Back, other.Shoulder));
        other.Arm.QueueFree();
    }

    /// <summary>Le voisin de tableau : son bras vient du bord de l'écran, son épaule est à côté de la nôtre.</summary>
    private readonly record struct Neighbour(ArmView Arm, float Side, Vector3 Shoulder, Vector3 Fingers, Vector3 Back);

    private readonly List<ArmView> _neighbours = new();

    private Neighbour CallNeighbour(float x)
    {
        // Il vient du côté le plus proche du papier ; à gauche il tend la main droite, à droite la gauche.
        float side = x < _camera.Position.X ? -1f : 1f;
        ArmView arm = ArmView.Create(Hands, left: side > 0f, ArmSize * _random.RandfRange(0.98f, 1.12f), new Random((int)(_random.Randi() >> 1)));
        arm.Pole = new Vector3(side * 0.2f, -1f, 0.3f);
        AddChild(arm);
        _neighbours.Add(arm);
        return new Neighbour(arm, side, new Vector3(_camera.Position.X + (side * 1.15f), _camera.Position.Y - 0.42f, 0.62f), new Vector3(-side, 0.45f, -0.12f), new Vector3(side * 0.1f, 0.35f, 1f));
    }

    /// <summary>Le papier cède : le bruit, des miettes, et un bout qui reste sous la punaise.</summary>
    private void Rip(BoardPaper paper)
    {
        Game.Instance.Audio.Play(Sfx.PaperRip, IsOpen ? 0f : -8f, _random.RandfRange(0.92f, 1.08f));
        Node3D scrap = paper.Tear();
        AddChild(scrap);
        _scraps.Enqueue(scrap);
        if (_scraps.Count > MaxScraps)
        {
            _scraps.Dequeue().QueueFree();
        }

        var crumbs = new CpuParticles3D
        {
            Amount = 14,
            OneShot = true,
            Explosiveness = 0.95f,
            Lifetime = 0.9,
            Direction = new Vector3(0f, -0.2f, 1f),
            Spread = 60f,
            InitialVelocityMin = 0.15f,
            InitialVelocityMax = 0.55f,
            Gravity = new Vector3(0f, -1.6f, 0f),
            AngularVelocityMin = -400f,
            AngularVelocityMax = 400f,
            ScaleAmountMin = 0.4f,
            ScaleAmountMax = 1.3f,
            ParticleFlagRotateY = true,
            Mesh = new QuadMesh { Size = new Vector2(0.007f, 0.005f), Material = new StandardMaterial3D { AlbedoColor = BoardPaper.SheetColor(paper.Text.Seed) * 0.62f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } },
            Position = paper.Rest + new Vector3(0f, -0.03f, 0.02f),
            Emitting = true,
        };
        AddChild(crumbs);
        crumbs.Finished += crumbs.QueueFree;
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
        BuildRank();
    }

    /// <summary>Le rappel du rang, en haut à gauche : la même cire que sur les papiers, pour comparer d'un coup d'œil.</summary>
    private void BuildRank()
    {
        _rank = new PanelContainer { Name = "Rank", Position = new Vector2(24f, 22f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _rank.AddThemeStyleboxOverride("panel", Rounded(new Color(0.03f, 0.03f, 0.05f, 0.78f), 6, 14, 10));
        _layer.AddChild(_rank);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 14);
        _rank.AddChild(row);

        _seal = new Label { CustomMinimumSize = new Vector2(54f, 54f), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        _seal.AddThemeFontSizeOverride("font_size", 32);
        _seal.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.86f));
        row.AddChild(_seal);

        var words = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 6);
        row.AddChild(words);
        _rankLine = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _rankLine.AddThemeFontSizeOverride("font_size", 20);
        words.AddChild(_rankLine);
        _rankBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(130f, 8f), MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddChild(_rankBar);
    }

    /// <summary>Rang du moment, et le chemin fait vers le suivant (sans chiffres : la carte de guilde les donne).</summary>
    private void ShowRank()
    {
        Guild? guild = Membership();
        _rank.Visible = guild is not null;
        if (guild is null)
        {
            return;
        }

        Color wax = BoardPaper.RankColor(guild.Rank);
        _seal.Text = guild.Rank.ToString();
        _seal.AddThemeStyleboxOverride("normal", Rounded(wax, 27, 0, 0));
        _rankLine.Text = guild.OpenExam is null ? "TON RANG" : "ÉPREUVE OUVERTE AU COMPTOIR";
        _rankLine.AddThemeColorOverride("font_color", guild.OpenExam is null ? new Color(0.92f, 0.89f, 0.82f) : new Color(1f, 0.86f, 0.5f));
        _rankBar.Visible = guild.OpenExam is null && guild.NextRankPoints is not null;
        // Vide au début de chaque rang, pleine quand l'épreuve s'ouvre.
        (_rankBar.MinValue, _rankBar.MaxValue, _rankBar.Step) = (0, 1, 0.01);
        _rankBar.Value = guild.RankProgress;
        _rankBar.AddThemeStyleboxOverride("background", Rounded(new Color(1f, 1f, 1f, 0.14f), 4, 0, 0));
        _rankBar.AddThemeStyleboxOverride("fill", Rounded(wax.Lightened(0.3f), 4, 0, 0));
        _rank.ResetSize();
    }

    private static StyleBoxFlat Rounded(Color color, int radius, int side, int height) => new()
    {
        BgColor = color,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = side, ContentMarginRight = side, ContentMarginTop = height, ContentMarginBottom = height,
    };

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
