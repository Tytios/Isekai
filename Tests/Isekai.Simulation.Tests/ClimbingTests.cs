using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ClimbingTests
{
    private const float Dt = 1f / 60f;

    private static readonly ClimbCourse Two = new(new[] { new Ledge(new(0, 1, 0), 1f, true), new Ledge(new(2.4f, 2, 0), 1f), new Ledge(new(4.8f, 3, 0), 1f) }, Array.Empty<Drum>());

    public static IEnumerable<object[]> Courses() => new[] { "tree", "tower", "arch", "needle", "stones" }.Select(n => new object[] { n });

    [Fact]
    public void AJumpGoesUpAndComesBackWhereItStarted()
    {
        var body = new Climber();
        body.Place(-1, 0f, -1);
        body.AskLeap();
        Vector3 at = Vector3.Zero;
        float top = 0f;
        int frames = 0;
        do
        {
            (at, _) = body.Step(null, at, Vector2.Zero, Dt, _ => 0f);
            top = MathF.Max(top, at.Y);
        }
        while (body.Aloft && ++frames < 200);
        Assert.InRange(top, 1.25f, 1.4f);
        Assert.InRange(frames * Dt, 0.6f, 0.9f);
        Assert.Equal(0f, at.Y);
    }

    [Fact]
    public void ALateAndAnEarlyPressBothCount()
    {
        var body = new Climber();
        body.Place(0, 1f, 0);
        // Un pas dans le vide, puis le saut trois images plus tard.
        Vector3 at = new(1.5f, 1f, 0f);
        for (int i = 0; i < 3; i++)
        {
            (at, _) = body.Step(Two with { Ledges = Two.Ledges.Take(1).ToArray() }, at, new Vector2(1.5f, 0f), Dt, _ => 0f);
        }

        Assert.True(body.Aloft);
        body.AskLeap();
        Assert.Equal(JumpEvent.Leapt, body.Step(null, at, Vector2.Zero, Dt, _ => 0f).Event);

        body.Place(-1, 0f, -1);
        body.AskLeap();
        at = Vector3.Zero;
        bool asked = false, again = false;
        for (int i = 0; i < 70 && !again; i++)
        {
            (at, JumpEvent what) = body.Step(null, at, Vector2.Zero, Dt, _ => 0f);
            if (!asked && body.Fall < 0f && at.Y < 0.5f)
            {
                body.AskLeap();
                asked = true;
            }

            again = asked && what == JumpEvent.Leapt;
        }

        Assert.True(again);
    }

    [Fact]
    public void NobodyJumpsTwiceInTheAir()
    {
        var body = new Climber();
        body.Place(-1, 0f, -1);
        body.AskLeap();
        (Vector3 at, _) = body.Step(null, Vector3.Zero, Vector2.Zero, Dt, _ => 0f);
        body.AskLeap();
        Assert.Equal(JumpEvent.None, body.Step(null, at, Vector2.Zero, Dt, _ => 0f).Event);
    }

    [Fact]
    public void AHighFallIsLostAndALowOneIsNot()
    {
        var course = new ClimbCourse(new[] { new Ledge(new(0, 10, 0), 1f, true) }, Array.Empty<Drum>());
        Assert.Equal(JumpEvent.Lost, FallFrom(course, 10f, 0));
        // Sans prise de repos, on touche simplement le sol.
        Assert.Equal(JumpEvent.Landed, FallFrom(course, 10f, -1));
        Assert.Equal(JumpEvent.Landed, FallFrom(course with { Ledges = new[] { new Ledge(new(0, 3, 0), 1f, true) } }, 3f, 0));
    }

    [Fact]
    public void AWallStopsTheBodyAndACeilingTheHead()
    {
        var wall = new ClimbCourse(new[] { new Ledge(new(50, 1, 0), 1f) }, new[] { new Drum(new(3, 1, 0), 1f, 1f) });
        var body = new Climber();
        body.Place(-1, 0f, -1);
        Vector3 at = Vector3.Zero;
        for (int i = 0; i < 120; i++)
        {
            (at, _) = body.Step(wall, at, new Vector2(at.X + 0.07f, 0f), Dt, _ => 0f);
        }

        Assert.InRange(at.X, 1.5f, 1.65f);

        var roof = new ClimbCourse(new[] { new Ledge(new(0, 2.6f, 0), 1f) }, Array.Empty<Drum>());
        body.Place(-1, 0f, -1);
        body.AskLeap();
        at = Vector3.Zero;
        float top = 0f;
        for (int i = 0; i < 60; i++)
        {
            (at, _) = body.Step(roof, at, Vector2.Zero, Dt, _ => 0f);
            top = MathF.Max(top, at.Y);
        }

        Assert.InRange(top, 0.3f, 0.45f);
        Assert.Equal(0f, at.Y);
    }

    /// <summary>Le vrai parcours de chaque repère, du sol au sommet, au pas le plus lent, puis en courant.</summary>
    [Theory]
    [MemberData(nameof(Courses))]
    public void EveryLandmarkCanBeClimbed(string name)
    {
        ClimbCourse course = Read(name);
        Assert.InRange(course.Ledges.Count, 15, 34);
        Assert.Contains(course.Ledges, l => l.IsRest);
        foreach (float speed in new[] { 3.6f, 4.2f, 6.2f })
        {
            (bool done, int stuckAt, float seconds) = Climb(course, speed);
            Assert.True(done, $"{name} à {speed} m/s : bloqué à la prise {stuckAt}");
            Assert.InRange(seconds, 8f, 45f);
        }
    }

    /// <summary>Joue comme quelqu'un de prudent : va au bord, saute, vise le milieu de la prise suivante.</summary>
    private static (bool Done, int StuckAt, float Seconds) Climb(ClimbCourse course, float speed)
    {
        var body = new Climber();
        body.Place(-1, 0f, -1);
        Ledge first = course.Ledges[0];
        Vector2 outward = Vector2.Normalize(Flat(first.Top));
        Vector2 start = Flat(first.Top) + (outward * (first.Radius + 1f));
        Vector3 at = new(start.X, 0f, start.Y);
        float seconds = 0f;
        for (int next = 0; next < course.Ledges.Count; next++)
        {
            Ledge goal = course.Ledges[next];
            bool leapt = false, there = false;
            for (int i = 0; i < 240 && !there; i++, seconds += Dt)
            {
                Vector2 way = Flat(goal.Top) - new Vector2(at.X, at.Z);
                float gap = way.Length() - goal.Radius;
                bool edge = body.On < 0 ? gap < 0.9f : Vector2.Distance(Flat(course.Ledges[body.On].Top), new Vector2(at.X, at.Z)) > course.Ledges[body.On].Radius * 0.6f || gap < 0.5f;
                if (!leapt && !body.Aloft && edge && (goal.Top.Y > at.Y + Climber.StepUp || (body.On >= 0 && Vector2.Distance(Flat(goal.Top), Flat(course.Ledges[body.On].Top)) > goal.Radius + course.Ledges[body.On].Radius + 0.2f)))
                {
                    body.AskLeap();
                    leapt = true;
                }

                Vector2 move = way.Length() < 0.05f ? Vector2.Zero : Vector2.Normalize(way) * MathF.Min(speed * Dt, way.Length());
                (at, JumpEvent what) = body.Step(course, at, new Vector2(at.X, at.Z) + move, Dt, _ => 0f);
                if (what == JumpEvent.Lost)
                {
                    return (false, next, seconds);
                }

                leapt &= body.Aloft;
                there = body.On == next;
            }

            if (!there)
            {
                return (false, next, seconds);
            }
        }

        return (true, -1, seconds);
    }

    private static JumpEvent FallFrom(ClimbCourse course, float height, int rest)
    {
        var body = new Climber();
        body.Place(0, height, rest);
        // Une prise qui n'est pas de repos, quand il ne doit pas y en avoir.
        ClimbCourse seen = rest >= 0 ? course : course with { Ledges = course.Ledges.Select(l => l with { IsRest = false }).ToArray() };
        Vector3 at = new(0f, height, 0f);
        for (int i = 0; i < 300; i++)
        {
            (at, JumpEvent what) = body.Step(seen, at, new Vector2(3f, 0f), Dt, _ => 0f);
            if (what is JumpEvent.Lost or JumpEvent.Landed)
            {
                return what;
            }
        }

        return JumpEvent.None;
    }

    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    private static ClimbCourse Read(string name)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "project.godot")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        string text = File.ReadAllText(Path.Combine(root, "Data", "Climbs", $"landmark_{name}.tres"));
        float[] Numbers(string field) => Regex.Match(text, field + @" = \w+\((.*)\)").Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        int[] rests = Numbers("Rests").Select(r => (int)r).ToArray();
        float[] heights = Numbers("DrumHeights");
        return new ClimbCourse(
            Numbers("Ledges").Chunk(4).Select((l, i) => new Ledge(new(l[0], l[1], l[2]), l[3], rests.Contains(i))).ToArray(),
            Numbers("Drums").Chunk(4).Select((d, i) => new Drum(new(d[0], d[1], d[2]), d[3], heights[i])).ToArray());
    }
}
