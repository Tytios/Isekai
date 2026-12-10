using System;
using System.Collections.Generic;
using Issekai.Simulation.Common;
using Xunit;

namespace Issekai.Simulation.Tests;

public class EventBusTests
{
    private readonly record struct Ping(int Value);

    private readonly record struct Pong(string Text);

    [Fact]
    public void Subscribers_receive_only_their_event_type()
    {
        var bus = new EventBus();
        var pings = new List<int>();
        var pongs = new List<string>();
        bus.Subscribe<Ping>(p => pings.Add(p.Value));
        bus.Subscribe<Pong>(p => pongs.Add(p.Text));

        bus.Publish(new Ping(1));
        bus.Publish(new Pong("a"));
        bus.Publish(new Ping(2));

        Assert.Equal(new[] { 1, 2 }, pings);
        Assert.Equal(new[] { "a" }, pongs);
    }

    [Fact]
    public void Disposing_subscription_stops_delivery()
    {
        var bus = new EventBus();
        int count = 0;
        IDisposable subscription = bus.Subscribe<Ping>(_ => count++);

        bus.Publish(new Ping(1));
        subscription.Dispose();
        subscription.Dispose(); // Libérer deux fois est sans effet.
        bus.Publish(new Ping(2));

        Assert.Equal(1, count);
    }

    [Fact]
    public void Handler_can_unsubscribe_during_publish()
    {
        var bus = new EventBus();
        var received = new List<string>();
        IDisposable? first = null;
        first = bus.Subscribe<Ping>(_ =>
        {
            received.Add("first");
            first!.Dispose();
        });
        bus.Subscribe<Ping>(_ => received.Add("second"));

        bus.Publish(new Ping(1));
        bus.Publish(new Ping(2));

        Assert.Equal(new[] { "first", "second", "second" }, received);
    }

    [Fact]
    public void Publishing_without_subscribers_is_harmless()
    {
        var bus = new EventBus();
        bus.Publish(new Ping(42));
    }
}
