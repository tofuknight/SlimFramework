using SlimFramework.Flow;
using SlimFramework.Scheduler;
using Xunit;

namespace SlimFramework.Tests;

public sealed class SchedulerTests
{
    [Fact]
    public void AfterAndEvery_FireAtExpectedTimes_AndCancelIsIdempotent()
    {
        using var app = new SlimApp();
        app.Use(new SchedulerPlugin());
        app.Init();

        var scheduler = app.Get<SchedulerModule>();
        var once = 0;
        var repeats = 0;

        var onceHandle = scheduler.After(0.5, () => once++);
        var repeatHandle = scheduler.Every(0.25, () => repeats++, invokeImmediately: true);

        Assert.Equal(1, repeats);
        Assert.Equal(2, scheduler.ActiveCount);
        Assert.True(onceHandle.IsActive);

        app.TickFrame(0.25);
        Assert.Equal(0, once);
        Assert.Equal(2, repeats);

        app.TickFrame(0.25);
        Assert.Equal(1, once);
        Assert.Equal(3, repeats);
        Assert.False(onceHandle.IsActive);
        Assert.Equal(1, scheduler.ActiveCount);

        repeatHandle.Cancel();
        repeatHandle.Cancel();
        app.TickFrame(1.0);
        Assert.Equal(3, repeats);
        Assert.Equal(0, scheduler.ActiveCount);
    }

    [Fact]
    public void FlowPause_SuspendsNormalTasks_WhileIgnorePauseContinues()
    {
        using var app = new SlimApp();
        var flow = new FlowMachine();
        app.Add(flow);
        app.Use(new SchedulerPlugin());
        app.Init();

        var scheduler = app.Get<SchedulerModule>();
        var normalFired = 0;
        var unpausedFired = 0;

        scheduler.After(0.5, () => normalFired++, ignorePause: false);
        scheduler.After(0.5, () => unpausedFired++, ignorePause: true);

        flow.Pause();
        app.TickFrame(0.6);
        Assert.Equal(0, normalFired);
        Assert.Equal(1, unpausedFired);

        flow.Resume();
        app.TickFrame(0.5);
        Assert.Equal(1, normalFired);
    }

    [Fact]
    public void CallbacksCanScheduleAndCancelSafely_AndInvalidDurationsThrow()
    {
        using var app = new SlimApp();
        app.Use(new SchedulerPlugin());
        app.Init();

        var scheduler = app.Get<SchedulerModule>();
        var log = new List<string>();
        ScheduledTaskHandle victim = default;

        scheduler.After(0d, () =>
        {
            log.Add("first");
            victim.Cancel();
            scheduler.After(0.1, () => log.Add("chained"));
        });
        victim = scheduler.After(0d, () => log.Add("victim"));

        app.TickFrame(0.016);
        Assert.Equal(new[] { "first" }, log);
        Assert.Equal(1, scheduler.ActiveCount);

        app.TickFrame(0.1);
        Assert.Equal(new[] { "first", "chained" }, log);
        Assert.Equal(0, scheduler.ActiveCount);

        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.After(-0.1, () => { }));
        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Every(0d, () => { }));
        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Every(double.NaN, () => { }));

        scheduler.After(10d, () => { });
        app.Shutdown();
        Assert.Equal(0, scheduler.ActiveCount);
    }
}
