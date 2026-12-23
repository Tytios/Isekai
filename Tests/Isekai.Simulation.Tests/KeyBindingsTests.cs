using System.Collections.Generic;
using Isekai.Simulation.Controls;
using Xunit;

namespace Isekai.Simulation.Tests;

public class KeyBindingsTests
{
    private static KeyBindings Create() => new(
        new Dictionary<string, long> { ["avancer"] = 'W', ["reculer"] = 'S', ["interagir"] = 'E', ["tourner"] = 'E' },
        new long[] { 27 });

    [Fact]
    public void Rebind_ToAFreeKey_JustChangesIt()
    {
        KeyBindings keys = Create();
        Assert.Equal(RebindResult.Done, keys.Rebind("avancer", 'O'));
        Assert.Equal('O', keys["avancer"]);
        Assert.False(keys.IsDefault("avancer"));
    }

    [Fact]
    public void Rebind_ToAUsedKey_SwapsSoNoActionIsLeftWithoutKey()
    {
        KeyBindings keys = Create();
        Assert.Equal(RebindResult.Swapped, keys.Rebind("avancer", 'S'));
        Assert.Equal('S', keys["avancer"]);
        Assert.Equal('W', keys["reculer"]);
    }

    [Fact]
    public void Rebind_RefusesReservedKeys()
    {
        KeyBindings keys = Create();
        Assert.Equal(RebindResult.Reserved, keys.Rebind("avancer", 27));
        Assert.Equal('W', keys["avancer"]);
    }

    [Fact]
    public void ActionsThatShareTheirDefaultKey_MayShareItAgain()
    {
        KeyBindings keys = Create();
        keys.Rebind("interagir", 'F');
        Assert.Equal('E', keys["tourner"]);
        Assert.Equal(RebindResult.Done, keys.Rebind("interagir", 'E'));
        Assert.Equal('E', keys["tourner"]);
    }

    [Fact]
    public void Load_IgnoresBrokenValues_AndResetRestoresDefaults()
    {
        KeyBindings keys = Create();
        keys.Load("avancer", 0);
        keys.Load("avancer", 27);
        keys.Load("inconnue", 'P');
        Assert.Equal('W', keys["avancer"]);
        keys.Load("avancer", 'P');
        Assert.Equal('P', keys["avancer"]);
        keys.Reset();
        Assert.Equal('W', keys["avancer"]);
    }

    [Theory]
    [InlineData('W', KeyboardLayout.Azerty, 'Z')]
    [InlineData('A', KeyboardLayout.Azerty, 'Q')]
    [InlineData('Q', KeyboardLayout.Azerty, 'A')]
    [InlineData('D', KeyboardLayout.Azerty, 'D')]
    [InlineData('W', KeyboardLayout.Qwerty, 'W')]
    public void Letter_FollowsTheLayout(char physical, KeyboardLayout layout, char printed) => Assert.Equal(printed, KeyBindings.Letter(physical, layout));

    [Fact]
    public void Detect_ReadsTheFirstLetterOfTheTopRow()
    {
        Assert.Equal(KeyboardLayout.Azerty, KeyBindings.Detect('a'));
        Assert.Equal(KeyboardLayout.Qwerty, KeyBindings.Detect('Q'));
    }
}
