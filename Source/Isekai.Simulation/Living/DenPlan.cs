using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Living;

/// <summary>Un morceau de souterrain posé au bout du précédent.</summary>
/// <param name="Model">Nom du modèle (<c>den_room_a</c>…).</param>
/// <param name="At">Position au sol : le centre d'une salle, l'entrée d'un couloir.</param>
/// <param name="Yaw">Orientation (rad) ; à 0, on s'enfonce vers −Z.</param>
public sealed record DenPiece(string Model, Vector2 At, float Yaw);

/// <summary>Un objet posé dans le souterrain.</summary>
/// <param name="Model">Nom du modèle.</param>
/// <param name="At">Position au sol.</param>
/// <param name="Yaw">Orientation (rad).</param>
/// <param name="Radius">Place qu'il prend ; 0 : on marche dessus.</param>
public sealed record DenProp(string Model, Vector2 At, float Yaw, float Radius);

/// <summary>Une salle gardée.</summary>
/// <param name="Center">Centre.</param>
/// <param name="Radius">Rayon praticable.</param>
/// <param name="Guards">Où se tiennent ses bandits ; dans l'antre, le premier est le chef.</param>
/// <param name="Lair">C'est l'antre du chef.</param>
public sealed record DenRoom(Vector2 Center, float Radius, IReadOnlyList<Vector2> Guards, bool Lair);

/// <summary>
/// Le plan d'un repaire de bandits : une entrée, deux salles, l'antre du chef, et des couloirs qui tournent.
/// Il vient de la graine et du numéro du repaire : deux joueurs y trouvent les mêmes salles, et le même
/// repaire ne change pas quand on y retourne.
/// </summary>
/// <remarks>
/// Repère : (x, z) en mètres, l'entrée au centre, comme dans Godot. Les cotes sont celles des modèles de
/// <c>Tools/blender/generer_route.py</c>.
/// </remarks>
public sealed class DenPlan
{
    /// <summary>Demi-largeur d'un couloir où l'on peut marcher.</summary>
    private const float HallHalf = 1.05f;

    /// <summary>Ce qu'un corps garde de distance avec un mur.</summary>
    private const float Skin = 0.75f;

    private static readonly float Turn = MathF.PI * 38 / 180;

    private readonly List<(Vector2 A, Vector2 B)> _halls = new();
    private readonly List<(Vector2 At, float Radius)> _floors = new();
    private readonly List<DenPiece> _pieces = new();
    private readonly List<DenProp> _props = new();
    private readonly List<DenRoom> _rooms = new();

    private DenPlan()
    {
    }

    public IReadOnlyList<DenPiece> Pieces => _pieces;

    public IReadOnlyList<DenProp> Props => _props;

    /// <summary>Les salles gardées, de l'entrée vers le fond ; la dernière est l'antre.</summary>
    public IReadOnlyList<DenRoom> Rooms => _rooms;

    /// <summary>Où l'on arrive, et d'où l'on repart.</summary>
    public Vector2 Entrance => new(0, 2.6f);

    /// <summary>Le coffre du chef.</summary>
    public Vector2 Chest { get; private set; }

    /// <param name="seed">Graine du monde.</param>
    /// <param name="number">Numéro du repaire.</param>
    /// <param name="strength">Bandits qui y vivent, chef compris.</param>
    public static DenPlan For(int seed, int number, int strength)
    {
        SeededRandom random = Draw.For(seed, "den", number);
        var plan = new DenPlan();
        plan._pieces.Add(new DenPiece("den_entry", Vector2.Zero, 0));
        plan._floors.Add((Vector2.Zero, 4.5f - Skin));

        int men = Math.Max(2, strength - 1);
        int inLair = men >= 6 ? 2 : men >= 4 ? 1 : 0;
        int first = (men - inLair + 1) / 2;
        int[] guards = { first, men - inLair - first, inLair + 1 };
        string[] rooms = random.Next(0, 2) == 0 ? new[] { "den_room_a", "den_room_b", "den_lair" } : new[] { "den_room_b", "den_room_a", "den_lair" };

        // Le bout du souterrain : où l'on en est, et vers où l'on regarde.
        Vector2 at = Forward(0) * 4.243f;
        float yaw = 0;
        plan._halls.Add((Vector2.Zero, at));
        for (int i = 0; i < rooms.Length; i++)
        {
            // Un couloir qui tourne, sans jamais revenir sur ses pas : le souterrain ne se recoupe pas.
            int way = random.Next(0, 3) - 1;
            if (Math.Abs(yaw + (way * Turn)) > Turn * 1.1f)
            {
                way = 0;
            }

            plan._pieces.Add(new DenPiece(way switch { 1 => "den_bend_left", -1 => "den_bend_right", _ => "den_straight" }, at, yaw));
            if (way == 0)
            {
                Vector2 end = at + (Forward(yaw) * 6f);
                plan._halls.Add((at, end));
                at = end;
            }
            else
            {
                // La courbe, en trois segments.
                Vector2 before = at;
                for (int k = 1; k <= 3; k++)
                {
                    float a = Turn * k / 3f;
                    float r = 5.5713f / MathF.Sin(Turn);
                    Vector2 point = at + Rotate(new Vector2(-way * r * (1 - MathF.Cos(a)), -r * MathF.Sin(a)), yaw);
                    plan._halls.Add((before, point));
                    before = point;
                }

                at = before;
                yaw += way * Turn;
            }

            (float radius, float door) = rooms[i] switch { "den_room_a" => (5.5f, 5.292f), "den_room_b" => (6.2f, 6.016f), _ => (7f, 6.837f) };
            Vector2 center = at + (Forward(yaw) * door);
            plan._pieces.Add(new DenPiece(rooms[i], center, yaw));
            plan._floors.Add((center, radius - Skin));
            plan._halls.Add((at, center));
            Vector2 exit = center + (Forward(yaw) * door);
            bool lair = i == rooms.Length - 1;
            if (!lair)
            {
                plan._halls.Add((center, exit));
            }

            plan.Furnish(rooms[i], center, radius, yaw, random);
            var posts = new List<Vector2>();
            for (int g = 0; g < guards[i]; g++)
            {
                // Le chef au milieu, devant son trône ; les autres en éventail, au fond de la salle.
                float spread = lair && g == 0 ? 0 : ((g % 2 == 0 ? 1 : -1) * (0.55f + (0.35f * (g / 2)))) + (lair ? 0 : random.Next(-10, 11) / 100f);
                float away = lair && g == 0 ? 2.6f : 2.9f;
                Vector2 post = center + Rotate(Forward(spread) * away, yaw);
                posts.Add(plan.Settle(post, center));
            }

            plan._rooms.Add(new DenRoom(center, radius, posts, lair));
            at = exit;
        }

        return plan;
    }

    /// <summary>Vers où l'on avance avec cette orientation.</summary>
    public static Vector2 Forward(float yaw) => new(-MathF.Sin(yaw), -MathF.Cos(yaw));

    private static Vector2 Rotate(Vector2 v, float yaw)
    {
        // Même sens que la rotation autour de Y dans Godot.
        (float sin, float cos) = MathF.SinCos(yaw);
        return new Vector2((v.X * cos) + (v.Y * sin), (-v.X * sin) + (v.Y * cos));
    }

    private void Furnish(string room, Vector2 center, float radius, float yaw, IRandom random)
    {
        void Put(string model, float x, float z, float turn, float size) => _props.Add(new DenProp(model, center + Rotate(new Vector2(x, z), yaw), yaw + turn, size));
        switch (room)
        {
            case "den_room_a":
                // Le dortoir : des paillasses le long du mur, de quoi manger au milieu du désordre.
                Put("den_bedroll", -3.6f, 0.9f, 1.3f, 0);
                Put("den_bedroll", -3.7f, -1.5f, 1.8f, 0);
                Put("den_bedroll", 3.7f, -1.2f, -1.4f, 0);
                Put("crate", 3.5f, 1.7f, 0.3f, 0.55f);
                Put("sack", 2.9f, 2.6f, random.Next(0, 6), 0.45f);
                break;
            case "den_room_b":
                // La réserve : la mare et les piliers font partie de la salle.
                Put(string.Empty, -2.6f, 2.9f, 0, 1.5f);
                Put(string.Empty, -2.4f, -0.9f, 0, 0.75f);
                Put(string.Empty, 2.3f, 0.7f, 0, 0.75f);
                Put("crate", 4.2f, -1.9f, 0.5f, 0.55f);
                Put("crate", 4.4f, -0.8f, 0.1f, 0.55f);
                Put("sack", 3.5f, -2.7f, random.Next(0, 6), 0.45f);
                break;
            default:
                Put("den_throne", 0, -radius + 1.7f, MathF.PI, 0.8f);
                Put("den_chest", 2.4f, -radius + 2.4f, MathF.PI + 0.5f, 0.6f);
                Chest = _props[^1].At;
                Put("crate", -4.4f, -2.2f, 0.4f, 0.55f);
                Put("sack", -3.7f, -3.1f, 1, 0.45f);
                Put("den_bedroll", -4.6f, 1.6f, 1.5f, 0);
                break;
        }
    }

    /// <summary>Peut-on se tenir là ?</summary>
    public bool IsWalkable(Vector2 at)
        => (_floors.Any(f => Vector2.Distance(at, f.At) <= f.Radius) || _halls.Any(h => Distance(at, h.A, h.B) <= HallHalf))
            && _props.All(p => p.Radius <= 0 || Vector2.Distance(at, p.At) >= p.Radius + 0.35f);

    /// <summary>
    /// Un pas dans le souterrain : tout droit si c'est libre, sinon le long de l'obstacle.
    /// </summary>
    public Vector2 Step(Vector2 from, Vector2 move)
    {
        // Un mur courbe ne se longe pas en suivant les axes : on essaie des directions de plus en plus écartées.
        foreach (float turn in new[] { 0f, 0.35f, -0.35f, 0.75f, -0.75f, 1.15f, -1.15f, 1.45f, -1.45f })
        {
            Vector2 to = from + (Rotate(move, turn) * MathF.Cos(turn));
            if (IsWalkable(to))
            {
                return to;
            }
        }

        return from;
    }

    /// <summary>La salle où se trouve ce point.</summary>
    public DenRoom? RoomAt(Vector2 at) => _rooms.FirstOrDefault(r => Vector2.Distance(at, r.Center) <= r.Radius);

    private Vector2 Settle(Vector2 wanted, Vector2 center)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector2 at = Vector2.Lerp(wanted, center, i / 10f);
            if (IsWalkable(at))
            {
                return at;
            }
        }

        return center;
    }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 way = b - a;
        float t = way.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, way) / way.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + (way * t));
    }
}
