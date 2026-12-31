using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Cards;

namespace Isekai.Presentation.UI;

/// <summary>
/// Main de combat « vivante », à la Slay the Spire (notes de conception §7.12, charte §5.1) :
/// cartes en éventail, la carte survolée se soulève et écarte ses voisines, flèche courbe vers la
/// cible, carte jouée qui s'envole, carte trop chère qui tremble.
/// </summary>
/// <remarks>
/// <para>
/// Les cartes ne sont pas rangées par un conteneur : chaque image, leur position, rotation et
/// taille rejoignent une cible calculée (éventail, survol), avec un amorti exponentiel. C'est ce
/// qui rend la main souple : un changement (survol, carte en plus ou en moins) ne fait jamais
/// sauter les cartes, elles glissent vers leur nouvelle place.
/// </para>
/// <para>
/// Les cartes restent les mêmes nœuds d'une mise à jour à l'autre (clé : l'instance de carte) :
/// une carte piochée arrive depuis la gauche, une carte qui quitte la main s'envole (jouée) ou
/// glisse vers la défausse.
/// </para>
/// </remarks>
public partial class CardHand : Control
{
    private const float RestScale = 0.86f;
    private const float HoverScale = 1.18f;
    private const float HoverLift = 70f;
    private const float SelectedLift = 34f;
    private const float FanDegrees = 4f;
    private const float ArcDrop = 7f;
    private const float Smoothing = 16f;
    private const float DragThreshold = 18f;
    /// <summary>L'écart entre les cartes piochées et les postures, qui se choisissent à part.</summary>
    private const float StanceGap = 46f;

    private static readonly Color ArrowColor = Inks.Halo;
    private static readonly Color ArrowLocked = Inks.Ember;
    private static readonly Color ArrowRefused = new(0.6f, 0.62f, 0.68f, 0.9f);
    private static readonly Color ArrowShadow = new(0.06f, 0.035f, 0.02f, 0.6f);

    private sealed class Entry
    {
        public required CardInstance Card { get; init; }
        public required Button Button { get; init; }
        public bool Playable { get; set; }
        public bool Selected { get; set; }
        public Vector2 Position { get; set; }
        public float Rotation { get; set; }
        public float Scale { get; set; } = RestScale;
        public double Shake { get; set; }
    }

    private readonly List<Entry> _entries = new();
    private Entry? _hovered;
    private Entry? _pressed;
    private Vector2 _pressPosition;
    private bool _dragging;
    private bool _interactive;
    private CardInstance? _lastActivated;

    /// <summary>
    /// Cible accrochée par la visée (point de l'écran, et si la carte peut l'atteindre) :
    /// la flèche s'y pose au lieu de suivre la souris.
    /// </summary>
    public (Vector2 Point, bool Valid)? Aim { get; set; }

    /// <summary>Taille d'une carte (au repos, avant réduction).</summary>
    public Vector2 CardSize { get; set; } = new(170, 250);

    /// <summary>Habillage d'une carte (illustration, texte, jauge d'XP), fourni par l'interface.</summary>
    public Action<Button, CombatHud.HandCard>? Decorate { get; set; }

    /// <summary>Clic sur une carte jouable.</summary>
    public event Action<CardInstance>? CardPressed;

    /// <summary>Une carte commence à être glissée : elle doit être sélectionnée.</summary>
    public event Action<CardInstance>? CardDragStarted;

    /// <summary>Une carte glissée est lâchée au-dessus du terrain, à cette position de l'écran.</summary>
    public event Action<CardInstance, Vector2>? CardDropped;

    /// <summary>Où se tient cette carte, à l'écran.</summary>
    public Rect2? FrameOf(CardInstance card) => _entries.FirstOrDefault(e => e.Card == card)?.Button.GetGlobalRect();

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    /// <summary>Met la main à jour sans recréer les cartes déjà présentes.</summary>
    public void SetCards(IReadOnlyList<CombatHud.HandCard> cards, bool interactive)
    {
        _interactive = interactive;
        var wanted = cards.Select(c => c.Card).ToHashSet();

        // Cartes qui quittent la main : envol (jouée) ou glissement vers la défausse.
        foreach (Entry gone in _entries.Where(e => !wanted.Contains(e.Card)).ToList())
        {
            _entries.Remove(gone);
            Leave(gone, played: gone.Card == _lastActivated);
        }

        for (int i = 0; i < cards.Count; i++)
        {
            CombatHud.HandCard data = cards[i];
            Entry? entry = _entries.FirstOrDefault(e => e.Card == data.Card);
            if (entry is null)
            {
                entry = Create(data);
                _entries.Insert(Math.Min(i, _entries.Count), entry);
            }
            else
            {
                // Contenu refait (coût, état), même nœud : la carte garde sa place à l'écran.
                foreach (Node child in entry.Button.GetChildren())
                {
                    child.QueueFree();
                }
            }

            entry.Playable = data.Playable;
            entry.Selected = data.Selected;
            entry.Button.TooltipText = data.Text ?? data.Card.Definition.Description;
            Decorate?.Invoke(entry.Button, data);
        }

        // Ordre d'affichage = ordre de la main (les cartes de droite passent devant).
        for (int i = 0; i < _entries.Count; i++)
        {
            MoveChild(_entries[i].Button, -1);
        }
    }

    public override void _Process(double delta)
    {
        UpdateDrag();

        int count = _entries.Count;
        float t = 1f - Mathf.Exp(-Smoothing * (float)delta);
        int firstStance = _entries.FindIndex(e => e.Card.Definition.IsStance);
        float gap = firstStance > 0 ? StanceGap : 0f;
        float spacing = count <= 1 ? 0f : Mathf.Min(CardSize.X * RestScale * 0.92f, (Size.X - CardSize.X - gap) / (count - 1));
        int hoveredIndex = _hovered is null ? -1 : _entries.IndexOf(_hovered);

        for (int i = 0; i < count; i++)
        {
            Entry entry = _entries[i];
            float offset = i - (count - 1) / 2f;
            var target = new Vector2(Size.X / 2f + offset * spacing + (firstStance <= 0 ? 0f : i < firstStance ? -gap / 2f : gap / 2f), Size.Y - CardSize.Y + Mathf.Abs(offset) * Mathf.Abs(offset) * ArcDrop);
            float rotation = Mathf.DegToRad(offset * FanDegrees);
            float scale = RestScale;

            if (hoveredIndex >= 0 && i != hoveredIndex)
            {
                // Les voisines s'écartent, d'autant moins qu'elles sont loin de la carte survolée.
                int distance = i - hoveredIndex;
                target.X += Mathf.Sign(distance) * 46f / Mathf.Abs(distance);
            }

            if (entry == _hovered || (entry == _pressed && _dragging))
            {
                target.Y -= HoverLift;
                rotation = 0f;
                scale = HoverScale;
            }
            else if (entry.Selected)
            {
                target.Y -= SelectedLift;
                rotation = 0f;
            }

            if (entry.Shake > 0)
            {
                entry.Shake = Math.Max(0, entry.Shake - delta);
                target.X += Mathf.Sin((float)entry.Shake * 70f) * 9f * (float)(entry.Shake / 0.3);
            }

            entry.Position = entry.Position.Lerp(target, t);
            entry.Rotation = Mathf.Lerp(entry.Rotation, rotation, t);
            entry.Scale = Mathf.Lerp(entry.Scale, scale, t);

            Button button = entry.Button;
            button.Size = CardSize;
            // Pivot en bas au centre : la carte pivote et grandit depuis sa base, comme tenue en main.
            button.PivotOffset = new Vector2(CardSize.X / 2f, CardSize.Y);
            button.Position = entry.Position - new Vector2(CardSize.X / 2f, 0f);
            button.Rotation = entry.Rotation;
            button.Scale = Vector2.One * entry.Scale;
            button.ZIndex = entry == _hovered ? 10 : entry.Selected ? 5 : 0;
            button.Modulate = entry.Playable || !_interactive ? Colors.White : new Color(0.62f, 0.62f, 0.66f);
        }

        QueueRedraw();
    }

    /// <summary>Trait de la carte sélectionnée (ou glissée) jusqu'à la souris.</summary>
    public override void _Draw()
    {
        Entry? source = _dragging ? _pressed : _entries.FirstOrDefault(e => e.Selected);
        if (source is null || !_interactive)
        {
            return;
        }

        // Une cible accrochée passe toujours avant la souris, même tout en bas, près de la main.
        Vector2 mouse = Aim is { } locked ? GetGlobalTransformWithCanvas().AffineInverse() * locked.Point : GetLocalMousePosition();
        Color color = Aim is not { } aim ? ArrowColor : aim.Valid ? ArrowLocked : ArrowRefused;
        // Le bord haut de la carte telle qu'on la voit (elle rapetisse depuis sa base) : la flèche en sort, elle ne part pas du vide.
        Vector2 start = source.Position + new Vector2(0f, CardSize.Y * (1f - source.Scale) + 6f);
        // Pas de flèche tant que la souris est sur la main : elle vise le terrain.
        if (Aim is null && mouse.Y > Size.Y - CardSize.Y * 0.8f)
        {
            return;
        }

        // Elle quitte la carte tout droit et arrive par en dessous, sans grande cloche : le regard va de la main à la cible.
        bool aimed = Aim is not null;
        Vector2 end = aimed ? mouse + new Vector2(0f, 26f) : mouse;
        float reach = start.DistanceTo(end);
        if (reach < 30f)
        {
            return; // la souris est sur la carte : la pointe n'aurait pas de sens où regarder
        }

        Vector2 leave = start - new Vector2(0f, reach * 0.42f);
        Vector2 arrive = end + new Vector2(0f, Mathf.Min(120f, reach * 0.3f));
        const int steps = 32;
        const float headLength = 24f;
        var path = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            path[i] = start.BezierInterpolate(leave, arrive, end, i / (float)steps);
        }

        // Le trait s'arrête à la base de la pointe : il ne doit pas en dépasser.
        Vector2 heading = (end - end.BezierInterpolate(arrive, arrive, start, 0.12f)).Normalized();
        Vector2 neck = end - heading * headLength;
        for (int i = 0; i <= steps; i++)
        {
            path[i] += (neck - end) * (i / (float)steps);
        }

        DrawBrushStroke(path, ArrowShadow, 5f);
        DrawBrushStroke(path, color, 0f);
        Vector2 side = heading.Orthogonal();
        // Pointe effilée, creusée à l'arrière, comme un fer de flèche.
        DrawColoredPolygon(new[] { end + heading * 2f, neck - heading * 7f + side * 12f, neck, neck - heading * 7f - side * 12f }, color);
        if (aimed)
        {
            DrawArc(mouse, 24f, 0f, Mathf.Tau, 40, color, 2.5f, true);
        }
    }

    /// <summary>Un trait de pinceau : à peine visible à la carte, plein près de la cible.</summary>
    private void DrawBrushStroke(Vector2[] path, Color color, float halo)
    {
        for (int i = 1; i < path.Length; i++)
        {
            float u = i / (float)(path.Length - 1);
            DrawLine(path[i - 1], path[i], color with { A = color.A * Mathf.Min(1f, 0.15f + u * 1.3f) }, Mathf.Lerp(1.5f, 6.5f, u) + halo, true);
        }
    }

    private Entry Create(CombatHud.HandCard data)
    {
        var button = new Button
        {
            ThemeTypeVariation = data.Card.Definition.Kind == CardKind.Status ? "StatusCardButton" : "CardButton",
            FocusMode = FocusModeEnum.None,
            Size = CardSize,
        };
        // Arrive depuis la pioche (en bas à gauche), un peu tournée.
        var entry = new Entry
        {
            Card = data.Card,
            Button = button,
            Position = new Vector2(-CardSize.X, Size.Y + 40f),
            Rotation = Mathf.DegToRad(-25f),
            Scale = 0.5f,
        };
        button.MouseEntered += () =>
        {
            _hovered = entry;
            Game.Instance.Audio.PlayUi(UiSound.Hover);
        };
        button.MouseExited += () =>
        {
            if (_hovered == entry)
            {
                _hovered = null;
            }
        };
        button.ButtonDown += () =>
        {
            _pressed = entry;
            _pressPosition = GetViewport().GetMousePosition();
            _dragging = false;
        };
        button.Pressed += () => OnPressed(entry);
        AddChild(button);
        return entry;
    }

    private void OnPressed(Entry entry)
    {
        // Un lâcher après un glissement n'est pas un clic.
        if (_dragging || !_interactive)
        {
            return;
        }

        if (!entry.Playable)
        {
            Refuse(entry);
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Select);
        _lastActivated = entry.Card;
        CardPressed?.Invoke(entry.Card);
    }

    /// <summary>Glisser-déposer : une carte tirée de la main vise le terrain.</summary>
    private void UpdateDrag()
    {
        if (_pressed is null)
        {
            return;
        }

        bool held = Input.IsMouseButtonPressed(MouseButton.Left);
        Vector2 mouse = GetViewport().GetMousePosition();
        if (held && !_dragging && _interactive && mouse.DistanceTo(_pressPosition) > DragThreshold)
        {
            if (!_pressed.Playable)
            {
                Refuse(_pressed);
                _pressed = null;
                return;
            }

            _dragging = true;
            _lastActivated = _pressed.Card;
            CardDragStarted?.Invoke(_pressed.Card);
        }

        if (held)
        {
            return;
        }

        Entry released = _pressed;
        bool wasDragging = _dragging;
        _pressed = null;
        if (wasDragging && (Aim is not null || GetLocalMousePosition().Y < Size.Y - CardSize.Y * 0.8f))
        {
            CardDropped?.Invoke(released.Card, mouse);
        }

        // Le drapeau tombe à l'image suivante : le signal « Pressed » du même lâcher l'a vu.
        Callable.From(() => _dragging = false).CallDeferred();
    }

    private static void Refuse(Entry entry)
    {
        entry.Shake = 0.3;
        Game.Instance.Audio.PlayUi(UiSound.Error);
    }

    /// <summary>Sortie d'une carte : jouée, elle file vers le haut ; défaussée, elle glisse à droite.</summary>
    private void Leave(Entry entry, bool played)
    {
        if (_hovered == entry)
        {
            _hovered = null;
        }

        Button button = entry.Button;
        button.MouseFilter = MouseFilterEnum.Ignore;
        button.ZIndex = 20;
        Vector2 destination = played
            ? new Vector2(Size.X / 2f - CardSize.X / 2f, -260f)
            : new Vector2(Size.X + CardSize.X, Size.Y);
        Tween tween = button.CreateTween().SetParallel();
        tween.TweenProperty(button, "position", destination, played ? 0.32 : 0.4).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(button, "scale", Vector2.One * (played ? 0.55f : 0.5f), 0.32);
        tween.TweenProperty(button, "rotation", played ? 0f : Mathf.DegToRad(30f), 0.32);
        tween.TweenProperty(button, "modulate:a", 0f, 0.3).SetDelay(0.1);
        tween.Chain().TweenCallback(Callable.From(button.QueueFree));
        if (played)
        {
            _lastActivated = null;
        }
    }
}
