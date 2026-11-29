using SlimFramework.Flow;
using Xunit;

namespace SlimFramework.Tests;

public sealed class FlowMachineTests
{
    private sealed class FakePauseSink : IPauseSink
    {
        public List<bool> History { get; } = new();
        public void SetPaused(bool paused) => History.Add(paused);
    }

    private sealed class RecordingState : IFlowState
    {
        private readonly List<string> _log;

        public RecordingState(string id, List<string> log)
        {
            Id = id;
            _log = log;
        }

        public string Id { get; }

        public void Enter(SlimApp app) => _log.Add($"enter:{Id}");

        public void Exit() => _log.Add($"exit:{Id}");
    }

    [Fact]
    public void GoTo_TransitionsStates_PublishesFlowChanged_AndIgnoresSameState()
    {
        var log = new List<string>();
        var events = new List<FlowChanged>();
        var pause = new FakePauseSink();
        var flow = new FlowMachine(pause);
        flow.Register(new RecordingState("title", log));
        flow.Register(new RecordingState("play", log));

        using var app = new SlimApp();
        app.Add(flow);
        app.Events.Subscribe<FlowChanged>(e => events.Add(e));

        Assert.Throws<InvalidOperationException>(() => flow.GoTo("title"));

        app.Init();
        Assert.Throws<InvalidOperationException>(() => flow.GoTo("missing"));

        flow.GoTo("title");
        flow.GoTo("title");
        flow.GoTo("play");
        flow.Pause();
        flow.Pause();
        flow.Resume();
        app.Shutdown();

        Assert.Equal(new[] { "enter:title", "exit:title", "enter:play", "exit:play" }, log);
        Assert.Equal(new[] { true, false }, pause.History);
        Assert.Equal(4, events.Count);
        Assert.Equal(new FlowChanged(null, "title", false), events[0]);
        Assert.Equal(new FlowChanged("title", "play", false), events[1]);
        Assert.Equal(new FlowChanged("play", "play", true), events[2]);
        Assert.Equal(new FlowChanged("play", "play", false), events[3]);
    }

    private sealed class RedirectingState : IFlowState
    {
        private readonly string _nextId;

        public RedirectingState(string id, string nextId)
        {
            Id = id;
            _nextId = nextId;
        }

        public string Id { get; }

        public void Enter(SlimApp app) => app.Get<FlowMachine>().GoTo(_nextId);

        public void Exit() { }
    }

    [Fact]
    public void GoTo_ReentrantRedirectInEnter_DoesNotPublishStaleOuterEvent()
    {
        var log = new List<string>();
        var events = new List<FlowChanged>();
        var flow = new FlowMachine();
        flow.Register(new RedirectingState("boot", "play"));
        flow.Register(new RecordingState("play", log));

        using var app = new SlimApp();
        app.Add(flow);
        app.Events.Subscribe<FlowChanged>(e => events.Add(e));
        app.Init();

        flow.GoTo("boot");

        Assert.Equal("play", flow.CurrentId);
        Assert.Single(events);
        Assert.Equal(new FlowChanged("boot", "play", false), events[0]);
    }

    [Fact]
    public void Shutdown_ResetsPauseState()
    {
        var pause = new FakePauseSink();
        var flow = new FlowMachine(pause);
        using var app = new SlimApp();
        app.Add(flow);
        app.Init();

        flow.Pause();
        Assert.True(flow.IsPaused);

        app.Shutdown();
        Assert.False(flow.IsPaused);
        Assert.Equal(new[] { true, false }, pause.History);
    }
}
