using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.Combat;

/// <summary>Ce qui traîne sur le terrain : posé sur une case dorée, il saute dans la main du héros qui y passe.</summary>
public partial class CombatController
{
    private const double FindJumpSeconds = 0.22;

    private readonly Dictionary<HexCoord, Node3D> _finds = new();

    /// <summary>Le bruit d'un objet de la ceinture quand on s'en sert (<c>null</c> : objet inconnu).</summary>
    public Func<string, Isekai.Core.Sfx?>? SoundOfItem { get; set; }

    private bool _itemSounded;

    /// <summary>Le dernier ennemi veut se rendre : la réponse du joueur (vrai : il peut partir).</summary>
    public Func<Combatant, System.Threading.Tasks.Task<bool>>? Plead { get; set; }

    /// <summary>L'aspect de chaque chose à ramasser, par carte.</summary>
    public IReadOnlyDictionary<string, PackedScene> FindModels { get; set; } = new Dictionary<string, PackedScene>();

    private void LayFinds()
    {
        foreach ((HexCoord cell, Simulation.Cards.CardInstance card) in _session.Litter)
        {
            LayFind(cell, card.Definition.Id);
        }
    }

    private void LayFind(HexCoord cell, string cardId)
    {
        Node3D lying = FindModels.TryGetValue(cardId, out PackedScene? model) ? model.Instantiate<Node3D>() : new Node3D();
        _grid.AddChild(lying);
        lying.GlobalPosition = _grid.OnGround(_grid.CellToWorld(cell));
        // Chacune tournée à sa façon, toujours la même pour une case.
        lying.RotationDegrees = new Vector3(0f, ((cell.Q * 73) + (cell.R * 151)) % 360, 0f);
        _finds[cell] = lying;
    }

    private void SubscribeToFinds(Action<IDisposable> keep)
    {
        // L'événement suit la marche dans la file : quand il arrive, le héros est déjà passé.
        keep(_session.Events.Subscribe<LitterPickedUpEvent>(e => _pending.Enqueue(() => PickUp(e))));
        keep(_session.Events.Subscribe<LitterDroppedEvent>(e => _pending.Enqueue(() =>
        {
            LayFind(e.Cell, e.Card.Id);
            DrawZone();
            return Task.CompletedTask;
        })));
    }

    private Task PickUp(LitterPickedUpEvent e)
    {
        if (_finds.Remove(e.Cell, out Node3D? lying))
        {
            Tween jump = lying.CreateTween().SetParallel();
            jump.TweenProperty(lying, "global_position", _views[e.Combatant].GlobalPosition + (Vector3.Up * 1.1f), FindJumpSeconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            jump.TweenProperty(lying, "scale", Vector3.One * 0.15f, FindJumpSeconds).SetEase(Tween.EaseType.In);
            jump.Chain().TweenCallback(Callable.From(lying.QueueFree));
        }

        DrawZone();
        _views[e.Combatant].ShowFloatingText(e.Card.Name.ToUpperInvariant(), InfoColor);
        Game.Instance.Audio.PlayUi(UiSound.Select);
        return Task.CompletedTask;
    }

    private void ClearFinds()
    {
        _finds.Values.Where(IsInstanceValid).ToList().ForEach(f => f.QueueFree());
        _finds.Clear();
    }

    /// <summary>Va chercher la chose la plus proche qui soit à portée de marche (sondes, captures).</summary>
    public HexCoord? WalkToFind()
    {
        HexCoord? found = _session.Litter.Keys.Where(_reachable.ContainsKey).OrderBy(c => _reachable[c]).ThenBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault();
        if (found is { } cell)
        {
            Walk(cell);
        }

        return found;
    }
}
