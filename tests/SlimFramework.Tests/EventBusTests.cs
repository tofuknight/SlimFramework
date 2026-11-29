using SlimFramework.Event;
using Xunit;

namespace SlimFramework.Tests;

public sealed class EventBusTests
{
    private readonly record struct NumberEvent(int Value) : IEvent;

    [Fact]
    public void Publish_DeliversToAllSubscribers_AndUnsubscribeIsIdempotent()
    {
        var bus = new EventBus();
        var sum = 0;

        var sub1 = bus.Subscribe<NumberEvent>(e => sum += e.Value);
        var sub2 = bus.Subscribe<NumberEvent>(e => sum += e.Value * 10);

        bus.Publish(new NumberEvent(2));
        Assert.Equal(22, sum);

        sub1.Dispose();
        sub1.Dispose();
        bus.Publish(new NumberEvent(3));
        Assert.Equal(52, sum);

        sub2.Dispose();
        bus.Publish(new NumberEvent(4));
        Assert.Equal(52, sum);
    }

    [Fact]
    public void Publish_UsesSnapshot_MutationsDuringCallbackAffectNextPublishOnly()
    {
        var bus = new EventBus();
        var log = new List<string>();
        IDisposable? secondSub = null;

        bus.Subscribe<NumberEvent>(_ =>
        {
            log.Add("first");
            secondSub?.Dispose();
            bus.Subscribe<NumberEvent>(_ => log.Add("late"));
        });
        secondSub = bus.Subscribe<NumberEvent>(_ => log.Add("second"));

        bus.Publish(new NumberEvent(1));
        Assert.Equal(new[] { "first", "second" }, log);

        log.Clear();
        bus.Publish(new NumberEvent(2));
        Assert.Equal(new[] { "first", "late" }, log);
    }
}
