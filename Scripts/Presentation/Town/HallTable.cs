using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Une table telle que la scène la décrit (métadonnées <c>seats</c> et <c>shape</c>) : où l'on
/// s'assoit, où l'on pose les plats, d'où l'on sert.
/// </summary>
public sealed class HallTable
{
    private const float Top = 0.76f;
    private const float BarTop = 1.10f;

    private readonly Node3D _node;
    private readonly Vector3[] _seats;
    private readonly Vector3[] _dishes;
    private readonly Vector3[] _sides;

    public HallTable(Node3D node)
    {
        _node = node;
        int seats = node.GetMeta("seats", 1).AsInt32();
        string shape = node.GetMeta("shape", "bench").AsString();
        Kind = shape switch { "stool" => SeatKind.Stool, "corner" => SeatKind.Corner, _ => SeatKind.Table };
        // Distance du centre à la place, demi-largeur du plateau, distance d'où l'on sert.
        (float away, float edge, float reach) = shape switch
        {
            "round" => (0.98f, 0.62f, 0.86f),
            "square" => (0.84f, 0.48f, 0.80f),
            "corner" => (0.72f, 0.36f, 0.62f),
            _ => (0.86f, 0.46f, 0f),
        };
        switch (shape)
        {
            case "stool":
                _seats = new[] { Vector3.Zero };
                _dishes = new[] { new Vector3(0f, BarTop, -0.62f) };
                _sides = _seats;
                break;
            case "bench" or "half":
                // On commence par les places face à face : deux amis ne s'assoient pas côte à côte, dos à la salle.
                // On est serrés : une épaule d'écart avec son voisin.
                float x = seats > 2 ? 0.32f : 0f;
                _seats = new Vector3[] { new(-x, 0f, away), new(-x, 0f, -away), new(x, 0f, away), new(x, 0f, -away) }.Take(seats).ToArray();
                _dishes = _seats.Select(s => new Vector3(s.X, Top, Mathf.Sign(s.Z) * (edge - 0.16f))).ToArray();
                // Une demi-tablée : l'autre bout de la table est à d'autres gens, on ne sert que du sien (+X).
                _sides = shape == "half" ? new Vector3[] { new(1.02f, 0f, 0f) } : new Vector3[] { new(-1.28f, 0f, 0f), new(1.28f, 0f, 0f) };
                break;
            default:
                _seats = new Vector3[] { new(0f, 0f, away), new(0f, 0f, -away), new(away, 0f, 0f), new(-away, 0f, 0f) }.Take(seats).ToArray();
                _dishes = _seats.Select(s => (s.Normalized() * (edge - 0.17f)) + (Vector3.Up * Top)).ToArray();
                _sides = new Vector3[] { new(-reach, 0f, reach), new(reach, 0f, reach), new(-reach, 0f, -reach), new(reach, 0f, -reach) };
                break;
        }
    }

    public SeatKind Kind { get; }

    public int Seats => _seats.Length;

    public Vector3 Seat(int seat) => _node.ToGlobal(_seats[seat]);

    /// <summary>Point que regarde celui qui est assis là.</summary>
    public Vector3 Facing(int seat) => _node.ToGlobal(_dishes[seat] with { Y = 0f });

    /// <summary>Où poser ce qu'il a commandé.</summary>
    public Vector3 DishAt(int seat) => _node.ToGlobal(_dishes[seat]);

    /// <summary>Où poser ses affaires, à portée de main.</summary>
    public Vector3 AsideAt(int seat)
    {
        Vector3 forward = (_dishes[seat] - _seats[seat]) with { Y = 0f };
        Vector3 right = forward.Normalized().Cross(Vector3.Up);
        return _node.ToGlobal(_dishes[seat] + (right * (Kind == SeatKind.Corner ? 0.20f : 0.25f)));
    }

    /// <summary>D'où servir cette place : le côté de la table le plus proche, jamais par-dessus un client.</summary>
    public Vector3 ServeFrom(int seat, Vector3 coming)
        => _sides.Select(s => _node.ToGlobal(s)).MinBy(s => s.DistanceTo(DishAt(seat)) + (s.DistanceTo(coming) * 0.2f));

    /// <summary>Milieu du plateau.</summary>
    public Vector3 Middle => _node.ToGlobal(Vector3.Up * Top);
}
