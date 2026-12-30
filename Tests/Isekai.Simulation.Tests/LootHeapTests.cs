using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le butin qu'on choisit : à qui il est, et jusqu'à quand.</summary>
public class LootHeapTests
{
    private static LootHeap Heap(string ruin = "")
    {
        var heap = new LootHeap { At = 1000, Ruin = ruin, Copper = 5 };
        heap.Add("fang", 3);
        return heap;
    }

    [Fact]
    public void FightLoot_IsTheHeros_ThenEveryones_ThenNobodys()
    {
        LootHeap heap = Heap();
        Assert.Equal(300, heap.HeroLeft(1000));
        Assert.False(heap.IsOpenToOthers(1299));
        Assert.True(heap.IsOpenToOthers(1300));
        Assert.False(heap.IsGone(1419));
        Assert.True(heap.IsGone(1420));
        Assert.False(heap.IsOpenToOthers(1420));
    }

    [Fact]
    public void RuinLoot_Waits()
    {
        LootHeap heap = Heap("3,4");
        Assert.False(heap.IsOpenToOthers(99999));
        Assert.False(heap.IsGone(99999));
    }

    [Fact]
    public void Heap_EmptiesPieceByPiece()
    {
        LootHeap heap = Heap();
        Assert.Equal(2, heap.Kinds());
        Assert.Equal(1, heap.Take("fang", 1));
        Assert.Equal(2, heap.Take("fang"));
        Assert.Equal(0, heap.Take("fang"));
        Assert.False(heap.IsEmpty());
        heap.Copper = 0;
        Assert.True(heap.IsGone(1000));
    }

    [Fact]
    public void Pour_MovesEverything()
    {
        LootHeap from = Heap(), to = Heap("1,1");
        from.Weapons.Add("axe");
        to.Pour(from);
        Assert.True(from.IsEmpty());
        Assert.Equal((6, 10, 1), (to.Items["fang"], to.Copper, to.Weapons.Count));
    }
}
