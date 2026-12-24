using System;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class DenPlanTests
{
    [Fact]
    public void LeMemeRepaireAToujoursLeMemePlan()
        => Assert.Equal(DenPlan.For(7, 3, 5).Pieces, DenPlan.For(7, 3, 5).Pieces);

    [Fact]
    public void LesSallesNeSeRecoupentJamais()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            DenPlan plan = DenPlan.For(seed, 1, 6);
            var rooms = plan.Rooms.Select(r => (r.Center, r.Radius)).Prepend((Vector2.Zero, 4.5f)).ToList();
            for (int i = 0; i < rooms.Count; i++)
            {
                for (int j = i + 1; j < rooms.Count; j++)
                {
                    Assert.True(Vector2.Distance(rooms[i].Item1, rooms[j].Item1) > rooms[i].Item2 + rooms[j].Item2, $"graine {seed} : salles {i} et {j}");
                }
            }
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    public void OnVaDeLEntreeAuFondEtChacunEstASonPoste(int strength)
    {
        for (int seed = 0; seed < 60; seed++)
        {
            DenPlan plan = DenPlan.For(seed, 2, strength);
            Assert.True(plan.IsWalkable(plan.Entrance));
            Assert.Equal(Math.Max(3, strength), plan.Rooms.Sum(r => r.Guards.Count));
            Assert.All(plan.Rooms.SelectMany(r => r.Guards).Where(g => g.Task is DenTask.Rummage or DenTask.Idle or DenTask.Watch), g => Assert.True(plan.IsWalkable(g.At)));

            // On marche d'une salle à l'autre, en glissant le long de ce qui gêne.
            Vector2 at = plan.Entrance;
            foreach (DenPiece piece in plan.Pieces.Skip(1).Append(new DenPiece("fin", plan.Rooms[^1].Center, 0)))
            {
                for (int i = 0; i < 400 && Vector2.Distance(at, piece.At) > 1.2f; i++)
                {
                    at = plan.Step(at, Vector2.Normalize(piece.At - at) * 0.1f);
                }

                Assert.True(Vector2.Distance(at, piece.At) <= 1.2f, $"graine {seed}, force {strength} : bloqué avant {piece.Model}, à {at}");
            }
        }
    }

    /// <summary>Chaque salle peut se prendre par surprise : on s'approche accroupi du premier bandit sans être vu.</summary>
    [Fact]
    public void OnPeutSurprendreChaqueSalle()
    {
        var man = new Senses(14f, 65f, 4f);
        for (int seed = 0; seed < 40; seed++)
        {
            DenPlan plan = DenPlan.For(seed, 1, 8);
            foreach (DenRoom room in plan.Rooms)
            {
                // Depuis l'entrée de la salle, on voit tout le monde, et chacun a le dos ou le flanc tourné.
                int at = plan.Pieces.ToList().FindIndex(p => p.At == room.Center);
                Vector2 door = room.Center + (Vector2.Normalize(plan.Pieces[at].At + (DenPlan.Forward(plan.Pieces[at].Yaw) * -room.Radius) - room.Center) * (room.Radius - 0.3f));
                Assert.All(room.Guards.Where(g => g.Task != DenTask.Doze), g =>
                {
                    Vector2 to = Vector2.Normalize(door - g.At);
                    float angle = MathF.Acos(Math.Clamp(Vector2.Dot(DenPlan.Forward(g.LooksAt(0)), to), -1, 1)) * 180 / MathF.PI;
                    Assert.True(angle > man.SightHalfAngle, $"graine {seed} : {g.Task} regarde la porte ({angle:0}°)");
                });
            }
        }
    }

    [Fact]
    public void UnGuetteurSeRetourneDeTempsEnTemps()
    {
        var post = new DenPost(Vector2.Zero, 0, DenTask.Watch, 3);
        Assert.Equal(0, post.LooksAt(0));
        Assert.Equal(3, post.LooksAt(DenPost.AwaySeconds + 1));
        Assert.Equal(0, post.LooksAt(DenPost.AwaySeconds + DenPost.WatchSeconds + 1));
    }

    [Fact]
    public void LesMursCachent()
    {
        DenPlan plan = DenPlan.For(1, 1, 8);
        Assert.True(plan.Sees(plan.Rooms[0].Center, plan.Rooms[0].Center + new Vector2(1, 1)));
        Assert.False(plan.Sees(plan.Rooms[0].Center, plan.Rooms[^1].Center));
    }

    [Fact]
    public void LAntreEstAuFondAvecSonCoffre()
    {
        DenPlan plan = DenPlan.For(1, 1, 8);
        Assert.True(plan.Rooms[^1].Lair);
        Assert.Single(plan.Rooms, r => r.Lair);
        Assert.Same(plan.Rooms[^1], plan.RoomAt(plan.Chest));
        // On peut s'approcher du coffre à portée de main.
        Assert.Contains(Enumerable.Range(0, 24), i => plan.IsWalkable(plan.Chest + (new Vector2(MathF.Cos(i * 0.26f), MathF.Sin(i * 0.26f)) * 1.3f)));
    }
}
