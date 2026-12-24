using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.Town;

/// <summary>
/// Une porte à deux battants (enfants <c>Left</c> et <c>Right</c>) qui s'ouvre devant les gens. Celle des
/// cuisines (métadonnée <c>swing</c>) s'ouvre dans les deux sens, puis bat quelques fois avant de se taire.
/// </summary>
public sealed class SwingDoor
{
    private const float OpenAngle = 82f;

    private readonly Node3D _node;
    private readonly Node3D _left;
    private readonly Node3D _right;
    private readonly bool _swings;
    private readonly float _reach;
    private float _angle;
    private float _speed;
    private bool _wanted;

    public SwingDoor(Node3D node)
    {
        _node = node;
        _left = node.GetNode<Node3D>("Left");
        _right = node.GetNode<Node3D>("Right");
        _swings = node.GetMeta("swing", false).AsBool();
        _reach = node.GetMeta("reach", 2.3f).AsSingle();
    }

    /// <summary>Ouverture, de 0 (fermée) à 1.</summary>
    public float Opening => Mathf.Abs(_angle);

    public void Tick(IEnumerable<Vector3> walkers, float delta)
    {
        Vector3? near = walkers.Where(p => p.DistanceTo(_node.GlobalPosition) < _reach).Select(p => (Vector3?)p).FirstOrDefault();
        if (near is not null && !_wanted && Opening < 0.1f)
        {
            Game.Instance.Audio.PlayAt(Sfx.StepWood, _node.GlobalPosition + Vector3.Up, _swings ? -1f : 3f, _swings ? 0.85f : 0.6f);
        }

        if (_swings)
        {
            // Un ressort peu amorti. Une fois poussée, elle garde son sens jusqu'à ce qu'on soit passé.
            float target = near is not { } from ? 0f : _wanted ? Mathf.Sign(_angle) : _node.ToLocal(from).Z > 0f ? -1f : 1f;
            float step = Mathf.Min(delta, 0.05f);
            _speed += (((target - _angle) * 55f) - (_speed * (near is null ? 2.4f : 9f))) * step;
            _angle = Mathf.Clamp(_angle + (_speed * step), -1.1f, 1.1f);
        }
        else
        {
            _angle = Mathf.MoveToward(_angle, near is null ? 0f : 1f, delta * (near is null ? 1.4f : 2.6f));
        }

        _wanted = near is not null;
        float angle = (_swings ? _angle : Mathf.SmoothStep(0f, 1f, _angle)) * OpenAngle;
        _left.RotationDegrees = new Vector3(0f, angle, 0f);
        _right.RotationDegrees = new Vector3(0f, 180f - angle, 0f);
    }
}
