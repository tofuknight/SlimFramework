using SlimFramework.Event;
using Xunit;

namespace SlimFramework.Tests;

public sealed class SlimAppTests
{
    private interface IGreeter
    {
        string Hello();
    }

    private sealed class OrderRecorder
    {
        public List<string> Log { get; } = new();
    }

    private sealed class GreeterModule : IModule, IGreeter, ITickable
    {
        private readonly string _name;
        private readonly OrderRecorder _recorder;

        public GreeterModule(string name, OrderRecorder recorder)
        {
            _name = name;
            _recorder = recorder;
        }

        public int TickCount { get; private set; }
        public double LastDelta { get; private set; }

        public string Hello() => _name;

        public void Init(SlimApp app) => _recorder.Log.Add($"init:{_name}");

        public void Shutdown() => _recorder.Log.Add($"shutdown:{_name}");

        public void Tick(double delta)
        {
            TickCount++;
            LastDelta = delta;
        }
    }

    private sealed class SecondaryModule : IModule
    {
        private readonly OrderRecorder _recorder;

        public SecondaryModule(OrderRecorder recorder) => _recorder = recorder;

        public void Init(SlimApp app) => _recorder.Log.Add("init:secondary");

        public void Shutdown() => _recorder.Log.Add("shutdown:secondary");
    }

    private sealed class DuplicateGreeter : IModule, IGreeter
    {
        public string Hello() => "dup";
        public void Init(SlimApp app) { }
        public void Shutdown() { }
    }

    private sealed class TestPlugin : IPlugin
    {
        private readonly Action<SlimApp> _register;

        public TestPlugin(string id, Action<SlimApp> register)
        {
            Id = id;
            _register = register;
        }

        public string Id { get; }

        public void Register(SlimApp app) => _register(app);
    }

    private sealed class MutatingTickable : ITickable
    {
        private readonly Action _onTick;

        public MutatingTickable(Action onTick) => _onTick = onTick;

        public void Tick(double delta) => _onTick();
    }

    private readonly record struct PingEvent(int Value) : IEvent;

    [Fact]
    public void Add_BindsConcreteAndServiceInterfaces_ExcludesLifecycleInterfaces()
    {
        var recorder = new OrderRecorder();
        var module = new GreeterModule("alpha", recorder);
        using var app = new SlimApp();

        app.Add(module);

        Assert.Same(module, app.Get<GreeterModule>());
        Assert.Same(module, app.Get<IGreeter>());
        Assert.False(app.TryGet<IModule>(out _));
        Assert.False(app.TryGet<ITickable>(out _));
        Assert.False(app.TryGet<IDisposable>(out _));
    }

    [Fact]
    public void Add_ThrowsOnDuplicateServiceKeyOrAfterInit()
    {
        var recorder = new OrderRecorder();
        using var app = new SlimApp();
        app.Add(new GreeterModule("a", recorder));

        Assert.Throws<InvalidOperationException>(() => app.Add(new DuplicateGreeter()));

        app.Init();
        Assert.Throws<InvalidOperationException>(() => app.Add(new SecondaryModule(recorder)));
    }

    [Fact]
    public void InitAndShutdown_FollowForwardAndReverseOrder_AndClearEvents()
    {
        var recorder = new OrderRecorder();
        using var app = new SlimApp();
        var greeter = new GreeterModule("first", recorder);
        app.Add(greeter);
        app.Add(new SecondaryModule(recorder));

        var received = 0;
        app.Events.Subscribe<PingEvent>(e => received += e.Value);

        app.Init();
        app.TickFrame(0.016);
        app.Events.Publish(new PingEvent(5));
        app.Shutdown();
        app.Events.Publish(new PingEvent(10));

        Assert.Equal(new[] { "init:first", "init:secondary", "shutdown:secondary", "shutdown:first" }, recorder.Log);
        Assert.Equal(1, greeter.TickCount);
        Assert.Equal(0.016, greeter.LastDelta, 6);
        Assert.Equal(5, received);
    }

    [Fact]
    public void Use_RejectsEmptyPluginId_AfterInit_AndInvokesRegister()
    {
        var recorder = new OrderRecorder();
        using var app = new SlimApp();

        Assert.Throws<ArgumentException>(() => app.Use(new TestPlugin("", _ => { })));
        Assert.Throws<ArgumentException>(() => app.Use(new TestPlugin("   ", _ => { })));

        app.Use(new TestPlugin("ok", a => a.Add(new SecondaryModule(recorder))));
        Assert.True(app.TryGet<SecondaryModule>(out _));

        app.Init();
        Assert.Throws<InvalidOperationException>(() => app.Use(new TestPlugin("late", _ => { })));
    }

    private sealed class FailingInitModule : IModule
    {
        public void Init(SlimApp app) => throw new InvalidOperationException("boom");
        public void Shutdown() { }
    }

    [Fact]
    public void Init_RollsBackPreviousModulesAndClearsEventsOnFailure()
    {
        var recorder = new OrderRecorder();
        using var app = new SlimApp();
        app.Add(new GreeterModule("first", recorder));
        app.Add(new SecondaryModule(recorder));
        app.Add(new FailingInitModule());

        var received = 0;
        app.Events.Subscribe<PingEvent>(e => received += e.Value);

        Assert.Throws<InvalidOperationException>(() => app.Init());
        Assert.Equal(new[] { "init:first", "init:secondary", "shutdown:secondary", "shutdown:first" }, recorder.Log);

        app.Events.Publish(new PingEvent(1));
        Assert.Equal(0, received);
    }

    [Fact]
    public void MountAndDispose_UpdatesCurrent()
    {
        var app = new SlimApp();
        try
        {
            SlimApp.Mount(app);
            Assert.Same(app, SlimApp.Current);
            app.Dispose();
            Assert.Null(SlimApp.Current);
        }
        finally
        {
            SlimApp.Unmount(app);
        }
    }

    [Fact]
    public void TickList_MutationsDuringTick_TakeEffectNextFrame()
    {
        var list = new TickList();
        var calls = new List<string>();
        ITickable? added = null;
        ITickable? removed = null;

        added = new MutatingTickable(() => calls.Add("added"));
        removed = new MutatingTickable(() => calls.Add("removed"));

        var first = new MutatingTickable(() =>
        {
            calls.Add("first");
            list.Add(added);
            list.Remove(removed);
        });

        list.Add(first);
        list.Add(removed);

        list.Tick(0.1);
        Assert.Equal(new[] { "first", "removed" }, calls);

        calls.Clear();
        list.Tick(0.1);
        Assert.Equal(new[] { "first", "added" }, calls);
    }
}
