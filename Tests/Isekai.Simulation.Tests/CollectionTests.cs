using System.Linq;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CollectionTests
{
    private static readonly CollectionPage Herbs = new("herbs", new[] { "mint", "sage" }), Empty = new("empty", System.Array.Empty<string>());

    [Fact]
    public void APage_IsShownOnce_WhenEverythingIsOnIt()
    {
        CollectionSave save = Collection.Find(new CollectionSave(), "mint", 2);
        bool Has(string id) => save.Found.ContainsKey(id);
        Assert.Equal(1, Collection.CountOn(Herbs, Has));
        Assert.Empty(Collection.ToShow(new[] { Herbs, Empty }, save, Has));

        save = Collection.Find(Collection.Find(save, "sage", 1), "mint", 3);
        Assert.Equal(5, save.Found["mint"]);
        Assert.Equal("herbs", Collection.ToShow(new[] { Herbs, Empty }, save, Has).Single().Id);

        save = Collection.Reward(Collection.Reward(save, "herbs"), "herbs");
        Assert.Single(save.Rewarded);
        Assert.Empty(Collection.ToShow(new[] { Herbs }, save, Has));
    }

    [Fact]
    public void FindingNothing_ChangesNothing()
    {
        var save = new CollectionSave();
        Assert.Same(save, Collection.Find(save, "mint", 0));
    }
}
