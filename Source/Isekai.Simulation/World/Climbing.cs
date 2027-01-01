using System;
using System.Collections.Generic;
using System.Numerics;

namespace Isekai.Simulation.World;

/// <summary>Une prise où poser le pied : un disque plat. Sur une prise de repos, on reprend après une chute.</summary>
public readonly record struct Ledge(Vector3 Top, float Radius, bool IsRest = false);

/// <summary>Un morceau de la paroi : un cylindre debout, qu'on ne traverse pas.</summary>
public readonly record struct Drum(Vector3 Center, float Radius, float Half);

/// <summary>Un parcours posé dans le monde, du sol au sommet (sa dernière prise). La hauteur est Y.</summary>
public sealed record ClimbCourse(IReadOnlyList<Ledge> Ledges, IReadOnlyList<Drum> Drums)
{
    public Ledge Summit => Ledges[^1];
}

/// <summary>Ce qui vient d'arriver au corps qui saute.</summary>
public enum JumpEvent
{
    None,
    Leapt,
    Landed,

    /// <summary>Tombé de trop haut : on le reprend à sa dernière prise de repos.</summary>
    Lost,
}

/// <summary>
/// Le corps du héros quand il saute ou grimpe (demande de l'auteur, 01/01/2027) : pesanteur, prises, paroi. Aucune blessure,
/// aucun chrono.
/// </summary>
/// <remarks>
/// Tout est réglé pour pardonner : on peut sauter un instant après avoir quitté le bord, demander le saut un instant avant de
/// toucher le sol, et une prise manquée de peu se rattrape (<see cref="StepUp"/>). Les mêmes nombres sont dans
/// Tools/blender/parcours.py, qui bâtit les prises à leur mesure.
/// </remarks>
public sealed class Climber
{
    public const float Gravity = 19f, LeapHeight = 1.35f, StepUp = 0.35f, Tall = 1.7f, Body = 0.4f, Thickness = 0.5f;

    /// <summary>On tient encore sur le bord avec la moitié du pied dehors.</summary>
    public const float Grip = 0.22f;

    /// <summary>Plus bas que cela sous la dernière prise, la chute est perdue.</summary>
    public const float LostAfter = 3.5f;

    private const float Coyote = 0.13f, Memory = 0.15f;

    private float _sinceSupport, _asked = float.PositiveInfinity, _stoodAt;
    private bool _leapt;

    public float Fall { get; private set; }

    public bool Aloft { get; private set; }

    /// <summary>La prise qui le porte ; -1 au sol ou en l'air.</summary>
    public int On { get; private set; } = -1;

    /// <summary>La dernière prise de repos atteinte depuis le sol ; -1 s'il n'y en a pas encore.</summary>
    public int Rest { get; private set; } = -1;

    /// <summary>A quitté le sol par les prises, et n'y est pas encore redescendu.</summary>
    public bool Climbing { get; private set; }

    public void AskLeap() => _asked = 0f;

    /// <summary>Un saut vient d'être demandé.</summary>
    public bool Wants => _asked <= Memory;

    /// <summary>Le corps est posé d'autorité : au sol, ou sur une prise (raccourci, reprise).</summary>
    public void Place(int ledge, float height, int rest)
    {
        (On, Rest, Climbing, Aloft, Fall, _sinceSupport, _asked, _stoodAt, _leapt) = (ledge, rest, ledge >= 0, false, 0f, 0f, float.PositiveInfinity, height, false);
    }

    /// <summary>
    /// Une image : <paramref name="from"/> est le corps, <paramref name="wish"/> l'endroit (à plat) où ses pas le mènent,
    /// <paramref name="ground"/> la hauteur du sol en un point.
    /// </summary>
    public (Vector3 At, JumpEvent Event) Step(ClimbCourse? course, Vector3 from, Vector2 wish, float dt, Func<Vector2, float> ground)
    {
        _asked += dt;
        JumpEvent happened = JumpEvent.None;
        if (_asked <= Memory && !_leapt && (!Aloft || _sinceSupport <= Coyote))
        {
            (Fall, Aloft, _leapt, On, _asked) = (MathF.Sqrt(2f * Gravity * LeapHeight), true, true, -1, float.PositiveInfinity);
            happened = JumpEvent.Leapt;
        }

        Vector2 flat = course is null ? wish : PushedOut(course, wish, from.Y);
        float floor = ground(flat);
        if (!Aloft)
        {
            _sinceSupport = 0f;
            int under = Support(course, flat, from.Y + StepUp, from.Y - StepUp);
            if (under >= 0 && course!.Ledges[under].Top.Y >= floor)
            {
                Stand(course, under);
                return (new Vector3(flat.X, course.Ledges[under].Top.Y, flat.Y), happened);
            }

            if (On < 0 || from.Y - floor <= StepUp)
            {
                // Sur le relief, on suit la pente comme toujours.
                Ground(floor);
                return (new Vector3(flat.X, floor, flat.Y), happened);
            }

            (Aloft, Fall, On, _leapt) = (true, 0f, -1, false);
        }

        _sinceSupport += dt;
        float y = from.Y + (Fall * dt) - (Gravity * dt * dt / 2f);
        Fall -= Gravity * dt;
        if (Fall > 0f)
        {
            if (course is not null && Ceiling(course, flat, from.Y, y) is { } roof)
            {
                (y, Fall) = (roof, 0f);
            }

            return (new Vector3(flat.X, MathF.Max(y, floor), flat.Y), happened);
        }

        int ledge = Support(course, flat, from.Y + StepUp, y);
        if (ledge >= 0 && course!.Ledges[ledge].Top.Y >= floor)
        {
            Stand(course, ledge);
            return (new Vector3(flat.X, course.Ledges[ledge].Top.Y, flat.Y), JumpEvent.Landed);
        }

        if (y <= floor)
        {
            Ground(floor);
            return (new Vector3(flat.X, floor, flat.Y), JumpEvent.Landed);
        }

        return (new Vector3(flat.X, y, flat.Y), Climbing && Rest >= 0 && y < _stoodAt - LostAfter ? JumpEvent.Lost : happened);
    }

    private void Stand(ClimbCourse course, int ledge)
    {
        (On, Climbing, Aloft, Fall, _leapt, _stoodAt) = (ledge, true, false, 0f, false, course.Ledges[ledge].Top.Y);
        if (course.Ledges[ledge].IsRest && (Rest < 0 || course.Ledges[ledge].Top.Y > course.Ledges[Rest].Top.Y))
        {
            Rest = ledge;
        }
    }

    private void Ground(float height) => (On, Rest, Climbing, Aloft, Fall, _leapt, _stoodAt) = (-1, -1, false, false, 0f, false, height);

    /// <summary>La plus haute prise sous les pieds, entre ces deux hauteurs.</summary>
    private static int Support(ClimbCourse? course, Vector2 at, float highest, float lowest)
    {
        int best = -1;
        for (int i = 0; course is not null && i < course.Ledges.Count; i++)
        {
            Ledge ledge = course.Ledges[i];
            if (ledge.Top.Y <= highest && ledge.Top.Y >= lowest && Away(ledge.Top, at) <= ledge.Radius + Grip && (best < 0 || ledge.Top.Y > course.Ledges[best].Top.Y))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>La tête cogne sous une prise : la hauteur où les pieds s'arrêtent.</summary>
    private static float? Ceiling(ClimbCourse course, Vector2 at, float before, float after)
    {
        foreach (Ledge ledge in course.Ledges)
        {
            float roof = ledge.Top.Y - Thickness - Tall;
            if (before <= roof && after > roof && Away(ledge.Top, at) < ledge.Radius)
            {
                return roof;
            }
        }

        return null;
    }

    /// <summary>Le corps écarté de la paroi, et du flanc des prises trop hautes pour le pied.</summary>
    private static Vector2 PushedOut(ClimbCourse course, Vector2 at, float feet)
    {
        foreach (Drum drum in course.Drums)
        {
            if (drum.Center.Y + drum.Half > feet + StepUp && drum.Center.Y - drum.Half < feet + Tall)
            {
                at = Out(at, drum.Center, drum.Radius + Body);
            }
        }

        foreach (Ledge ledge in course.Ledges)
        {
            if (feet < ledge.Top.Y - StepUp && feet + Tall > ledge.Top.Y - Thickness)
            {
                at = Out(at, ledge.Top, ledge.Radius + Grip + 0.02f);
            }
        }

        return at;
    }

    private static Vector2 Out(Vector2 at, Vector3 center, float room)
    {
        Vector2 way = at - new Vector2(center.X, center.Z);
        float far = way.Length();
        return far >= room ? at : far < 1e-4f ? at + new Vector2(room, 0f) : at + (way / far * (room - far));
    }

    private static float Away(Vector3 center, Vector2 at) => Vector2.Distance(new Vector2(center.X, center.Z), at);
}
