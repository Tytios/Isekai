using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Un noyau ne s'extrait qu'à la capitale, chez le maître dépeceur.</summary>
public class ManaCoreTests
{
    [Fact]
    public void Extracting_ThenSelling_PaysTheSameAsSellingAtOnce()
        => Assert.All(Enumerable.Range(1, 40), l => Assert.Equal(ManaCores.Payment(l), ManaCores.Worth(l) - ManaCores.ExtractionFee(l)));

    [Fact]
    public void PureCore_IsNeitherABlockNorAQuarter()
    {
        string pure = ManaCores.PureOf("wolf");
        Assert.Equal("wolf", ManaCores.PureSpeciesOf(pure));
        Assert.Null(ManaCores.SpeciesOf(pure));
        Assert.Null(Butchery.SpeciesOf(pure));
        Assert.Null(ManaCores.PureSpeciesOf(ManaCores.BlockOf("wolf")));
    }

    [Fact]
    public void OnlyTheBiggestBeasts_NeedTheKnacker()
    {
        Assert.False(Butchery.NeedsKnacker(48));
        Assert.True(Butchery.NeedsKnacker(240));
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
