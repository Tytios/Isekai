using System.Linq;
using System.Numerics;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class TownNavigationTests
{
    // Terrain de 20 × 20 m avec une « maison » de 4 × 4 m au milieu.
    private static TownNavigator Village(params TownObstacle[] extra)
        => new(new Vector2(-10, -10), new Vector2(10, 10), extra.Prepend(TownObstacle.Box(new Vector2(-2, -2), new Vector2(2, 2))));

    [Fact]
    public void Obstacle_distance_is_signed()
    {
        var box = TownObstacle.Box(new Vector2(-1, -1), new Vector2(1, 1));
        Assert.Equal(1f, box.Distance(new Vector2(2, 0)), 3);
        Assert.True(box.Distance(Vector2.Zero) < 0);
        Assert.Equal(0.5f, TownObstacle.Circle(Vector2.Zero, 1f).Distance(new Vector2(0, 1.5f)), 3);
    }

    [Fact]
    public void Walls_and_edges_are_not_free()
    {
        TownNavigator nav = Village();
        Assert.False(nav.IsFree(Vector2.Zero));
        Assert.False(nav.IsFree(new Vector2(2.2f, 0)));   // trop près du mur (rayon 0,35)
        Assert.True(nav.IsFree(new Vector2(2.5f, 0)));
        Assert.False(nav.IsFree(new Vector2(9.9f, 0)));   // bord du terrain
    }

    [Fact]
    public void Keyboard_step_slides_along_a_wall()
    {
        TownNavigator nav = Village();
        var from = new Vector2(-3, -1);
        // Pas en diagonale vers la maison : la composante X est bloquée, on glisse en Y.
        Vector2 to = nav.Slide(from, new Vector2(1f, 0.5f));
        Assert.Equal(-3f, to.X, 3);
        Assert.Equal(-0.5f, to.Y, 3);
        // Droit dans le mur : on ne bouge pas.
        Assert.Equal(from, nav.Slide(from, new Vector2(1f, 0f)));
    }

    [Fact]
    public void Path_goes_around_the_house_and_every_leg_is_clear()
    {
        TownNavigator nav = Village();
        var from = new Vector2(-5, 0);
        var to = new Vector2(5, 0);
        var path = nav.FindPath(from, to);
        Assert.NotNull(path);
        Assert.Equal(to, path![^1]);
        Vector2 previous = from;
        foreach (Vector2 point in path)
        {
            Assert.True(nav.HasLineOfSight(previous, point));
            previous = point;
        }

        // Lissé : quelques points, pas une case sur deux.
        Assert.InRange(path.Count, 2, 5);
    }

    [Fact]
    public void Open_ground_gives_a_straight_line()
    {
        TownNavigator nav = Village();
        var path = nav.FindPath(new Vector2(-5, 5), new Vector2(5, 5));
        Assert.Single(path!);
    }

    [Fact]
    public void Click_on_a_wall_targets_the_nearest_free_spot()
    {
        TownNavigator nav = Village();
        var path = nav.FindPath(new Vector2(-5, 0), new Vector2(0, -1.9f));
        Assert.NotNull(path);
        Assert.True(nav.IsFree(path![^1]));
        Assert.True(Vector2.Distance(path[^1], new Vector2(0, -1.9f)) < 1f);
    }

    [Fact]
    public void Enclosed_spot_is_unreachable()
    {
        // Un enclos fermé de quatre murs autour de (6, 6).
        TownNavigator nav = Village(
            TownObstacle.Box(new Vector2(4, 4), new Vector2(8, 4.3f)),
            TownObstacle.Box(new Vector2(4, 7.7f), new Vector2(8, 8)),
            TownObstacle.Box(new Vector2(4, 4), new Vector2(4.3f, 8)),
            TownObstacle.Box(new Vector2(7.7f, 4), new Vector2(8, 8)));
        Assert.Null(nav.FindPath(new Vector2(-5, -5), new Vector2(6, 6)));
    }

    [Fact]
    public void Nearest_interaction_is_within_reach_and_prefers_people()
    {
        var board = new TownInteraction("guild", TownInteractionKind.OpenMenu, "lire le tableau", new Vector2(1, 0));
        var marthe = new TownInteraction("marthe", TownInteractionKind.Talk, "parler à Marthe", new Vector2(-1, 0));
        var gate = new TownInteraction("gate", TownInteractionKind.Leave, "quitter le hameau", new Vector2(10, 0));

        Assert.Equal(marthe, TownInteractions.Nearest(Vector2.Zero, new[] { board, marthe, gate }));
        Assert.Equal(board, TownInteractions.Nearest(new Vector2(0.8f, 0), new[] { board, marthe, gate }));
        Assert.Null(TownInteractions.Nearest(new Vector2(5, 5), new[] { board, marthe, gate }));
    }
}
