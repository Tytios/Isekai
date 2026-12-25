using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Un noyau ne s'extrait qu'à la capitale : on l'envoie, on attend, on est payé.</summary>
public class ManaCoreTests
{
    [Fact]
    public void Core_ComesBackAfterTheJourney_NotBefore()
    {
        CoreShipment[] sent = { new("wolf", 4, 100), new("lich", 32, 250) };

        Assert.Empty(ManaCores.Back(sent, 399, 100));
        Assert.Equal("wolf", ManaCores.Back(sent, 400, 100).Single().Species);
        Assert.Equal(2, ManaCores.Back(sent, 550, 100).Count);
        Assert.Equal(3, ManaCores.DaysLeft(sent[0], 100, 100));
        Assert.Equal(1, ManaCores.DaysLeft(sent[0], 399, 100));
    }

    [Fact]
    public void Worth_GrowsFasterThanTheBeast_AndTheCapitalTakesItsShare()
    {
        Assert.True(ManaCores.Worth(20) > 2 * ManaCores.Worth(10));
        Assert.All(Enumerable.Range(1, 40), l => Assert.InRange(ManaCores.Payment(l), 1, ManaCores.Worth(l) - 1));
    }

    [Fact]
    public void Block_IsNotAQuarter_SoNoButcherCanOpenIt()
    {
        Assert.Equal("wolf", ManaCores.SpeciesOf(ManaCores.BlockOf("wolf")));
        Assert.Null(Butchery.SpeciesOf(ManaCores.BlockOf("wolf")));
        Assert.Null(ManaCores.SpeciesOf(Butchery.QuarterOf("wolf")));
    }
}
