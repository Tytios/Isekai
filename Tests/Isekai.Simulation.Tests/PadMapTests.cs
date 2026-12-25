using System;
using System.Linq;
using Isekai.Simulation.Controls;
using Xunit;

namespace Isekai.Simulation.Tests;

public class PadMapTests
{
    [Fact]
    public void EveryOrderHasAButtonSomewhere()
    {
        foreach (PadOrder order in Enum.GetValues<PadOrder>())
        {
            bool reachable = Enum.GetValues<PadContext>().Any(c => Enum.GetValues<PadButton>().Any(b => PadMap.OrderOf(c, b) == order || PadMap.OrderOf(c, b, leftTrigger: true) == order));
            Assert.True(reachable, order.ToString());
        }
    }

    [Theory]
    [InlineData(PadContext.Menu)]
    [InlineData(PadContext.Walk)]
    [InlineData(PadContext.Fight)]
    public void ThereIsAlwaysAWayOut(PadContext context)
        => Assert.Equal(PadOrder.Back, PadMap.OrderOf(context, PadButton.Start));

    [Fact]
    public void LeftTriggerTurnsTheCrossIntoOrdersOnlyInAFight()
    {
        Assert.Equal(PadOrder.OrderFocus, PadMap.OrderOf(PadContext.Fight, PadButton.Up, leftTrigger: true));
        Assert.Equal(PadOrder.Up, PadMap.OrderOf(PadContext.Fight, PadButton.Up));
        Assert.Equal(PadOrder.Up, PadMap.OrderOf(PadContext.Menu, PadButton.Up, leftTrigger: true));
    }

    [Fact]
    public void ButtonsAreNamedAsPrintedOnThePad()
    {
        Assert.Equal("CROIX", PadMap.NameOf(PadButton.A, PadMap.FamilyOf("PS5 Controller")));
        Assert.Equal("B", PadMap.NameOf(PadButton.A, PadMap.FamilyOf("Nintendo Switch Pro Controller")));
        Assert.Equal("A", PadMap.NameOf(PadButton.A, PadMap.FamilyOf("XInput Gamepad")));
        foreach (PadFamily family in Enum.GetValues<PadFamily>())
        {
            Assert.Equal(16, Enum.GetValues<PadButton>().Select(b => PadMap.NameOf(b, family)).Distinct().Count());
        }
    }

    [Fact]
    public void AStickStepsOnceThenRepeatsWhileHeld()
    {
        var stick = new StickSteps();
        Assert.Equal((PadButton.Right, false), stick.Tick(0.9f, 0f, 0.016));
        Assert.Equal((null, false), stick.Tick(0.9f, 0f, 0.1));
        Assert.Equal((PadButton.Right, true), stick.Tick(0.9f, 0f, 0.3));
        Assert.Equal((PadButton.Right, true), stick.Tick(0.9f, 0f, StickSteps.NextDelay));
        stick.Tick(0f, 0f, 0.016);
        Assert.Null(stick.Held);
    }

    [Fact]
    public void AStickIgnoresSmallMovesAndWobbles()
    {
        var stick = new StickSteps();
        Assert.Null(stick.Tick(0.4f, 0f, 0.016).Step);
        stick.Tick(0.7f, 0f, 0.016);
        // Un peu plus haut que sur le côté : on garde la direction déjà prise.
        Assert.Null(stick.Tick(0.65f, -0.7f, 0.016).Step);
        Assert.Equal(PadButton.Right, stick.Held);
        Assert.Equal(PadButton.Up, stick.Tick(0.3f, -0.9f, 0.016).Step);
    }
}
